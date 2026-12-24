using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine.Group;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;
using FFXIVClientStructs.FFXIV.Client.System.Scheduler;
using Lumina.Excel.Sheets;
using RaidsRewritten.Cutscenes;
using RaidsRewritten.Interop.Structs.Vfx;
using RaidsRewritten.Log;
using RaidsRewritten.Spawn;
using RenderCameraManager = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CameraManager;

namespace RaidsRewritten.Interop;

// Shared by preview and encounter replacement. The caller owns map/HUD cleanup.
public unsafe sealed class PerfectAlexanderTransformation(DalamudServices dalamud, VfxSpawn vfxSpawn, ILogger? logger = null)
{
    private const string GoldPulsePath = "vfx/monster/m0598/eff/m0598show_sp01c0c.avfx";
    private const string SwitchCameraSignature = "40 57 41 54 41 57 48 83 EC 40 4C 63 FA 4D 8B E0 48 8B F9 44 39 79 48";
    private const string SelectRenderCameraSignature = "48 8B C4 55 53 56 48 8D 68 A1 48 81 EC ?? ?? ?? ?? 48 63 F2 48 8B D9 48 83 7C F1 58 00";

    private sealed class ActorState(SceneActor definition, ushort index, nint pointer)
    {
        public SceneActor Definition = definition;
        public ushort Index = index;
        public nint Pointer = pointer;
        public bool Visible;
        public bool ReleaseOverride;
    }
    private readonly Dictionary<string, ActorState> actors = [];
    private readonly Dictionary<(string Actor, ushort Timeline), string> timelineKeys = [];
    private readonly List<(BaseVfx Effect, float End)> effects = [];
    private readonly Stopwatch playback = new();
    private ResourceHandle* goldPulseResource;
    private SceneAnimation[] animations = [];
    private SceneEffect[] effectCues = [];
    private SceneArena[] arena = [];
    private SceneMusic[] music = [];
    private int nextAnimation, nextEffect, nextArena, nextMusic;
    private int? originalCamera;
    public CutsceneDefinition? Scene { get; private set; }
    internal PerfectAlexanderNativeCamera? OriginalCameraTrack { get; private set; }
    public bool IsPlaying { get; private set; }
    public bool IsPrepared => Scene != null;
    public float Elapsed => (float)playback.Elapsed.TotalSeconds;
    public bool Finished => IsPlaying && Elapsed >= Scene!.Duration;

    internal void Create(CutsceneDefinition definition, PerfectAlexanderNativeCamera? originalCameraTrack = null)
    {
        if (IsPrepared) { throw new InvalidOperationException("A scene is already prepared."); }
        var snapshot = definition.Copy(); snapshot.Validate();
        // Resolve all requested resources before allocating native actors.
        timelineKeys.Clear();
        foreach (var item in ResolveResources(snapshot)) { timelineKeys.Add(item.Key, item.Value); }
        var manager = ClientObjectManager.Instance();
        if (manager == null) { throw new InvalidOperationException("Client actor manager is not ready."); }
        Scene = snapshot;
        OriginalCameraTrack = originalCameraTrack;
        try
        {
            // The native timeline prepares this mesh effect ahead of its one-second cue.
            if (snapshot.Effects.Any(cue => cue.Path == GoldPulsePath))
            {
                goldPulseResource = ResourceHandle.GetAsync(GoldPulsePath);
                if (goldPulseResource == null) { throw new InvalidOperationException("Could not preload Perfect Alexander's gold pulse."); }
            }
            foreach (var definitionActor in snapshot.Actors)
            {
                var index = manager->CreateBattleCharacter();
                if (index == uint.MaxValue) { throw new InvalidOperationException("No local actor slots are available."); }
                var actor = (BattleChara*)manager->GetObjectByIndex((ushort)index);
                if (actor == null) { manager->DeleteObjectByIndex((ushort)index, 0); throw new InvalidOperationException("Local actor creation failed."); }
                actors.Add(definitionActor.Id, new(definitionActor, (ushort)index, (nint)actor));
                actor->ObjectKind = ObjectKind.BattleNpc;
                actor->TargetableStatus = 0;
                actor->SetPosition(definitionActor.Position.X, definitionActor.Position.Y, definitionActor.Position.Z);
                actor->SetRotation(definitionActor.Rotation);
                actor->Scale = definitionActor.Scale;
                actor->Alpha = 0;
                actor->RenderFlags = 0;
                actor->ModelContainer.ModelCharaId = definitionActor.Model;
                actor->CharacterSetup.CopyFromCharacter((Character*)actor, CharacterSetupContainer.CopyFlags.None);
            }
            animations = snapshot.Animations.OrderBy(c => c.Time).ToArray();
            effectCues = snapshot.Effects.OrderBy(c => c.Time).ToArray();
            arena = snapshot.Arena.OrderBy(c => c.Time).ToArray();
            music = snapshot.Music.OrderBy(c => c.Time).ToArray();
            nextAnimation = nextEffect = nextArena = nextMusic = 0;
        }
        catch { Stop(); throw; }
    }

