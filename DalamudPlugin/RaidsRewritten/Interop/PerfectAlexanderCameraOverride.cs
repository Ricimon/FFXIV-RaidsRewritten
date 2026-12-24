using System;
using System.Diagnostics;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using RaidsRewritten.Cutscenes;
using RaidsRewritten.Log;
using SceneCamera = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera;
using SceneObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Object;

namespace RaidsRewritten.Interop;

public unsafe sealed class PerfectAlexanderCameraOverride(
    DalamudServices dalamud,
    Configuration configuration,
    PerfectAlexanderCutscenePreview cutscenePreview,
    PerfectAlexanderTransformation scenePlayer,
    ILogger logger) : IDalamudHook
{
    public const string SettingKey = "TEA Rewritten.PerfectAlexanderArenaPan";

    private const uint TerritoryId = 887;
    // BossMod TEA: AlexanderPrime; PerfectAlexander (the combat actor).
    private const uint AlexanderPrimeBaseId = 0x2C53;
    private const uint PerfectAlexanderBaseId = 0x2C55;
    private readonly Stopwatch playback = new();
    private Hook<SceneObject.Delegates.UpdateRender>? renderHook;
    private nint renderAddress;
    private nint overriddenCamera;
    private bool transitionReady;
    private bool transitionPlayed;
    private bool hookFailed;
    private PerfectAlexanderNativeCamera.Pose? originalPose;

    public void HookToDalamud()
    {
        dalamud.Framework.Update += OnFrameworkUpdate;
    }

    public void Dispose()
    {
        dalamud.Framework.Update -= OnFrameworkUpdate;
        Stop();
        renderHook?.Dispose();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (configuration.EverythingDisabled
            || (scenePlayer.IsPlaying ? !HasSceneCamera : !configuration.GetEncounterSetting(SettingKey, false))
            || (dalamud.ClientState.TerritoryType != TerritoryId && !cutscenePreview.IsActive)
            || dalamud.ObjectTable.LocalPlayer == null)
        {
            Stop();
            transitionReady = false;
            transitionPlayed = false;
            return;
        }

        bool primeHasReset = false;
        bool perfectAlexanderTargetable = false;
        foreach (var obj in dalamud.ObjectTable)
        {
            if (obj is not IBattleChara actor) { continue; }
            if (actor.BaseId == AlexanderPrimeBaseId)
            {
                primeHasReset = actor.CurrentHp > 1;
                if (actor.CurrentHp == 1 && !actor.IsCasting)
                {
                    transitionReady = true;
                }
            }
            if (actor.BaseId == PerfectAlexanderBaseId && actor.IsTargetable)
            {
                perfectAlexanderTargetable = true;
            }
        }

        if (primeHasReset && !cutscenePreview.IsActive && !scenePlayer.IsPlaying)
        {
            Stop();
            transitionReady = false;
            transitionPlayed = false;
            return;
        }

        var manager = CameraManager.Instance();
        if (manager == null) { Stop(); return; }

        var cutsceneCamera = manager->LowCutCamera;
        var manualCamera = scenePlayer.IsPlaying ? manager->GetActiveCamera() : null;
        bool cutsceneActive = manualCamera != null || (manager->ActiveCameraIndex == 1 && cutsceneCamera != null);
        if (playback.IsRunning)
        {
            if (!cutsceneActive || (perfectAlexanderTargetable && !cutscenePreview.IsActive && !scenePlayer.IsPlaying) || playback.Elapsed.TotalSeconds > 90)
            {
                Stop();
            }
            if (manualCamera == null || overriddenCamera == (nint)(&manualCamera->SceneCamera)) { return; }
            Stop();
        }

        if ((!cutscenePreview.IsActive && !scenePlayer.IsPlaying && (!transitionReady || transitionPlayed || perfectAlexanderTargetable))
            || !cutsceneActive || hookFailed) { return; }

        var scene = manualCamera != null ? &manualCamera->SceneCamera : &cutsceneCamera->SceneCamera;
        var address = (nint)scene->VirtualTable->UpdateRender;
        try
        {
            if (renderHook == null || renderAddress != address)
            {
                renderHook?.Dispose();
                renderHook = dalamud.GameInteropProvider.HookFromAddress<SceneObject.Delegates.UpdateRender>(address, UpdateRenderDetour);
                renderAddress = address;
            }
            overriddenCamera = (nint)scene;
            transitionPlayed = true;
            playback.Restart();
            renderHook.Enable();
        }
        catch (Exception e)
        {
            Stop();
            hookFailed = true;
            logger.Error($"Could not enable Perfect Alexander arena camera: {e}");
        }
    }

    private void Stop()
    {
        renderHook?.Disable();
        overriddenCamera = 0;
        originalPose = null;
        playback.Reset();
    }

    private void UpdateRenderDetour(SceneObject* self)
    {
        var manager = CameraManager.Instance();
        if ((nint)self != overriddenCamera || manager == null
            || (!scenePlayer.IsPlaying && manager->ActiveCameraIndex != 1)
            || configuration.EverythingDisabled || (scenePlayer.IsPlaying ? !HasSceneCamera : !configuration.GetEncounterSetting(SettingKey, false))
            || (dalamud.ClientState.TerritoryType != TerritoryId && !cutscenePreview.IsActive))
        {
            renderHook!.Original(self);
            return;
        }

        // Override only the camera submitted to the renderer. The cutscene keeps
        // updating its own camera, so releasing the override needs no saved pointers.
        var camera = (SceneCamera*)self;
        var position = camera->Position;
        var lookAt = camera->LookAtVector;
        var view = camera->ViewMatrix;
        Vector3 eye, target;
        float? fieldOfView = null;
        if (scenePlayer.IsPlaying && scenePlayer.OriginalCameraTrack is { } originalTrack)
        {
            if (manager->ActiveCameraIndex == 3)
            {
                renderHook!.Original(self);
                return;
            }
            if (originalTrack.TrySample(scenePlayer.Elapsed, out var sample))
            {
                if (originalPose == null) { logger.Info("Perfect Alexander preview: replaying original camera curves."); }
                originalPose = sample;
            }
            if (originalPose is not { Weight: > 0 } pose)
            {
                renderHook!.Original(self);
                return;
            }
            eye = Vector3.Lerp(position, pose.Eye, pose.Weight);
            target = Vector3.Lerp(lookAt, pose.Target, pose.Weight);
            if (camera->RenderCamera != null)
            {
                var current = camera->RenderCamera->FoV;
                fieldOfView = current + (pose.FoV - current) * pose.Weight;
            }
        }
        else if (scenePlayer.IsPlaying) { (eye, target) = scenePlayer.Scene!.CameraAt(scenePlayer.Elapsed); }
        else
        {
            float angle = (float)playback.Elapsed.TotalSeconds * MathF.Tau / 60;
            eye = new Vector3(100 + 24 * MathF.Sin(angle), 12, 100 + 24 * MathF.Cos(angle));
            target = new Vector3(100, 4, 100);
        }
        camera->Position = eye;
        camera->LookAtVector = target;
        camera->ViewMatrix = Matrix4x4.CreateLookAt(eye, target, Vector3.UnitY);
        var renderCamera = fieldOfView.HasValue ? camera->RenderCamera : null;
        var previousFoV = renderCamera == null ? 0 : renderCamera->FoV;
        bool overrideLens = renderCamera != null && fieldOfView is > 0 and < MathF.PI;
        if (overrideLens)
        {
            renderCamera->FoV = fieldOfView.GetValueOrDefault();
        }
        try
        {
            renderHook!.Original(self);
        }
        finally
        {
            camera->Position = position;
            camera->LookAtVector = lookAt;
            camera->ViewMatrix = view;
            // UpdateRender builds the frame's projection from FoV. Subsequent
            // render passes consume that matrix after this callback returns.
            if (overrideLens) { renderCamera->FoV = previousFoV; }
        }
    }

    private bool HasSceneCamera => scenePlayer.IsPlaying
        && (scenePlayer.Scene is { UseCameraTrack: true, Camera.Count: > 0 } || scenePlayer.OriginalCameraTrack != null);
}
