using System;
using System.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;
using ECommons;
using FFXIVClientStructs.FFXIV.Client.System.Scheduler;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Component.GUI;
using RaidsRewritten.Log;
using RaidsRewritten.Cutscenes;

namespace RaidsRewritten.Interop;

public unsafe sealed class PerfectAlexanderCutscenePreview(
    DalamudServices dalamud,
    Configuration configuration,
    CutsceneStore sceneStore,
    PerfectAlexanderTransformation transformation,
    ILogger logger) : IDalamudHook
{
    // Cutscene sheet row 2225 is TEA's introduction, not the Perfect Alexander
    // transformation. The transformation uses the shared scene player instead.
    // Use the client's complete replay controller, not its scheduler alone:
    // replay update dismisses NowLoading before playback and restores actor/UI state.
    // Verified against client 2026.10.16.0000.0000.
    private int* replay;
    private delegate* unmanaged<int*, uint, void> startReplay;
    private delegate* unmanaged<int*, uint, void> cancelReplay;
    private delegate* unmanaged<ScheduleManagement*, byte*, uint, byte, byte> prepare;
    private static ReadOnlySpan<byte> Path => "ex3/bosalx/bosalx00210/bosalx00210\0"u8;
    private readonly Stopwatch timer = new();
    private readonly Stopwatch transitionTimer = new();
    private const float FadeSeconds = 0.4f;
    private bool? automaticUiHideWasDisabled;
    private readonly HyperboreaPreviewScene scene = new(dalamud, logger);
    private CutsceneDefinition? requestedScene;
    private enum PreviewState { Idle, LoadingArena, LoadingCutscene, LoadingTransformation, Playing, Stopping, FadingOut, Returning, FadingIn }
    private PreviewState state;
    private bool requested;
    private bool stopRequested;
    private bool clearLoadingRequested;
    private bool cutscenePrepared;
    private bool disposing;
    private bool? uiWasVisible;
    private bool hudRecoveryAvailable;
    private bool escapeWasDown;
    private bool returnOverlayCleared;
    private bool transformationPreview;
    private bool originalCameraObserved;
    private PerfectAlexanderNativeCamera? originalCameraTrack;
    public bool IsActive { get; private set; }
    public string Status { get; private set; } = string.Empty;
    public bool IsTransitioning => automaticUiHideWasDisabled.HasValue;
    public float TransitionOpacity => !IsTransitioning ? 0 : state switch
    {
        PreviewState.FadingOut => Math.Clamp((float)transitionTimer.Elapsed.TotalSeconds / FadeSeconds, 0, 1),
        PreviewState.FadingIn => 1 - Math.Clamp((float)transitionTimer.Elapsed.TotalSeconds / FadeSeconds, 0, 1),
        _ => 1,
    };

    public void HookToDalamud() => dalamud.Framework.Update += OnFrameworkUpdate;

    public void RequestPreview()
    {
        if (IsActive) { return; }
        transformationPreview = false;
        requested = true;
    }
    public void RequestTransformationPreview(CutsceneDefinition? definition = null)
    {
        if (IsActive) { return; }
        requestedScene = (definition ?? sceneStore.Draft).Copy();
        if (definition == null) { requestedScene.UseCameraTrack = configuration.GetEncounterSetting(PerfectAlexanderCameraOverride.SettingKey, false); }
        transformationPreview = true;
        requested = true;
    }
    public void RequestStop() => stopRequested = true;
    public void RequestClearLoading() => clearLoadingRequested = true;

    public void Dispose()
    {
        if (disposing) { return; }
        disposing = true;
        EndTransition();
        Stop();
        // Native stopping is asynchronous. Keep pumping cleanup before reverting
        // the map, including when the plugin is unloaded during playback.
        if (!IsActive) { dalamud.Framework.Update -= OnFrameworkUpdate; }
    }

    private bool CanPreview => !configuration.EverythingDisabled
        && dalamud.ObjectTable.LocalPlayer != null
        && !dalamud.Condition[ConditionFlag.InCombat]
        && !dalamud.Condition[ConditionFlag.DutyRecorderPlayback];

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (clearLoadingRequested)
        {
            clearLoadingRequested = false;
            try { Status = ClearLoadingScreen(); }
            catch (Exception e)
            {
                Status = "Loading screen recovery failed. Check the plugin log.";
                logger.Error($"Preview loading screen recovery failed: {e}");
            }
            dalamud.ChatGui.Print($"[RaidsRewritten] {Status}");
        }
        if (IsActive && !dalamud.ClientState.IsLoggedIn)
        {
            transformation.Stop();
            EndTransition();
            RestoreUi();
            uiWasVisible = null;
            hudRecoveryAvailable = false;
            scene.ReleaseOnLogout();
            cutscenePrepared = false;
            IsActive = false;
            state = PreviewState.Idle;
            Status = "Preview ended on logout.";
            if (disposing) { dalamud.Framework.Update -= OnFrameworkUpdate; }
            return;
        }

        var escapeDown = dalamud.KeyState[VirtualKey.ESCAPE];
        var escapePressed = escapeDown && !escapeWasDown;
        escapeWasDown = escapeDown;
        var hud = RaptureAtkModule.Instance();
        var recoverHiddenHud = escapePressed && hud != null && !hud->IsUiVisible
            && (hudRecoveryAvailable || (GenericHelpers.IsKeyPressed((int)VirtualKey.SHIFT)
                && CanClearLoadingScreen && IsScreenReady()));
        if (stopRequested || (escapePressed && IsActive) || recoverHiddenHud)
        {
            if (stopRequested && state == PreviewState.Idle && CanClearLoadingScreen && IsScreenReady()
                && !dalamud.Condition[ConditionFlag.InCombat]
                && !dalamud.Condition[ConditionFlag.DutyRecorderPlayback]
                && dalamud.DataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>()
                    .GetRowOrDefault(dalamud.ClientState.TerritoryType)?.TerritoryIntendedUse.RowId == 2)
            {
                var scheduler = ScheduleManagement.Instance();
                if (scheduler != null && !scheduler->IsCutScenePlaying()) { transformation.RestoreCamera(); }
            }
            stopRequested = requested = false;
            // Explicit recovery must also work after a failed preview or reload,
            // when there is no saved HUD state left to restore.
            uiWasVisible = true;
            Stop();
            return;
        }

        if (state == PreviewState.FadingOut)
        {
            if (disposing || transitionTimer.Elapsed.TotalSeconds >= FadeSeconds) { LoadReturnScene(); }
            return;
        }
        if (state == PreviewState.FadingIn)
        {
            if (disposing || transitionTimer.Elapsed.TotalSeconds >= FadeSeconds)
            {
                // Zone/native cleanup can hide the HUD after the map is ready.
                // Keep the snapshot until the final fade has actually finished.
                RestoreUi();
                uiWasVisible = null;
                EndTransition();
                state = PreviewState.Idle;
                IsActive = false;
                Status = "Preview stopped. Returned to the inn room.";
                if (disposing) { dalamud.Framework.Update -= OnFrameworkUpdate; }
            }
            return;
        }

        if (state == PreviewState.Stopping)
        {
            requested = stopRequested = false;
            if (HasFinishedCleanup())
            {
                cutscenePrepared = false;
                logger.Info("Perfect Alexander preview: native scene cleanup finished; returning to the inn.");
                BeginReturn();
            }
            else if (timer.Elapsed.TotalSeconds > 30)
            {
                Status = "Cutscene cleanup stalled. Restart the game; do not disable Hyperborea's filters.";
            }
            return;
        }

        if (state == PreviewState.Returning)
        {
            try
            {
                // Layout readiness alone does not dismiss the cutscene's fade.
                // Recover our completed return once, without toggling HUD state
                // on every frame or dismissing a real zone transition.
                if (!returnOverlayCleared && !IsScreenReady() && scene.IsOriginalLayoutReady
                    && CanClearLoadingScreen && replay != null && *replay == 0)
                {
                    var scheduler = ScheduleManagement.Instance();
                    if (scheduler != null && !scheduler->IsCutScenePlaying() && HasFinishedCleanup())
                    {
                        returnOverlayCleared = true;
                        logger.Info($"Perfect Alexander preview return: {ClearLoadingScreen()}");
                    }
                }
                if (IsScreenReady() && CanClearLoadingScreen && scene.TryFinishReturn())
                {
                    if (transformationPreview) { transformation.RestoreCamera(); }
                    RestoreUi();
                    state = PreviewState.FadingIn;
                    transitionTimer.Restart();
                    Status = "Returned to the inn room. Fading in...";
                    logger.Info("Perfect Alexander preview: inn restored; isolation released.");
                }
                else if (timer.Elapsed.TotalSeconds > 30)
                {
                    if (IsTransitioning) { EndTransition(); RestoreUi(); }
                    Status = "Return or loading overlay stalled. Hyperborea remains enabled; restart the game if the screen stays black.";
                }
            }
            catch (Exception e)
            {
                if (IsTransitioning) { EndTransition(); RestoreUi(); }
                Status = "Return failed. Hyperborea remains enabled; use its Revert control.";
                logger.Error($"Preview restoration failed: {e}");
            }
            stopRequested = false;
            requested = false;
            return;
        }

        if (IsActive && (configuration.EverythingDisabled
            || dalamud.Condition[ConditionFlag.InCombat]
            || !scene.IsIsolated || timer.Elapsed.TotalSeconds > 90))
        {
            stopRequested = false;
            requested = false;
            Stop();
            return;
        }

        if (requested)
        {
            requested = false;
            if (IsActive) { return; }
            if (!CanPreview)
            {
                Status = "Log in and leave combat or duty playback before previewing.";
                return;
            }
            if (!IsScreenReady())
            {
                Status = "Wait for the current loading screen to clear before previewing.";
                return;
            }

            var scheduler = ScheduleManagement.Instance();
            if (scheduler == null || scheduler->IsCutScenePlaying())
            {
                Status = "Wait for the current cutscene to finish.";
                return;
            }

            try
            {
                InitializeReplay();
                if (*replay != 0)
                {
                    Status = "Wait for the current cutscene replay to finish.";
                    return;
                }
                // Loading the arena can hide the HUD before playback starts.
                // Restore the inn's state, not the loading transition's state.
                var ui = RaptureAtkModule.Instance();
                uiWasVisible = ui == null ? null : ui->IsUiVisible;
                scene.Begin();
                IsActive = true;
                state = PreviewState.LoadingArena;
                timer.Restart();
                Status = "Loading TEA arena through Hyperborea...";
                logger.Info("Perfect Alexander preview: Hyperborea isolation enabled; loading arena.");
            }
            catch (Exception e)
            {
                if (scene.OwnsSession)
                {
                    IsActive = true;
                    Stop();
                }
                else { uiWasVisible = null; }
                Status = (e.InnerException ?? e).Message;
                logger.Error($"Perfect Alexander preview initialization failed: {e}");
                startReplay = null;
                return;
            }
        }

        if (!IsActive) { return; }
        if (state == PreviewState.LoadingArena)
        {
            if (timer.Elapsed.TotalSeconds > 30)
            {
                Stop();
                Status = "Arena loading timed out. Returning to the inn room...";
                return;
            }
            if (!HyperboreaPreviewScene.IsLayoutReady(887)) { return; }
            var player = dalamud.ObjectTable.LocalPlayer;
            if (player == null) { return; }
            ((GameObject*)player.Address)->SetPosition(100, 0, 100);
            state = PreviewState.LoadingCutscene;
            timer.Restart();
            Status = "Arena ready. Loading TEA introduction...";
            if (transformationPreview)
            {
                try
                {
                    var definition = requestedScene!;
                    if (!definition.UseCameraTrack && originalCameraTrack == null)
                    {
                        var resource = dalamud.DataManager.GetFile(PerfectAlexanderNativeCamera.Path)
                            ?? throw new InvalidOperationException("Missing original transformation timeline.");
                        originalCameraTrack = new PerfectAlexanderNativeCamera(resource.Data);
                    }

                    transformation.Create(definition, definition.UseCameraTrack ? null : originalCameraTrack);
                    state = PreviewState.LoadingTransformation;
                    Status = "Loading Perfect Alexander transformation actors...";
                    var cameraMode = definition.UseCameraTrack ? "edited camera track" : "original camera curves";
                    logger.Info($"Cutscene preview: loading {definition.Actors.Count} local actors for {definition.Name} with {cameraMode}.");
                }
                catch (Exception e)
                {
                    Stop();
                    Status = e.Message;
                    logger.Error($"Transformation actor setup failed: {e}");
                }
                return;
            }
            // This encounter cutscene is not allowed by the journal's replay-row
            // check. Prepare its known resource, then join the replay controller's
            // resource-wait state; its normal UI/playback/cleanup still run.
            ((Utf8String*)((byte*)replay + 8))->SetString(Path);
            replay[1] = 2225;
            *replay = 2;
            cutscenePrepared = true;
            fixed (byte* path = Path) { prepare(ScheduleManagement.Instance(), path, 2225, 1); }
            startReplay(replay, 2225);
            logger.Info("Perfect Alexander preview: arena ready; full client replay requested for cutscene 2225.");
        }
        if (!HyperboreaPreviewScene.IsLayoutReady(887))
        {
            Stop();
            Status = "Arena changed. Returning to the inn room...";
            return;
        }
        if (transformationPreview)
        {
            try
            {
                if (state == PreviewState.LoadingTransformation)
                {
                    if (timer.Elapsed.TotalSeconds > 15) { throw new InvalidOperationException("Transformation actor loading timed out."); }
                    if (!transformation.TryPlay()) { return; }
                    state = PreviewState.Playing;
                    originalCameraObserved = false;
                    HideUi();
                    timer.Restart();
                    Status = $"Playing {transformation.Scene!.Name}.";
                    logger.Info($"Cutscene preview: {transformation.Scene.Name} started ({transformation.Scene.Duration:F2}s).");
                }
                else if (state == PreviewState.Playing)
                {
                    if (!originalCameraObserved && transformation.Scene is { UseCameraTrack: false })
                    {
                        var cameras = CameraManager.Instance();
                        // The transformation's C168 cue drives camera 3. Camera 1 is used by CUTB playback.
                        if (cameras != null && cameras->ActiveCameraIndex == 3)
                        {
                            originalCameraObserved = true;
                            logger.Info("Perfect Alexander preview: original transformation camera active.");
                        }
                    }
                    transformation.Update();
                    if (transformation.Finished) { Stop(); }
                }
            }
            catch (Exception e)
            {
                Stop();
                Status = e.Message;
                logger.Error($"Perfect Alexander transformation failed: {e}");
            }
            return;
        }
        // Replay header: state at +0 (0 idle, 1-3 loading, 4 playing), id at +4.
        // The game's own framework task advances it, including the loading overlay.
        if (state == PreviewState.LoadingCutscene)
        {
            if (*replay == 0 || timer.Elapsed.TotalSeconds > 15)
            {
                logger.Warn($"Perfect Alexander preview: replay did not start (state {*replay}).");
                Stop();
                return;
            }
            if (*replay != 4) { return; }
            state = PreviewState.Playing;
            HideUi();
            timer.Restart();
            Status = "Playing TEA introduction preview (experimental).";
            logger.Info($"Perfect Alexander preview: client replay entered playback; screen ready: {IsScreenReady()}.");
        }
        else if (*replay == 0)
        {
            Stop();
            Status = "Playback ended. Waiting for cutscene cleanup...";
        }
    }

    private void Stop()
    {
        RestoreUi();
        if (state is PreviewState.Stopping or PreviewState.FadingOut or PreviewState.Returning or PreviewState.FadingIn) { return; }
        transformation.Stop();
        if (cutscenePrepared && cancelReplay != null)
        {
            if (*replay != 0 && replay[1] == 2225)
            {
                // The client's cancel entry uses reason 5 and also dismisses
                // replay loading UI and restores the actors it hid.
                cancelReplay(replay, 5);
            }
            state = PreviewState.Stopping;
            timer.Restart();
            Status = "Waiting for cutscene cleanup before returning...";
            logger.Info("Perfect Alexander preview: native stop requested; waiting for scene cleanup.");
            return;
        }
        cutscenePrepared = false;
        BeginReturn();
    }

    private static bool HasFinishedCleanup()
    {
        var manager = ScheduleManagement.Instance();
        if (manager == null) { return false; }
        for (var controller = manager->CutSceneController; controller != null; controller = controller->LinkedList.Last)
        {
            if (controller->CutsceneId != 2225) { continue; }
            // SchedulerState virtual 4 returns flags[0x11] & 1. The client sets
            // this only AFTER CutSceneController's scene/resource cleanup, whereas
            // IsCutScenePlaying can become false before that cleanup completes.
            var finished = (delegate* unmanaged<void*, byte>)(*(nint**)controller)[4];
            return finished(controller) != 0;
        }
        return true;
    }

    private bool IsScreenReady() => !IsVisible("NowLoading") && !IsVisible("FadeMiddle") && !IsVisible("FadeBack");

    private void HideUi()
    {
        if (transformationPreview && transformation.Scene?.HideHud == false) { return; }
        hudRecoveryAvailable = true;
        var ui = RaptureAtkModule.Instance();
        if (ui == null) { return; }
        uiWasVisible ??= ui->IsUiVisible;
        if (ui->IsUiVisible) { ui->IsUiVisible = false; }
    }

    private void RestoreUi()
    {
        var ui = RaptureAtkModule.Instance();
        // The native setter can flip the HUD when called with its current visibility.
        if (uiWasVisible is bool visible && ui != null && ui->IsUiVisible != visible) { ui->IsUiVisible = visible; }
    }

    private string ClearLoadingScreen()
    {
        if (!CanClearLoadingScreen)
        {
            return "Cannot clear the overlay during a zone transition or cutscene. Stop the preview and wait for the inn to load.";
        }
        var manager = ScheduleManagement.Instance();
        if (manager == null || manager->IsCutScenePlaying() || !HasFinishedCleanup())
        {
            return "Cannot clear the overlay while native cutscene cleanup is pending.";
        }
        InitializeReplay();
        if (*replay != 0) { return "Cannot clear the overlay while the client replay is active."; }

        // Use the addon's normal hide operation. Do not change map/loading flags,
        // destroy UI objects, or release Hyperborea isolation here.
        foreach (var name in new[] { "NowLoading", "FadeMiddle", "FadeBack" })
        {
            var addon = (AtkUnitBase*)(nint)dalamud.GameGui.GetAddonByName(name);
            if (addon == null || !addon->IsVisible) { continue; }
            logger.Info($"Perfect Alexander preview: manually dismissing leftover {name} overlay in territory {dalamud.ClientState.TerritoryType}.");
            addon->Hide(true, false, 0);
        }
        return IsScreenReady() ? "Leftover loading overlays dismissed." : "Overlay dismissal requested; the client still reports an active overlay.";
    }

    private bool CanClearLoadingScreen => dalamud.ClientState.IsLoggedIn
        && dalamud.ObjectTable.LocalPlayer != null
        && state is PreviewState.Idle or PreviewState.Returning
        && HyperboreaPreviewScene.IsLayoutReady(dalamud.ClientState.TerritoryType)
        && (state != PreviewState.Returning || scene.IsOriginalLayoutReady)
        && !dalamud.Condition[ConditionFlag.BetweenAreas]
        && !dalamud.Condition[ConditionFlag.BetweenAreas51]
        && !dalamud.Condition[ConditionFlag.OccupiedInCutSceneEvent]
        && !dalamud.Condition[ConditionFlag.WatchingCutscene]
        && !dalamud.Condition[ConditionFlag.WatchingCutscene78];

    private void InitializeReplay()
    {
        if (startReplay != null) { return; }
        var start = dalamud.SigScanner.ScanText(
            "48 89 5C 24 08 57 48 83 EC 20 8B 01 8B FA 48 8B D9 85 C0");
        var cancel = dalamud.SigScanner.ScanText(
            "41 56 48 83 EC 20 83 39 04 4C 8B F1 48 89 5C 24 30 48 89 7C 24 40");
        // LEA rcx,[replay] in CutSceneController's finish notification.
        var reference = dalamud.SigScanner.ScanText(
            "44 0F B6 83 C2 01 00 00 48 8D 0D ?? ?? ?? ?? 8B D7 E8");
        prepare = (delegate* unmanaged<ScheduleManagement*, byte*, uint, byte, byte>)dalamud.SigScanner.ScanText(
            "48 89 5C 24 08 48 89 6C 24 10 48 89 74 24 18 48 89 7C 24 20 41 56 48 83 EC 20 48 8B 59 38 41 0F B6 E9");
        replay = (int*)(reference + 15 + *(int*)(reference + 11));
        cancelReplay = (delegate* unmanaged<int*, uint, void>)cancel;
        startReplay = (delegate* unmanaged<int*, uint, void>)start;
    }

    private bool IsVisible(string name)
    {
        var addon = (AtkUnitBase*)(nint)dalamud.GameGui.GetAddonByName(name);
        return addon != null && addon->IsVisible;
    }

    private void BeginReturn()
    {
        // Native replay cleanup can also change HUD visibility. Reapply the saved
        // state after it finishes, even if Stop already restored it for recovery.
        RestoreUi();
        if (scene.OwnsSession)
        {
            if (disposing) { LoadReturnScene(); }
            else
            {
                automaticUiHideWasDisabled = dalamud.PluginInterface.UiBuilder.DisableAutomaticUiHide;
                dalamud.PluginInterface.UiBuilder.DisableAutomaticUiHide = true;
                state = PreviewState.FadingOut;
                transitionTimer.Restart();
                Status = "Fading out before returning to the inn...";
            }
        }
        else
        {
            uiWasVisible = null;
            IsActive = false;
            state = PreviewState.Idle;
            timer.Reset();
        }
    }

    private void LoadReturnScene()
    {
        state = PreviewState.Returning;
        returnOverlayCleared = false;
        timer.Restart();
        Status = "Returning to the inn room...";
        try { scene.BeginReturn(); }
        catch (Exception e)
        {
            EndTransition();
            Status = "Return failed. Hyperborea remains enabled; use its Revert control.";
            logger.Error($"Preview return request failed: {e}");
        }
    }

    private void EndTransition()
    {
        if (automaticUiHideWasDisabled is bool previous)
        {
            dalamud.PluginInterface.UiBuilder.DisableAutomaticUiHide = previous;
        }
        automaticUiHideWasDisabled = null;
        transitionTimer.Reset();
    }
}
