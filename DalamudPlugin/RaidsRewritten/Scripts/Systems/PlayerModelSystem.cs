using System;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.GameFunctions;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Interop.Structs;
using RaidsRewritten.Log;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Scripts.Conditions;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Systems;

public unsafe class PlayerModelSystem(Configuration configuration, ILogger logger) : ISystem
{
    private record struct Redraw(bool IsInvisible = false);

    private readonly Configuration configuration = configuration;

    private const float zScale = 0.1f;

    public void Register(World world)
    {
        world.System<Flattened.Component>()
            .With<Player.Component>().Up()
            .Each((e, ref status) =>
            {
                var playerEntity = e.Parent();
                if (!playerEntity.TryGet<Player.Component>(out var player)) { return; }
                if (player.PlayerCharacter == null) { return; }
                var pPlayerGameObject = (GameObject*)player.PlayerCharacter.Address;
                if (pPlayerGameObject == null) { return; }
                var pPlayerDrawObject = pPlayerGameObject->DrawObject;
                if (pPlayerDrawObject == null) { return; }

                if (configuration.EverythingDisabled)
                {
                    if (status.OriginalSet)
                    {
                        pPlayerDrawObject->Scale.Z = status.OriginalZ;
                        pPlayerDrawObject->Rotation = status.OriginalRotation;
                    }
                    return;
                }

                if (pPlayerDrawObject->Scale.Z != zScale)
                {
                    status.OriginalSet = true;
                    status.OriginalZ = pPlayerDrawObject->Scale.Z;
                    pPlayerDrawObject->Scale.Z = zScale;
                }

                // check if player model is facing up, make it if not
                var playerModelFacing = Vector3.Transform(new Vector3(0, 0, 1), pPlayerDrawObject->Rotation);
                float alignment = Vector3.Dot(playerModelFacing, new Vector3(0, 1, 0));
                if (alignment < 0.99f)
                {
                    status.OriginalSet = true;
                    status.OriginalRotation = pPlayerDrawObject->Rotation;
                    var maths = FFXIVClientStructs.FFXIV.Common.Math.Quaternion.CreateFromAxisAngle(new Vector3(-1, 0, 0), MathF.PI / 2);
                    pPlayerDrawObject->Rotation = Quaternion.Normalize(pPlayerDrawObject->Rotation * maths);
                }
            });

        world.Observer<Flattened.Component>()
            .With<Player.Component>().Up().Filter()
            .Event(Ecs.OnRemove)
            .Each((e, ref status) =>
            {
                var playerEntity = e.Parent();
                if (!playerEntity.TryGet<Player.Component>(out var player)) { return; }
                if (player.PlayerCharacter == null) { return; }
                var pPlayerGameObject = (GameObject*)player.PlayerCharacter.Address;
                if (pPlayerGameObject == null) { return; }
                var pPlayerDrawObject = pPlayerGameObject->DrawObject;
                if (pPlayerDrawObject == null) { return; }

                if (configuration.EverythingDisabled)
                {
                    if (status.OriginalSet)
                    {
                        pPlayerDrawObject->Scale.Z = status.OriginalZ;
                        pPlayerDrawObject->Rotation = status.OriginalRotation;
                    }
                    return;
                }

                playerEntity.Set(new Flattened.FallingOff(status.OriginalZ, status.OriginalRotation));
                e.Stage().CsWorld().Entity()
                    .Set(new ActorVfx("vfx/common/eff/toad_smk0f.avfx"))
                    .Set(new Scale(new Vector3(1.5f)))
                    .ChildOf(playerEntity);
            });

        world.System<Flattened.FallingOff, Player.Component>()
            .Each((Iter it, int i, ref Flattened.FallingOff component, ref Player.Component player) =>
            {
                component.ElapsedTime -= it.DeltaTime();

                if (component.ElapsedTime > 0 && !configuration.EverythingDisabled) { return; }
                var e = it.Entity(i);
                if (player.PlayerCharacter == null)
                {
                    e.Remove<Flattened.FallingOff>();
                    return;
                }
                var pPlayerGameObject = (GameObject*)player.PlayerCharacter.Address;
                if (pPlayerGameObject == null)
                {
                    e.Remove<Flattened.FallingOff>();
                    return;
                }
                var pPlayerDrawObject = pPlayerGameObject->DrawObject;
                if (pPlayerDrawObject == null)
                {
                    e.Remove<Flattened.FallingOff>();
                    return;
                }

                pPlayerDrawObject->Scale.Z = component.OriginalZ;
                pPlayerDrawObject->Rotation = component.OriginalRotation;

                e.Remove<Flattened.FallingOff>();
            });

        world.Observer<ModelOverride>()
            .With<Player.Component>().Up().Filter()
            .Event(Ecs.OnSet)
            .Each((Iter it, int i, ref ModelOverride modelOverride) =>
            {
                if (configuration.EverythingDisabled) { return; }

                var playerEntity = it.Entity(i).Parent();
                if (!playerEntity.TryGet<Player.Component>(out var player)) { return; }
                if (TryGetModelContainer(player.PlayerCharacter, out var modelContainer))
                {
                    modelContainer->ModelCharaId = modelOverride.Id;
                    player.PlayerCharacter!.Native()->Scale = modelOverride.Scale;

                    it.Stage().Entity()
                        .Set(new ActorVfx("vfx/common/eff/toad_smk0f.avfx"))
                        .ChildOf(playerEntity);
                    playerEntity.Set(new Redraw());
                }
            });

        world.System<ModelOverride, Player.Component>()
            .TermAt(1).Up()
            .Each((ref ModelOverride modelOverride, ref Player.Component player) =>
            {
                if (player.PlayerCharacter == null) { return; }
                if (player.PlayerCharacter.IsDead)
                {
                    player.PlayerCharacter.Native()->DrawOffset = default;
                }
                else
                {
                    player.PlayerCharacter.Native()->DrawOffset = new(0, modelOverride.DrawOffsetY, 0);
                }
            });

        world.Observer<ModelOverride>()
            .With<Player.Component>().Up().Filter()
            .Event(Ecs.OnRemove)
            .Each((Entity e, ref ModelOverride _) =>
            {
                var playerEntity = e.Parent();

                var overrideId = 0;
                var overrideDrawOffset = Vector3.Zero;
                // Look for other model overrides
                e.Children(child =>
                {
                    if (child != e && child.TryGet<ModelOverride>(out var mo))
                    {
                        overrideId = mo.Id;
                        overrideDrawOffset = new(0, mo.DrawOffsetY, 0);
                    }
                });

                if (!playerEntity.TryGet<Player.Component>(out var player)) { return; }
                if (TryGetModelContainer(player.PlayerCharacter, out var modelContainer) &&
                    modelContainer->ModelCharaId != overrideId)
                {
                    modelContainer->ModelCharaId = overrideId;
                    player.PlayerCharacter!.Native()->DrawOffset = overrideDrawOffset;
                    player.PlayerCharacter!.Native()->Scale = 1;

                    if (!configuration.EverythingDisabled)
                    {
                        world.Entity()
                            .Set(new ActorVfx("vfx/common/eff/toad_smk0f.avfx"))
                            .ChildOf(playerEntity);
                    }
                    playerEntity.Set(new Redraw());
                }
            });

        world.System<Player.Component, Redraw>()
            .Each((Entity e, ref Player.Component player, ref Redraw redraw) =>
            {
                if (TryGetDrawState(player.PlayerCharacter, out var drawState))
                {
                    if (!redraw.IsInvisible)
                    {
                        *drawState |= DrawState.Invisibility;
                        redraw.IsInvisible = true;
                    }
                    else
                    {
                        *drawState &= ~DrawState.Invisibility;
                        e.Remove<Redraw>();
                    }
                }
            });
    }

    private bool TryGetModelContainer(IBattleChara? battleChara, out ModelContainer* modelContainer)
    {
        modelContainer = default;
        if (battleChara == null) { return false; }
        var chara = battleChara.Character();
        if (chara == null) { return false; }
        modelContainer = &chara->ModelContainer;
        return true;
    }

    private bool TryGetDrawState(IGameObject? gameObject, out DrawState* drawState)
    {
        drawState = null;
        if (gameObject == null) { return false; }
        var go = (GameObject*)gameObject.Address;
        if (go == null) { return false; }
        drawState = (DrawState*)&go->RenderFlags;
        return drawState != null;
    }
}
