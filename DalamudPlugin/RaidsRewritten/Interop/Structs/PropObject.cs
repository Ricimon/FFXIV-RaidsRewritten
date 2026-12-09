// Adapted from https://github.com/Etheirys/Brio/blob/main/Brio/Game/WorldObjects/Objects/BrioPropObject.cs
// 94cbaa2
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

using CSObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Object;
using CSWeapon = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Weapon;
using CSWorld = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.World;

namespace RaidsRewritten.Interop.Structs;

public unsafe class PropObject
{
    public CSWeapon* Weapon;

    public void Create(WeaponCreateInfo model)
    {
        Weapon = CSWeapon.Create(&model);
        if (Weapon is null)
            return;

        CSWorld.Instance()->AddChild((CSObject*)Weapon);
        Weapon->OnAddedToWorld();
    }

    public void SetTransform(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        if (Weapon == null) { return; }
        Weapon->Position = position;
        Weapon->Rotation = rotation;
        Weapon->Scale = scale;

        Weapon->IsTransformChanged = true;

        Weapon->NotifyTransformChanged();
        Weapon->UpdateTransforms(false);
    }

    public void Destroy()
    {
        if (Weapon == null) { return; }
        Weapon->CleanupRender();
        Weapon->Dtor(1);
        Weapon = null;
    }
}