    public bool IsReady()
    {
        if (Scene == null || !HyperboreaPreviewScene.IsLayoutReady(887)) { return false; }
        var timelines = ActionTimelineManager.Instance();
        if (timelines == null) { return false; }
        var ready = goldPulseResource == null || ((ApricotResourceHandle*)goldPulseResource)->VfxResourceObject != null;
        foreach (var state in actors.Values)
        {
            var actor = GetActor(state);
            if (actor->DrawObject == null)
            {
                if (actor->IsReadyToDraw()) { actor->EnableDraw(); }
                ready = false;
            }
        }
        foreach (var item in timelineKeys)
        {
            fixed (byte* key = Encoding.UTF8.GetBytes(item.Value + "\0"))
            {
                var preload = new ActionTimelineManager.PreloadActionTmbInfo { Key = key, Index = item.Key.Timeline };
                ready &= timelines->PreloadActionTmb(&preload);
            }
        }
        foreach (var cue in arena.Where(c => c.Instance != 0))
        {
            var group = GetArenaGroup(cue.Instance);
            ready &= group != null && group->IsTimelineIndexValid(cue.Timeline);
        }
        return ready;
    }

    public bool TryPlay()
    {
        if (!IsReady()) { return false; }
        var camera = CameraManager.Instance();
        originalCamera = camera == null ? null : camera->ActiveCameraIndex;
        IsPlaying = true;
        playback.Restart();
        Update();
        return true;
    }

