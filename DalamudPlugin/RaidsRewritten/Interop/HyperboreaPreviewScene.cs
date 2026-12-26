using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using RaidsRewritten.Log;

namespace RaidsRewritten.Interop;

// Hyperborea has no public IPC API. Use its installed instance's existing
// isolation and zone restoration rather than implementing another packet filter.
// Interface verified with Hyperborea 1.0.1.2 and https://github.com/kawaii/Hyperborea.
public unsafe sealed class HyperboreaPreviewScene(DalamudServices dalamud, ILogger logger) : IDisposable
{
    private const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private object? plugin;
    private object? interaction;
    private object? sendHook;
    private object? receiveHook;
    private object? messageHook;
    private object[] firewallHooks = [];
    private FieldInfo enabled = null!;
    private FieldInfo savedPosition = null!;
    private FieldInfo savedZone = null!;
    private FieldInfo instance = null!;
    private MethodInfo revert = null!;
    private MethodInfo disableInteraction = null!;
    private PropertyInfo sendEnabled = null!;
    private PropertyInfo receiveEnabled = null!;
    private PropertyInfo messageEnabled = null!;
    private PropertyInfo interactionEnabled = null!;
    private uint originalTerritory;
    private Vector3 originalPosition;
    private float originalRotation;
    private byte? originalWeather;
    private (uint SceneId, ushort BgmId, float Volume, BGMSystem.PlayState PlayState, BGMSystem.SituationKind Situation)[]? savedBgm;
    private bool savedLastingBgm;
    private bool savedContinueBgm;
    private readonly Stopwatch returnTimer = new();
    private bool cleanupQueued;
    private bool disposed;
    public bool OwnsSession { get; private set; }
    public bool IsReturning { get; private set; }
    public bool IsOriginalLayoutReady => IsLayoutReady(originalTerritory);

    public bool IsCurrent => OwnsSession && ReferenceEquals(instance.GetValue(null), plugin)
        && dalamud.PluginInterface.GetPlugin(instance.Module.Assembly)?.IsLoaded == true;

    public bool FiltersEnabled => OwnsSession
        && (bool)enabled.GetValue(plugin)!
        && (bool)sendEnabled.GetValue(sendHook)!
        && (bool)receiveEnabled.GetValue(receiveHook)!
        && (bool)messageEnabled.GetValue(messageHook)!
        && (bool)interactionEnabled.GetValue(interaction)!;

    public static bool IsLayoutReady(uint territory)
    {
        var world = LayoutWorld.Instance();
        var layout = world == null ? null : world->ActiveLayout;
        return layout != null && layout->TerritoryTypeId == territory && layout->InitState == 7;
    }

    public void Begin()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        // Unloaded plugin contexts can remain in the AppDomain until collected
        var assembly = AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(a =>
            a.GetName().Name == "Hyperborea" && dalamud.PluginInterface.GetPlugin(a)?.IsLoaded == true)
            ?? throw new InvalidOperationException("Enable Hyperborea and wait for it to finish loading before previewing.");

        var type = assembly.GetType("Hyperborea.Hyperborea", true)!;
        var utils = assembly.GetType("Hyperborea.Utils", true)!;
        var ui = assembly.GetType("Hyperborea.Gui.UI", true)!;

        instance = Field(type, "P");
        plugin = instance.GetValue(null) ?? throw new InvalidOperationException("Hyperborea is loaded but its instance is not ready. Retry after initialization.");
        enabled = Field(type, "Enabled");

        if ((bool)enabled.GetValue(plugin)!) {
            throw new InvalidOperationException("Exit your current Hyperborea session before previewing.");
        }

        if (!(bool)Field(type, "AllowedOperation").GetValue(plugin)!)
        {
            throw new InvalidOperationException("Hyperborea's opcode safeguards are not ready. Update them in Hyperborea first.");
        }

        if ((bool)Field(type, "Bypass").GetValue(plugin)!
            || !(bool)Method(utils, "IsInInnInternal").Invoke(null, null)!)
        {
            throw new InvalidOperationException("Start the preview from an inn room with Hyperborea's bypass disabled.");
        }

        object?[] reasons = [null];
        if (!(bool)Method(utils, "CanEnablePlugin").Invoke(null, reasons)!)
        {
            throw new InvalidOperationException("Hyperborea cannot start: " + string.Join(", ", (IEnumerable<string>)reasons[0]!));
        }

