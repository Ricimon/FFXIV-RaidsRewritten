using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using AsyncAwaitBestPractices;
using ECommons.Hooks;
using ECommons.Hooks.ActionEffectTypes;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Network;
using RaidsRewritten.Scripts.Attacks.Omens;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Encounters.TEA;

public class SuperJumpCrystal : Mechanic
{
    private const uint SuperJumpActionId = 18506;
    // Same wait as Super Super Jump for him to land
    private const float LandingDelay = 0.75f;

    private readonly List<Entity> attacks = [];

    private int superJumpCount = 0;

    public override void Reset()
    {
        foreach (var attack in attacks)
        {
            attack.SafeDestruct();
        }
        attacks.Clear();
        superJumpCount = 0;
    }

    public override void OnDirectorUpdate(DirectorUpdateCategory a3)
    {
        if (a3 == DirectorUpdateCategory.Wipe ||
            a3 == DirectorUpdateCategory.Recommence)
        {
            Reset();
        }
    }

    public override void OnCombatEnd()
    {
        Reset();
    }

    public override void OnActionEffectEvent(ActionEffectSet set)
    {
        if (set.Action == null) { return; }
        if (set.Action.Value.RowId != SuperJumpActionId) { return; }

        List<ulong> hitPlayers = [];
        foreach (var target in set.TargetEffects)
        {
            var targetEntity = CommonQueries.AllPlayersQuery.Find((Entity e, ref Player.Component player) =>
            {
                return player.PlayerCharacter?.GameObjectId == target.TargetID;
            });
            if (targetEntity.IsValid() && targetEntity.TryGet(out Player.ContentId contentId))
            {
                hitPlayers.Add(contentId.Value);
            }
        }

        // Super Jump is aimed at the spot he lands on
        var landingPosition = set.Position;
        var requestId = NextRequestId();
        attacks.Add(DelayedAction.Create(Stage,
            () => SendStartMechanic(requestId, landingPosition, hitPlayers), LandingDelay));
    }

    public override void DebugSimulate()
    {
        var player = Dalamud.ObjectTable.LocalPlayer;
        if (player == null) { return; }
        SendStartMechanic(Guid.NewGuid().ToString(), player.Position, [Dalamud.PlayerState.ContentId]);
    }

    public override void OnNetworkMechanicCommand(Message.RunMechanicCommandPayload payload)
    {
        if (string.IsNullOrEmpty(payload.extraData)) { return; }

        var position = new Vector3(payload.worldPositionX ?? default, payload.worldPositionY ?? default, payload.worldPositionZ ?? default);
        var arguments = payload.extraData.Split(',');

        switch (payload.mechanicCommandId)
        {
            // The fake Super Jump only tethers its target
            case (int)NetworkMechanicCommand.TeaUpdateWormholeSuperJump:
                {
                    if (arguments.Length < 8) { return; }
                    if (!int.TryParse(arguments[0], CultureInfo.InvariantCulture, out var phase)) { return; }
                    if (phase != (int)WormholeSuperJump.Phase.Land) { return; }

                    SendStartMechanic(NextRequestId(), position, ParseContentIds(arguments[7..]));
                }
                break;

            case (int)NetworkMechanicCommand.TeaTetherSuperJumpCrystal:
                {
                    if (arguments.Length < 2) { return; }
                    if (!BigInteger.TryParse(arguments[0], out var vfxId)) { return; }
                    var tetheredPlayers = ParseContentIds(arguments[1..]);

                    CommonQueries.AllPlayersQuery.Each((Entity e, ref Player.Component player) =>
                    {
                        if (player.PlayerCharacter == null) { return; }
                        if (!e.TryGet(out Player.ContentId contentId)) { return; }
                        if (!tetheredPlayers.Contains(contentId.Value)) { return; }

                        var tether = FakeActor.CreateZeroAlphaModel(Stage)
                            .Set(new Position(position))
                            .Set(new ActorVfx(TetherOmen.TetherVfxes[TetherOmen.TetherVfx.ActivatedFar]))
                            .Set(new ActorVfxTarget(player.PlayerCharacter))
                            .Set(new VfxId(vfxId));
                        attacks.Add(tether);
                    });
                }
                break;
        }
    }

    private string NextRequestId()
    {
        superJumpCount++;
        return "SuperJumpCrystal_" + superJumpCount;
    }

    private static List<ulong> ParseContentIds(IEnumerable<string> arguments)
    {
        List<ulong> contentIds = [];
        foreach (var argument in arguments)
        {
            if (ulong.TryParse(argument, out var contentId))
            {
                contentIds.Add(contentId);
            }
        }
        return contentIds;
    }

    private void SendStartMechanic(string requestId, Vector3 position, List<ulong> hitPlayers)
    {
        NetworkClient.SendAsync(new Message
        {
            action = Message.Action.StartMechanic,
            startMechanic = new Message.StartMechanicPayload
            {
                requestId = requestId,
                mechanicId = (uint)NetworkMechanic.TeaSuperJumpCrystal,
                worldPositionX = position.X,
                worldPositionY = position.Y,
                worldPositionZ = position.Z,
                rotation = 0,
                extraData = string.Join(',', hitPlayers),
            }
        }).SafeFireAndForget();
    }
}
