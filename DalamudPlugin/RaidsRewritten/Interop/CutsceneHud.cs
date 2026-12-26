using FFXIVClientStructs.FFXIV.Client.UI;
using RaidsRewritten.Log;

namespace RaidsRewritten.Interop;

internal unsafe sealed class CutsceneHud(ILogger logger)
{
    private bool? savedVisibility;
    private int checksRemaining;
    public bool RecoveryAvailable { get; private set; }

    public void Capture()
    {
        checksRemaining = 0;
        var ui = RaptureAtkModule.Instance();
        savedVisibility = ui == null ? null : ui->IsUiVisible;
        RecoveryAvailable = true;
    }

    public void Hide()
    {
        var ui = RaptureAtkModule.Instance();
        if (ui == null) { return; }
        savedVisibility ??= ui->IsUiVisible;
        if (ui->IsUiVisible) { ui->IsUiVisible = false; }
    }

    public void RequestShow() => savedVisibility = true;

    public void Restore()
    {
        var ui = RaptureAtkModule.Instance();
        if (savedVisibility is bool visible && ui != null && ui->IsUiVisible != visible)
        {
            ui->IsUiVisible = visible;
        }
    }

    public void Finish()
    {
        Restore();
        // Native cleanup can hide the HUD again on the next framework tick.
        // Only retry showing it; never keep forcing a user's hidden HUD.
        checksRemaining = savedVisibility == true ? 3 : 0;
        savedVisibility = null;
    }

    public void Update()
    {
        if (checksRemaining == 0) { return; }
        checksRemaining--;
        var ui = RaptureAtkModule.Instance();
        if (ui != null && ui->IsUiVisible) { return; }
        if (ui != null) { ui->IsUiVisible = true; }
        if (checksRemaining == 0 && (ui == null || !ui->IsUiVisible))
        {
            logger.Warn("Cutscene HUD restoration did not complete. Use /rr stoppreview to retry.");
        }
    }

    public void Reset()
    {
        savedVisibility = null;
        checksRemaining = 0;
        RecoveryAvailable = false;
    }
}
