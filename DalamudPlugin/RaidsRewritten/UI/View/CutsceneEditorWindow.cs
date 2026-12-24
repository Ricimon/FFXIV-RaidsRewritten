using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using RaidsRewritten.Cutscenes;
using RaidsRewritten.Interop;

namespace RaidsRewritten.UI.View;

public sealed class CutsceneEditorWindow(
    DalamudServices dalamud, Configuration configuration, CutsceneStore store,
    PerfectAlexanderCutscenePreview preview, PerfectAlexanderEncounterReplacement encounter,
    PerfectAlexanderTransformation player) : IPluginUIView
{
    private bool visible;
    private string error = "";
    public bool Visible { get => visible; set => visible = value; }

    public void Draw()
    {
        if (!Visible) { return; }
        ImGui.SetNextWindowSize(new Vector2(850, 680), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Cutscene editor — Perfect Alexander##RRSceneEditor", ref visible))
        {
            var scene = store.Draft;
            ImGui.TextWrapped("Edit the full scene below. Times are seconds from playback start; tracks play in time order. Actor IDs connect animations and attached effects.");
            
            if (ImGui.Button("Save draft")) {
                Run(store.SaveDraft);
            }

            ImGui.SameLine();
            if (ImGui.Button("Reload saved draft")) {
                Run(store.ReloadDraft);
            }

            ImGui.SameLine();
            if (ImGui.Button("Reset to bundled scene")) {
                Run(store.ResetDraft);
            }

            ImGui.BeginDisabled(preview.IsActive || encounter.IsActive);
            if (ImGui.Button("Preview draft in TEA")) {
                Run(() => { scene.Validate(); preview.RequestTransformationPreview(scene); });
            }
            ImGui.EndDisabled();

            ImGui.SameLine();
            if (ImGui.Button("Stop playback / restore HUD")) {
                preview.RequestStop(); encounter.RequestStop();
            }

            ImGui.TextWrapped("Preview from an inn room with Hyperborea loaded. Escape stops playback. Disable Hide HUD to keep the editor visible during preview.");
            ImGui.BeginDisabled(preview.IsActive || encounter.IsActive || dalamud.Condition[ConditionFlag.InCombat]);
            if (ImGui.Button("Publish saved replacement locally")) {
                Run(() => {
                    player.ValidateResources(scene);
                    store.SaveDraft();
                    store.Publish();
                });
            }
            ImGui.SameLine();
            ImGui.BeginDisabled(!store.Published.ReplaceOriginal);
            if (ImGui.Button("Export published scene for plugin")) {
                Run(store.Export);
            }
            ImGui.EndDisabled();
            ImGui.EndDisabled();

            var enabled = configuration.GetEncounterSetting(PerfectAlexanderEncounterReplacement.EnabledKey, true);
            if (ImGui.Checkbox("Use published replacement in the real encounter", ref enabled))
            {
                configuration.EncounterSettings[PerfectAlexanderEncounterReplacement.EnabledKey] = enabled.ToString();
                configuration.Save();
            }

            ImGui.TextWrapped(store.Status);
            ImGui.TextWrapped(encounter.Status);
            if (preview.IsActive) {
                ImGui.TextWrapped(preview.Status);
            }

            if (player.IsPlaying) {
                ImGui.Text($"Playback: {player.Elapsed:F2} / {player.Scene!.Duration:F2}s");
            }

            if (error.Length > 0) {
                ImGui.TextColored(new Vector4(1, 0.4f, 0.3f, 1), error);
            }

            if (ImGui.CollapsingHeader("Saved files and shipping"))
            {
                Path("Draft", store.DraftPath);
                Path("Local published revision", store.PublishedPath);
                Path("Export", store.ExportPath);
                ImGui.TextWrapped("To ship: copy the exported JSON into RaidsRewritten/Resources/Cutscenes/tea-perfect-alexander.json, commit it and build the plugin. Each installation loads that bundled scene unless it has a local published revision.");
            }

            ImGui.Separator();
            ImGui.InputText("Scene name", ref scene.Name, 200);
            ImGui.InputFloat("Duration (encounter limit ~38.917s)", ref scene.Duration, 0.1f);
            ImGui.Checkbox("Hide HUD", ref scene.HideHud);
            ImGui.Checkbox("Use edited camera track", ref scene.UseCameraTrack);
            ImGui.TextWrapped("With the edited track off, the solo preview replays the original transformation camera.");

            Track("Camera keys", scene.Camera, k =>
            {
                Time(ref k.Time); ImGui.InputFloat3("Camera position", ref k.Position); ImGui.InputFloat3("Look at", ref k.Target);
                if (ImGui.Button("Capture current camera")) { Capture(k); }
            }, () => new SceneCameraKey());

            Track("Actors", scene.Actors, a =>
            {
                ImGui.InputText("Unique ID", ref a.Id, 100); ImGui.InputInt("ModelChara row", ref a.Model);
                ImGui.InputFloat("Scale", ref a.Scale, 0.05f); ImGui.InputFloat3("Position", ref a.Position);
                ImGui.SliderAngle("Rotation", ref a.Rotation);
                ImGui.InputFloat("Visible from", ref a.Start, 0.1f); ImGui.InputFloat("Visible until", ref a.End, 0.1f);
            }, () => new SceneActor { Id = UniqueActorId(scene), End = scene.Duration });

            Track("Animations", scene.Animations, a =>
            {
                Time(ref a.Time); Actor("Actor", ref a.Actor, scene);
                UShort("ActionTimeline row", ref a.Timeline);
            }, () => new SceneAnimation { Actor = scene.Actors.Count == 0 ? "" : scene.Actors[0].Id });

            Track("Effects", scene.Effects, e =>
            {
                Time(ref e.Time); ImGui.InputFloat("End / stop time", ref e.End, 0.1f);
                ImGui.InputText("Game AVFX path", ref e.Path, 512);
                Actor("Bind to actor (World = independent of visibility)", ref e.Actor, scene, true);
                if (e.Actor.Length == 0) { ImGui.InputFloat3("World position", ref e.Position); }
            }, () => new SceneEffect { End = scene.Duration });

            Track("Arena / lighting", scene.Arena, a =>
            {
                Time(ref a.Time); ImGui.InputInt("Weather (-1 keeps current)", ref a.Weather);
                UInt("Layout instance (0 = weather only)", ref a.Instance); UInt("Animation lookup slot", ref a.Timeline);
                ImGui.TextWrapped("TEA: phase 3 floor 8097137 (show 1, hide 2); final floor 8126427 and sky 8151230 (animate in 0, show immediately 1). Final lighting: weather 132.");
            }, () => new SceneArena());

            Track("Music", scene.Music, m => { Time(ref m.Time); UShort("BGM row (0 = stop)", ref m.Bgm); }, () => new SceneMusic());
        }
        ImGui.End();
    }

    private void Run(Action action) { try { action(); error = ""; } catch (Exception e) { error = e.Message; } }
    private static void Time(ref float time) => ImGui.InputFloat("Time", ref time, 0.1f);
    private static void UShort(string label, ref ushort value) { int v = value; if (ImGui.InputInt(label, ref v)) { value = (ushort)Math.Clamp(v, 0, ushort.MaxValue); } }
    private static void UInt(string label, ref uint value) { int v = (int)value; if (ImGui.InputInt(label, ref v)) { value = (uint)Math.Max(v, 0); } }
    private static void Actor(string label, ref string id, CutsceneDefinition scene, bool world = false)
    {
        if (!ImGui.BeginCombo(label, id.Length == 0 ? "World" : id)) { return; }
        if (world && ImGui.Selectable("World", id.Length == 0)) { id = ""; }
        foreach (var actor in scene.Actors) {
            if (ImGui.Selectable(actor.Id, id == actor.Id)) {
                id = actor.Id;
            }
        }
        ImGui.EndCombo();
    }
    private static string UniqueActorId(CutsceneDefinition scene)
    {
        var n = 1; while (scene.Actors.Exists(a => a.Id == "actor-" + n)) { n++; } return "actor-" + n;
    }
    private static void Track<T>(string name, List<T> cues, Action<T> draw, Func<T> add)
    {
        if (!ImGui.CollapsingHeader($"{name} ({cues.Count})")) { return; }
        ImGui.PushID(name);
        for (int i = 0; i < cues.Count; i++)
        {
            ImGui.PushID(i);
            if (ImGui.TreeNode($"Entry {i + 1}"))
            {
                draw(cues[i]);
                if (ImGui.Button("Remove entry")) { cues.RemoveAt(i--); }
                ImGui.TreePop();
            }
            ImGui.PopID();
        }
        if (ImGui.Button("Add entry")) { cues.Add(add()); }
        ImGui.PopID();
    }
    private static void Path(string label, string path)
    {
        ImGui.TextWrapped(label + ": " + path);
        if (ImGui.SmallButton("Copy path##" + label)) { ImGui.SetClipboardText(path); }
    }
    private unsafe void Capture(SceneCameraKey key)
    {
        if (player.IsPlaying && player.Scene is { UseCameraTrack: true, Camera.Count: > 0 })
        {
            (key.Position, key.Target) = player.Scene.CameraAt(player.Elapsed);
            key.Time = player.Elapsed;
            return;
        }
        var manager = CameraManager.Instance();
        var camera = manager == null ? null : manager->GetActiveCamera();
        if (camera == null) {
            error = "Game camera is unavailable.";
            return;
        }
        key.Position = camera->SceneCamera.Position;
        key.Target = camera->SceneCamera.LookAtVector;
    }
}