        // CanEnablePlugin does not include the UI's separate mounted check
        if (dalamud.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
        {
            throw new InvalidOperationException("Dismount before starting the preview.");
        }

        var memory = Field(type, "Memory").GetValue(plugin)!;
        var memoryType = memory.GetType();

        interaction = Field(memoryType, "TargetSystem_InteractWithObjectHook").GetValue(memory)!;
        sendHook = Field(memoryType, "PacketDispatcher_OnSendPacketHook").GetValue(memory)!;
        receiveHook = Field(memoryType, "PacketDispatcher_OnReceivePacketHook").GetValue(memory)!;
        messageHook = Field(memoryType, "IsAllowedToReceiveDirectMessagesHook").GetValue(memory)!;
        firewallHooks = [sendHook, receiveHook, messageHook];

        foreach (var hook in firewallHooks)
        {
            _ = Method(hook.GetType(), "Enable");
            _ = Method(hook.GetType(), "Pause");
        }

        var enableInteraction = Method(interaction.GetType(), "Enable");
        disableInteraction = Method(interaction.GetType(), "Pause");
        sendEnabled = Property(sendHook.GetType(), "IsEnabled");
        receiveEnabled = Property(receiveHook.GetType(), "IsEnabled");
        messageEnabled = Property(messageHook.GetType(), "IsEnabled");
        interactionEnabled = Property(interaction.GetType(), "IsEnabled");
        var loadZone = Method(utils, "LoadZone");
        revert = Method(utils, "Revert");
        savedPosition = Field(ui, "SavedPos");
        savedZone = Field(ui, "SavedZoneState");

        if (savedPosition.GetValue(null) != null || savedZone.GetValue(null) != null)
        {
            throw new InvalidOperationException("Revert the previous zone in Hyperborea before previewing.");
        }

        originalTerritory = dalamud.ClientState.TerritoryType;
        if (!IsLayoutReady(originalTerritory)) {
            throw new InvalidOperationException("Wait for the inn room to finish loading.");
        }

        var player = dalamud.ObjectTable.LocalPlayer ?? throw new InvalidOperationException("The local player is not available.");
        originalPosition = player.Position;
        originalRotation = player.Rotation;
        var snapshot = Activator.CreateInstance(assembly.GetType("Hyperborea.SavedZoneState", true)!, originalTerritory, originalPosition);
        var positionType = Nullable.GetUnderlyingType(savedPosition.FieldType)
            ?? throw new InvalidOperationException("Hyperborea's saved position type is incompatible.");
        var positionAndRotation = Activator.CreateInstance(positionType, originalPosition, originalRotation)
            ?? throw new InvalidOperationException("Could not create Hyperborea's saved position.");
        savedPosition.SetValue(null, positionAndRotation);
        savedZone.SetValue(null, snapshot);
        OwnsSession = true;
        enabled.SetValue(plugin, true);

        // Enable only the isolation hooks. EnableFirewall also installs a flight
        // hook whose delegate fails verification on this client; previews do not need it.
        foreach (var hook in firewallHooks) { Method(hook.GetType(), "Enable").Invoke(hook, null); }
        enableInteraction.Invoke(interaction, null);
        if (!IsCurrent || !FiltersEnabled) {
            throw new InvalidOperationException("Hyperborea's packet and interaction filters did not enable.");
        }

        CaptureBgm();

        var environment = EnvManager.Instance();
        originalWeather = environment == null ? null : environment->ActiveWeather;
        loadZone.Invoke(null, [887u, false, false, 0, 0, 1, 1, 0]);
    }

    public void BeginReturn()
    {
        if (!OwnsSession || IsReturning) { return; }
        if (!IsCurrent) { throw new InvalidOperationException("Hyperborea unloaded before the preview could return."); }
        // Keep both filters enabled until the original layout has finished loading.
        revert.Invoke(null, null);
        IsReturning = true;
        returnTimer.Restart();
    }

    public bool TryFinishReturn()
    {
        if (!OwnsSession) { return true; }
        if (!IsCurrent) { throw new InvalidOperationException("Hyperborea unloaded during the preview return."); }
        if (!IsLayoutReady(originalTerritory)) { return false; }

        var player = dalamud.ObjectTable.LocalPlayer;
        if (player == null) { return false; }

        var obj = (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)player.Address;
        obj->SetPosition(originalPosition.X, originalPosition.Y, originalPosition.Z);
        obj->SetRotation(originalRotation);

        RestoreBgm();

        var environment = EnvManager.Instance();
        if (environment != null && originalWeather is byte weather)
        {
            environment->ActiveWeather = weather;
            environment->TransitionTime = 0.5f;
        }

        originalWeather = null;
        disableInteraction.Invoke(interaction, null);
        foreach (var hook in firewallHooks) {
            Method(hook.GetType(), "Pause").Invoke(hook, null);
        }

        enabled.SetValue(plugin, false);
        savedPosition.SetValue(null, null);
        savedZone.SetValue(null, null);
        OwnsSession = false;
        IsReturning = false;

        return true;
    }

