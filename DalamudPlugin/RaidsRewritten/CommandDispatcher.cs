using Dalamud.Game.Command;
using RaidsRewritten.UI.View;
using RaidsRewritten.Interop;

namespace RaidsRewritten;

public sealed class CommandDispatcher(
    DalamudServices dalamud,
    MainWindow mainWindow,
    PerfectAlexanderCutscenePreview cutscenePreview,
    CutsceneEditorWindow sceneEditor,
    PerfectAlexanderEncounterReplacement encounterReplacement) : IDalamudHook
{
    private const string commandName = "/raidsrewritten";
    private const string commandNameAlt = "/rr";

    public void HookToDalamud()
    {
        dalamud.CommandManager.AddHandler(commandName, new CommandInfo(OnCommand)
        {
            HelpMessage = $"Open {PluginInitializer.Name}; /rr cutscene opens the editor; /rr stoppreview stops playback; /rr clearloading clears a leftover preview overlay"
        });
        dalamud.CommandManager.AddHandler(commandNameAlt, new CommandInfo(OnCommand)
        {
            HelpMessage = $"Open {PluginInitializer.Name}; /rr cutscene opens the editor; /rr stoppreview stops playback; /rr clearloading clears a leftover preview overlay"
        });
    }

    public void Dispose()
    {
        dalamud.CommandManager.RemoveHandler(commandName);
        dalamud.CommandManager.RemoveHandler(commandNameAlt);
    }

    private void OnCommand(string command, string args)
    {
        if (args.Trim().Equals("cutscene", System.StringComparison.OrdinalIgnoreCase)) { sceneEditor.Visible = true; return; }
        if (args.Trim().Equals("stoppreview", System.StringComparison.OrdinalIgnoreCase))
        {
            cutscenePreview.RequestStop();
            encounterReplacement.RequestStop();
            return;
        }
        if (args.Trim().Equals("clearloading", System.StringComparison.OrdinalIgnoreCase))
        {
            cutscenePreview.RequestClearLoading();
            return;
        }
        mainWindow.Show();
    }
}
