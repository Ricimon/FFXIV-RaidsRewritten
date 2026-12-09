using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using RaidsRewritten.Interop.Structs;

namespace RaidsRewritten.Scripts.Components;

public record struct Prop(WeaponCreateInfo Path, PropObject? PropObject = null);
