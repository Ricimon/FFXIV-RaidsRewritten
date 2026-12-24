using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine.Group;
using FFXIVClientStructs.FFXIV.Client.UI;
using RaidsRewritten.Cutscenes;
using RaidsRewritten.Log;

namespace RaidsRewritten.Interop;

// Suppress only the four server transformation actors' show requests. Local
// scene actors have BaseId 0, so their own animation calls pass through the hook.
public unsafe sealed class PerfectAlexanderEncounterReplacement(
    DalamudServices dalamud, Configuration configuration, CutsceneStore store,
    PerfectAlexanderTransformation player, PerfectAlexanderCutscenePreview preview, ILogger logger) : IDalamudHook
{
    public const string EnabledKey = "TEA Rewritten.CutsceneReplacement";
    private Hook<ActionTimelineSequencer.Delegates.PlayTimeline>? hook;
    private readonly Dictionary<nint, float> hidden = [];
    private readonly Stopwatch loading = new();
    private CutsceneDefinition? revision;
    private bool ownsPlayer, ready, played, replaced, failed, escapeWasDown;
    private bool? hudWasVisible;
    private bool hudRecoveryAvailable;
    public bool IsActive { get; private set; }
    public string Status { get; private set; } = "No published replacement armed.";
    public static bool IsOriginalShow(uint baseId, ushort timeline) =>
        (baseId == 0x2C4C && timeline == 4566) || ((baseId is 0x2C9D or 0x2C9E or 0x2C9F) && timeline == 4561);

    public void HookToDalamud()
    {
        hook = dalamud.GameInteropProvider.HookFromAddress<ActionTimelineSequencer.Delegates.PlayTimeline>(
            ActionTimelineSequencer.Addresses.PlayTimeline.Value, PlayTimelineDetour);
        hook.Enable();
        dalamud.Framework.Update += Update;
    }
    public void Dispose() { dalamud.Framework.Update -= Update; Stop(); hook?.Dispose(); }
    public void RequestStop()
    {
        // Explicit cancellation is also a HUD recovery action, regardless of
        // whether the game had already hidden it before our scene started.
        hudWasVisible = true;
        Stop(); played = true;
    }

    private bool Enabled => !configuration.EverythingDisabled && store.Published.ReplaceOriginal
        && configuration.GetEncounterSetting(EnabledKey, true) && dalamud.ClientState.IsLoggedIn
        && dalamud.ClientState.TerritoryType == 887 && !preview.IsActive;

    private void Update(IFramework framework)
    {
        var escape = dalamud.KeyState[VirtualKey.ESCAPE];
        var cancel = escape && !escapeWasDown; escapeWasDown = escape;
        var hud = RaptureAtkModule.Instance();
        if (cancel && (IsActive || (hudRecoveryAvailable && hud != null && !hud->IsUiVisible))) { RequestStop(); return; }
        if (!Enabled)
        {
            Stop(); played = replaced = failed = false; revision = null;
            return;
        }
        if (!IsActive && played && dalamud.ObjectTable.OfType<IBattleChara>().Any(a => a.BaseId == 0x2C53 && a.CurrentHp > 1))
        { played = replaced = failed = false; }
        try
        {
            if (IsActive)
            {
                HideOriginalActors();
                player.Update();
                if (player.Finished || !HyperboreaPreviewScene.IsLayoutReady(887)) { Stop(); }
                return;
            }
            if (!ReferenceEquals(revision, store.Published)) { Stop(); revision = store.Published; failed = played = replaced = false; }
            if (played || failed || !HyperboreaPreviewScene.IsLayoutReady(887)) { return; }
            if (!ownsPlayer)
            {
                player.Create(revision!); ownsPlayer = true; loading.Restart();
                Status = "Preloading published replacement...";
            }
            if (!ready) { ready = player.IsReady(); }
            if (ready) { Status = "Published replacement armed for the Perfect Alexander transformation."; }
            else if (loading.Elapsed.TotalSeconds > 15) { throw new InvalidOperationException("Published scene preload timed out; the original transformation will play."); }
        }
        catch (Exception e) { Stop(); failed = true; Status = e.Message; logger.Error("Encounter scene: " + e); }
    }

    private void PlayTimelineDetour(ActionTimelineSequencer* self, ushort timeline, void* request)
    {
        if (Enabled && self->Parent != null && IsOriginalShow(self->Parent->BaseId, timeline))
        {
            if (IsActive || replaced) { return; }
            if (ready && ownsPlayer && !played)
            {
                try
                {
                    if (player.TryPlay())
                    {
                        IsActive = played = replaced = true;
                        var ui = RaptureAtkModule.Instance();
                        hudWasVisible = ui == null ? null : ui->IsUiVisible;
                        if (player.Scene!.HideHud && ui != null) { hudRecoveryAvailable = true; ui->IsUiVisible = false; }
                        HideOriginalActors();
                        Status = "Playing published encounter replacement.";
                        logger.Info($"Playing published encounter cutscene: {player.Scene.Name} ({player.Scene.Duration:F2}s).");
                        return;
                    }
                    Stop(); failed = true;
                    Status = "Replacement lost readiness; the original transformation will play.";
                }
                catch (Exception e) { Stop(); failed = true; logger.Error("Could not start replacement; keeping original transformation: " + e); }
            }
            if (!played)
            {
                Stop(); played = failed = true;
                Status = "Replacement was not ready at the transition; keeping the original scene for this pull.";
            }
        }
        hook!.Original(self, timeline, request);
    }

    private void HideOriginalActors()
    {
        foreach (var obj in dalamud.ObjectTable.OfType<IBattleChara>())
        {
            if (obj.BaseId is not (0x2C4C or 0x2C9D or 0x2C9E or 0x2C9F)) { continue; }
            var actor = (BattleChara*)obj.Address;
            hidden.TryAdd(obj.Address, actor->Alpha);
            actor->Alpha = 0;
        }
    }

    private void Stop()
    {
        var wasActive = IsActive;
        if (ownsPlayer) { player.Stop(); ownsPlayer = false; }
        foreach (var obj in dalamud.ObjectTable.OfType<IBattleChara>())
        {
            if (obj.BaseId is 0x2C4C or 0x2C9D or 0x2C9E or 0x2C9F && hidden.TryGetValue(obj.Address, out var alpha))
            { ((BattleChara*)obj.Address)->Alpha = alpha; }
        }
        hidden.Clear(); ready = IsActive = false;
        var ui = RaptureAtkModule.Instance();
        if (hudWasVisible is bool visible && ui != null) { ui->IsUiVisible = visible; }
        hudWasVisible = null;
        if (wasActive && dalamud.ClientState.TerritoryType == 887 && HyperboreaPreviewScene.IsLayoutReady(887))
        {
            // Resume the encounter's normal final phase, including after Escape.
            var environment = EnvManager.Instance();
            if (environment != null) { environment->ActiveWeather = 132; environment->TransitionTime = 0.5f; }
            foreach (var id in new uint[] { 8126427, 8151230 })
            {
                var group = (SharedGroupLayoutInstance*)LayoutWorld.Instance()->GetLayoutInstance(InstanceType.SharedGroup, id);
                if (group != null && group->IsTimelineIndexValid(1)) { group->PlayTimeline(1, 0); }
            }
            BGMSystem.SetBGM(726, 0, enableCustomFade: true, fadeOutMs: 400, fadeInMs: 400);
        }
        if (wasActive) { Status = "Replacement finished; encounter camera, HUD and music released."; }
    }
}