    public void Update()
    {
        if (!IsPlaying) { return; }
        var time = Elapsed;
        foreach (var state in actors.Values)
        {
            var actor = GetActor(state);
            if (state.ReleaseOverride) { actor->Timeline.BaseOverride = 0; state.ReleaseOverride = false; }
            var visible = time >= state.Definition.Start && time < state.Definition.End;
            if (state.Visible != visible) { actor->Alpha = visible ? 1 : 0; state.Visible = visible; }
        }
        while (nextAnimation < animations.Length && time >= animations[nextAnimation].Time)
        {
            var cue = animations[nextAnimation++];
            var state = actors[cue.Actor]; var actor = GetActor(state);
            actor->Timeline.BaseOverride = cue.Timeline;
            actor->Timeline.TimelineSequencer.PlayTimeline(cue.Timeline);
            state.ReleaseOverride = true;
        }
        while (nextEffect < effectCues.Length && time >= effectCues[nextEffect].Time)
        {
            var cue = effectCues[nextEffect++];
            if (cue.End <= time) { continue; }
            var actor = cue.Actor.Length == 0 ? null : (GameObject*)GetActor(actors[cue.Actor]);
            var effect = actor == null ? (BaseVfx)vfxSpawn.SpawnStaticVfx(cue.Path, cue.Position, 0) : vfxSpawn.SpawnActorVfx(cue.Path, actor, actor);
            if (cue.Path is GoldPulsePath or "vfx/monster/m0598/eff/m0598show_sp01c1c.avfx")
            {
                logger?.Info($"Perfect Alexander reveal VFX: {cue.Path}, cue {cue.Time:F2}s, spawned at {time:F2}s, binding '{cue.Actor}', handle acquired: {effect.GetAddress() != 0}.");
            }
            effects.Add((effect, cue.End));
        }
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            if (time >= effects[i].End) { effects[i].Effect.Remove(); effects.RemoveAt(i); }
        }
        while (nextArena < arena.Length && time >= arena[nextArena].Time)
        {
            var cue = arena[nextArena++];
            if (cue.Weather >= 0)
            {
                var environment = EnvManager.Instance();
                if (environment == null) { throw new InvalidOperationException("TEA's environment is not ready."); }
                environment->ActiveWeather = (byte)cue.Weather; environment->TransitionTime = 0.5f;
            }
            if (cue.Instance != 0)
            {
                var group = GetArenaGroup(cue.Instance);
                if (group == null || !group->PlayTimeline(cue.Timeline, 0)) { throw new InvalidOperationException($"Arena animation unavailable: {cue.Instance}/{cue.Timeline}."); }
            }
        }
        while (nextMusic < music.Length && time >= music[nextMusic].Time)
        {
            var cue = music[nextMusic++];
            BGMSystem.SetBGM(cue.Bgm, 0, enableCustomFade: true, fadeOutMs: 400, fadeInMs: 400);
        }
    }

    public void Stop()
    {
        foreach (var effect in effects) { effect.Effect.Remove(); }
        effects.Clear();
        if (goldPulseResource != null)
        {
            goldPulseResource->DecRef();
            goldPulseResource = null;
        }
        var manager = ClientObjectManager.Instance();
        foreach (var state in actors.Values.Reverse())
        {
            var actor = manager == null ? null : (BattleChara*)manager->GetObjectByIndex(state.Index);
            if (actor != null && (nint)actor == state.Pointer)
            {
                actor->Timeline.BaseOverride = 0; actor->DisableDraw(); manager->DeleteObjectByIndex(state.Index, 0);
            }
        }
        actors.Clear(); timelineKeys.Clear();
        if (IsPlaying && originalCamera is int previous) { RestoreCamera(previous); }
        originalCamera = null; Scene = null; OriginalCameraTrack = null; IsPlaying = false; playback.Reset();
    }

    internal void RestoreCamera(int previous = 0)
    {
        var camera = CameraManager.Instance();
        if (camera == null || (uint)previous >= 5 || camera->Cameras[previous].Value == null) { return; }
        if (camera->ActiveCameraIndex is 1 or 3 && camera->ActiveCameraIndex != previous)
        {
            // Native switching updates the render camera and runs both cameras' transition callbacks.
            if (dalamud.SigScanner.TryScanText(SwitchCameraSignature, out var address))
            {
                ((delegate* unmanaged<CameraManager*, int, void*, void>)address)(camera, previous, null);
            }
            return;
        }

        // An older preview could restore slot 0 while leaving the renderer on a cutscene camera.
        if (previous != 0 || camera->ActiveCameraIndex != 0) { return; }
        var render = RenderCameraManager.Instance();
        if (render == null || render->CameraIndex != 0) { return; }
        var current = render->CurrentCamera;
        if (current == null || !(
            (camera->LowCutCamera != null && current == &camera->LowCutCamera->SceneCamera)
            || (camera->SpectatorCamera != null && current == &camera->SpectatorCamera->SceneCamera))) { return; }
        if (dalamud.SigScanner.TryScanText(SelectRenderCameraSignature, out var select))
        {
            render->Cameras[0] = &camera->Camera->SceneCamera;
            ((delegate* unmanaged<RenderCameraManager*, int, void>)select)(render, 0);
        }
    }

    private static BattleChara* GetActor(ActorState state)
    {
        var manager = ClientObjectManager.Instance();
        var actor = manager == null ? null : (BattleChara*)manager->GetObjectByIndex(state.Index);
        if (actor == null || (nint)actor != state.Pointer) { throw new InvalidOperationException("A local scene actor was removed."); }
        return actor;
    }
    public void ValidateResources(CutsceneDefinition definition) => ResolveResources(definition);

    private Dictionary<(string Actor, ushort Timeline), string> ResolveResources(CutsceneDefinition definition)
    {
        definition.Validate();
        var keys = new Dictionary<(string Actor, ushort Timeline), string>();
        var models = new Dictionary<string, ModelChara>();
        foreach (var actor in definition.Actors)
        {
            var model = dalamud.DataManager.GetExcelSheet<ModelChara>().GetRow((uint)actor.Model);
            if (model.Type == 0 || model.Model == 0) { throw new InvalidOperationException($"Invalid model for actor {actor.Id}."); }
            models.Add(actor.Id, model);
        }
        foreach (var cue in definition.Animations)
        {
            var row = dalamud.DataManager.GetExcelSheet<ActionTimeline>().GetRow(cue.Timeline);
            var key = row.Key.ToString().Replace("[SKL_ID]", $"m{models[cue.Actor].Model:D4}");
            if (key.Length == 0 || !dalamud.DataManager.FileExists("chara/action/" + key + ".tmb"))
            { throw new InvalidOperationException($"Animation {cue.Timeline} is unavailable for actor {cue.Actor}."); }
            keys[(cue.Actor, cue.Timeline)] = key;
        }
        foreach (var effect in definition.Effects)
        {
            if (!dalamud.DataManager.FileExists(effect.Path)) { throw new InvalidOperationException("Missing effect: " + effect.Path); }
        }
        return keys;
    }
    private static SharedGroupLayoutInstance* GetArenaGroup(uint id) => !HyperboreaPreviewScene.IsLayoutReady(887) ? null
        : (SharedGroupLayoutInstance*)LayoutWorld.Instance()->GetLayoutInstance(InstanceType.SharedGroup, id);
}