    public void ReleaseOnLogout()
    {
        savedBgm = null;
        originalWeather = null;

        if (!IsCurrent) { return; }

        disableInteraction.Invoke(interaction, null);
        foreach (var hook in firewallHooks) {
            Method(hook.GetType(), "Pause").Invoke(hook, null);
        }

        enabled.SetValue(plugin, false);
        savedPosition.SetValue(null, null);
        savedZone.SetValue(null, null);
        OwnsSession = false;
        IsReturning = false;
    }

    private void CaptureBgm()
    {
        var bgm = BGMSystem.Instance();
        if (bgm == null) { return; }

        savedBgm = new (uint, ushort, float, BGMSystem.PlayState, BGMSystem.SituationKind)[bgm->Scenes.Count];
        for (var i = 0; i < savedBgm.Length; i++)
        {
            ref var musicScene = ref bgm->Scenes[i];
            savedBgm[i] = (musicScene.SceneId, musicScene.BgmId, musicScene.InitialVolume, musicScene.PlayState, musicScene.SituationKind);
        }

        savedLastingBgm = bgm->LastingBGM;
        savedContinueBgm = bgm->ContinueBGMUntilWarp;
        logger.Info($"Perfect Alexander preview: captured BGM layers {string.Join(", ", savedBgm.Select(s => $"{s.SceneId}:{s.BgmId}/{s.PlayState}"))}.");
    }

    private void RestoreBgm()
    {
        var bgm = BGMSystem.Instance();
        if (savedBgm == null || bgm == null) { return; }
        // SetBGM(0) alone leaves an active layer playing. ResetBGM only resets
        // paused layers, so pause/reset each layer before restoring its request.
        foreach (var musicScene in savedBgm)
        {
            ref var current = ref bgm->Scenes[(int)musicScene.SceneId];
            current.PlayState = BGMSystem.PlayState.Paused;
            bgm->ResetBGM(musicScene.SceneId);
            current.SituationKind = musicScene.Situation;
            // Submit zero requests too, event/battle requests notify the native
            // selector to reevaluate the active music after the layer reset.
            BGMSystem.SetBGM(musicScene.BgmId, musicScene.SceneId,
                enableCustomFade: true, fadeOutMs: 400, fadeInMs: 400, initialVolume: musicScene.Volume);
            current.PlayState = musicScene.PlayState;
        }
        bgm->LastingBGM = savedLastingBgm;
        bgm->ContinueBGMUntilWarp = savedContinueBgm;
        savedBgm = null;

        logger.Info("Perfect Alexander preview: restored pre-preview BGM layers and playback states.");
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        if (!IsCurrent)
        {
            ReleaseReferences();
            return;
        }

        // Keep the live session until the original layout can be restored
        try {
            BeginReturn();
        } catch (Exception e) {
            logger.Error($"Return through Hyperborea's Revert control: {e}");
            ReleaseReferences();
            return;
        }

        cleanupQueued = true;
        dalamud.Framework.Update += FinishReturnAfterUnload;
    }

    private void FinishReturnAfterUnload(IFramework framework)
    {
        try
        {
            if (!TryFinishReturn() && returnTimer.Elapsed.TotalSeconds <= 30) { return; }
            if (OwnsSession) { logger.Error("Preview return timed out. Hyperborea remains enabled; use its Revert control."); }
        } catch (Exception e) { logger.Error($"Preview return failed. Hyperborea remains enabled; use its Revert control: {e}"); }
        ReleaseReferences();
    }

    private void ReleaseReferences()
    {
        if (cleanupQueued)
        {
            dalamud.Framework.Update -= FinishReturnAfterUnload;
            cleanupQueued = false;
        }

        OwnsSession = IsReturning = false;
        savedBgm = null;
        // Reflection metadata also keeps Hyperborea's load context alive
        plugin = interaction = sendHook = receiveHook = messageHook = null;
        firewallHooks = [];
        enabled = savedPosition = savedZone = instance = null!;
        revert = disableInteraction = null!;
        sendEnabled = receiveEnabled = messageEnabled = interactionEnabled = null!;
    }

    private static FieldInfo Field(Type type, string name) => type.GetField(name, Fields) ?? throw new MissingFieldException(type.FullName, name);
    private static MethodInfo Method(Type type, string name) => type.GetMethod(name, Fields) ?? throw new MissingMethodException(type.FullName, name);
    private static PropertyInfo Property(Type type, string name) => type.GetProperty(name, Fields) ?? throw new MissingMemberException(type.FullName, name);
}
