using Dalamud.Hooking;
using Dalamud.Utility.Signatures;
using RaidsRewritten.Log;

namespace RaidsRewritten.Interop;

public sealed class CutsceneCameraOverride(DalamudServices dalamud, ILogger logger) : IDalamudHook
{
    public bool Enabled
    {
        get => (TransitionCameraHook?.IsEnabled ?? false) || (IntroCameraHook?.IsEnabled ?? false);
        set
        {
            if (value)
            {
                TransitionCameraHook?.Enable();
                IntroCameraHook?.Enable();
            }
            else
            {
                TransitionCameraHook?.Disable();
                IntroCameraHook?.Disable();
            }
        }
    }

    /*
     * For future reference
     * Camera found by checking last non-null FFXIV::Client::Graphics::Scene::CameraManager
     * Sig found by checking what modifies FFXIV::Client::Graphics::Scene::Camera during forced cs
     */
    private unsafe delegate void TransitionCameraDelegate(byte* a1);
    [Signature("40 56 48 83 EC 50 80 39 00 ", DetourName = nameof(TransitionCameraDetour))]
    private Hook<TransitionCameraDelegate>? TransitionCameraHook { get; set; } = null!;

    // Transition cutscene and intro cutscenes operate through different methods
    private unsafe delegate void IntroCameraDelegate(int* a1, float* a2);
    [Signature("E8 ?? ?? ?? ?? 80 BB ?? ?? ?? ?? ?? 75 12 C6 83 ?? ?? ?? ?? ??", DetourName = nameof(IntroCameraDetour))]
    private Hook<IntroCameraDelegate>? IntroCameraHook { get; set; } = null!;

    public void HookToDalamud()
    {
        dalamud.GameInteropProvider.InitializeFromAttributes(this);
    }

    public void Dispose()
    {
        TransitionCameraHook?.Dispose();
        IntroCameraHook?.Dispose();
    }

    private unsafe void TransitionCameraDetour(byte* a1)
    {
        //SpectatorHook!.Original(a1);
        //logger.Info("transition camera detour, {0}", *a1);
    }

    private unsafe void IntroCameraDetour(int* a1, float* a2)
    {
        //SpectatorHook!.Original(a1);
        //logger.Info("intro camera detour, {0}", *a1);
    }
}
