using System;
using System.IO;
using System.Numerics;
using Newtonsoft.Json;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Cutscenes;

public sealed class CutsceneStore
{
    public const string FileName = "tea-perfect-alexander.json";
    public string DraftPath { get; }
    public string PublishedPath { get; }
    public string ExportPath { get; }
    private readonly string bundledPath;
    public CutsceneDefinition Draft { get; private set; }
    public CutsceneDefinition Published { get; private set; }
    public string Status { get; private set; } = "";

    public CutsceneStore(DalamudServices dalamud)
    {
        var directory = Path.Combine(dalamud.PluginInterface.GetPluginConfigDirectory(), "Cutscenes");
        DraftPath = Path.Combine(directory, "Drafts", FileName);
        PublishedPath = Path.Combine(directory, "Published", FileName);
        ExportPath = Path.Combine(directory, "Exports", FileName);
        bundledPath = dalamud.PluginInterface.GetResourcePath(Path.Combine("Cutscenes", FileName));
        Published = Read(bundledPath);
        try { if (File.Exists(PublishedPath)) { Published = Read(PublishedPath); } }
        catch (Exception e) { Status = "Published scene rejected; using bundled scene. " + e.Message; }
        Draft = Published.Copy();
        try { if (File.Exists(DraftPath)) { Draft = Read(DraftPath); } }
        catch (Exception e) { Status = "Draft rejected; using published scene. " + e.Message; }
    }

    public static CutsceneDefinition Read(string path)
    {
        var scene = JsonConvert.DeserializeObject<CutsceneDefinition>(File.ReadAllText(path))
            ?? throw new InvalidOperationException("Empty scene file.");
        scene.Validate();
        if (scene.Version == 1)
        {
            UpgradeTransitionEffects(scene);
            scene.Version = 2;
        }
        return scene;
    }

    private static void UpgradeTransitionEffects(CutsceneDefinition scene)
    {
        var actor = scene.Actors.Find(a => a.Id == "perfect-alexander" && a.Model == 2784); // Perfect Alexander
        if (actor == null || !scene.Animations.Exists(a => a.Actor == actor.Id && a.Timeline == 4561)) { return; }

        // Match the old bundled ground cues. The original C012 cues bind to the
        // character, including while its model is hidden during the handoff
        foreach (var effect in scene.Effects)
        {
            if (effect.Actor.Length != 0 || effect.Position != new Vector3(100, 0, 100)
                || effect.Time < actor.Start || effect.End > actor.End) { continue; }
            var originalTime = effect.Path switch
            {
                "vfx/monster/m0598/eff/m0598show_sp01c3c.avfx" or "vfx/monster/m0598/eff/m0598show_sp01c2c.avfx" => 907f / 30,
                "vfx/monster/m0598/eff/m0598show_sp01c0c.avfx" => 34f,
                _ => -1f,
            };
            if (effect.Time == originalTime) { effect.Actor = actor.Id; }
        }
    }

    public static void Write(string path, CutsceneDefinition scene)
    {
        scene.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonConvert.SerializeObject(scene, Formatting.Indented));
        File.Move(temporary, path, true);
    }

    public void SaveDraft() { Write(DraftPath, Draft); Status = "Draft saved."; }
    public void ReloadDraft() { Draft = File.Exists(DraftPath) ? Read(DraftPath) : Published.Copy(); Status = "Draft reloaded."; }
    public void ResetDraft() { Draft = Read(bundledPath); Status = "Draft reset to bundled scene. Save to keep it."; }
    public void Publish()
    {
        var scene = Draft.Copy(); scene.ReplaceOriginal = true;
        Write(PublishedPath, scene);
        Published = scene;
        Status = "Published locally. The next encounter transition uses this saved revision.";
    }
    public void Export() { Write(ExportPath, Published); Status = "Exported published scene. Copy it to Resources/Cutscenes/" + FileName + " in the plugin source, then build and ship."; }
}
