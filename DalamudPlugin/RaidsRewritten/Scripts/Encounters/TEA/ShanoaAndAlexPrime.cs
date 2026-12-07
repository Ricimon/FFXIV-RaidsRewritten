using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using AsyncAwaitBestPractices;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.Hooks;
using ECommons.Hooks.ActionEffectTypes;
using ECommons.MathHelpers;
using Flecs.NET.Core;
using RaidsRewritten.Network;
using RaidsRewritten.Scripts.Attacks;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Scripts.Conditions;
using RaidsRewritten.Scripts.Models;
using RaidsRewritten.Spawn;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Encounters.TEA;

public class ShanoaAndAlexPrime : Mechanic
{
    public int RngSeed { get; set; }
    public IShanoaPark? ShanoaPark { get; set; }

    private const uint SummonAlexanderActionId = 19029;
    private const uint JStormActionId = 18550;
    private const uint CruiseChaserBaseId = 0x2C4E;
    private const uint BruteJusticeBaseId = 0x2C4C;
    private const uint AlexanderPrimeBaseId = 0x2C53;

    private readonly List<Entity> attacks = [];
    private readonly Vector3 arenaMiddle = new(100, 0, 100);

    private bool summonAlexanderCasted = false;

    public override void Reset()
    {
        foreach (var attack in attacks)
        {
            attack.SafeDestruct();
        }
        attacks.Clear();
        summonAlexanderCasted = false;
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

    public override void OnStartingCast(Lumina.Excel.Sheets.Action action, IBattleChara source)
    {
        if (action.RowId == SummonAlexanderActionId)
        {
            summonAlexanderCasted = true;

            var position = arenaMiddle;
            position.Z = 121.4f;
            var rotation = MathUtilities.VectorToRotation(new(0, -1));
            NetworkClient.SendAsync(new Message
            {
                action = Message.Action.StartMechanic,
                startMechanic = new Message.StartMechanicPayload
                {
                    requestId = NetworkMechanic.TeaShowShanoa + "_SummonAlexander",
                    mechanicId = (uint)NetworkMechanic.TeaShowShanoa,
                    worldPositionX = position.X,
                    worldPositionY = position.Y,
                    worldPositionZ = position.Z,
                    rotation = rotation,
                }
            }).SafeFireAndForget();
        }
    }

    public override void OnActionEffectEvent(ActionEffectSet set)
    {
        if (set.Action == null || set.Source == null) { return; }

        if (set.Action.Value.RowId == JStormActionId)
        {
            var action = DelayedAction.Create(Stage, () =>
            {
                ShanoaPark?.AttackMarkers("jstorm");
            }, 1.0f);
            attacks.Add(action);
        }
    }

    public override void OnActorControl(IGameObject source, uint command, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8, ulong targetId, byte replaying)
    {
        if (!summonAlexanderCasted) { return; }

        if (source.BaseId == CruiseChaserBaseId &&
            command == 537) // command 537 seems to be 0.1% "death"
        {
            ShanoaPark?.AttackMarkers("cruisechaserdefeat");
        }

        else if (source.BaseId == BruteJusticeBaseId &&
            command == 537)
        {
            if (ShanoaPark != null)
            {
                ShanoaPark.AttackMarkers("brutejusticedefeat");
                if (ShanoaPark.EasyMode)
                {
                    ShanoaPark.OverrideAllMarkersAbsorbed = true;
                }
            }
        }

        else if (source.BaseId == AlexanderPrimeBaseId &&
            command == 15) // command 15 seems to be canceled Divine Judgment
        {
            var action = DelayedAction.Create(Stage, DynamoAttack, 4.0f);
            attacks.Add(action);
        }
    }

    public override void OnNetworkMechanicCommand(Message.RunMechanicCommandPayload payload)
    {
        switch (payload.mechanicCommandId)
        {
            case (int)NetworkMechanicCommand.TeaShanoaAbsorbsMarker:
                {
                    if (ShanoaPark == null) { return; }
                    if (string.IsNullOrEmpty(payload.extraData)) { return; }
                    var arguments = payload.extraData.Split(',');
                    if (arguments.Length < 2) { return; }
                    if (!byte.TryParse(arguments[1], CultureInfo.InvariantCulture, out var totalMarkersAbsorbed)) { return; }
                    if (totalMarkersAbsorbed >= 8 || ShanoaPark.OverrideAllMarkersAbsorbed)
                    {
                        // At this point, Shanoa can be purely controlled by the client
                        var action1 = DelayedAction.Create(Stage, () =>
                        {
                            var shanoa = ShanoaPark.Shanoa;
                            if (!shanoa.IsValid()) { return; }
                            if (shanoa.TryGet(out Position position))
                            {
                                var targetPosition = arenaMiddle + 2.0f * Vector3.UnitZ;
                                var rotation = MathUtilities.VectorToRotation((targetPosition - position.Value).ToVector2());
                                shanoa
                                    .Set(new Shanoa.TargetPosition(targetPosition))
                                    .Set(new Shanoa.TargetRotation(rotation));

                                PollForShanoaIdle(shanoa, () =>
                                {
                                    shanoa.Set(new Shanoa.TargetRotation(MathF.PI));

                                    var action2 = DelayedAction.Create(Stage, () =>
                                    {
                                        shanoa.Set(new OneTimeModelTimeline(Shanoa.AttackAnimationId));
                                    }, 1.0f);
                                    attacks.Add(action2);

                                    var action3 = DelayedAction.Create(Stage, () =>
                                    {
                                        var waymark = Stage.Entity()
                                            .Set(new StaticVfx("vfx/common/eff/fld_mark_a0f.avfx"))
                                            .Set(new Position(GetDynamoPosition()))
                                            .Set(new Rotation(0))
                                            .Set(new Scale(Vector3.One));
                                        attacks.Add(waymark);
                                    }, 1.25f);
                                    attacks.Add(action3);
                                });
                            }
                        }, 3.5f);
                        attacks.Add(action1);
                    }
                }
                break;
        }
    }

    public override void DebugSimulate()
    {
        ShanoaPark?.OverrideAllMarkersAbsorbed = true;
        ShanoaPark?.DebugUseSomeGuidanceMarker();
        //DynamoAttack();
    }

    private void PollForShanoaIdle(Entity shanoa, Action onIdleFound)
    {
        var pollInterval = 0.2f;
        var action = DelayedAction.Create(Stage, () =>
        {
            if (!shanoa.IsValid()) { return; }
            if (shanoa.Has<Shanoa.TargetPosition>() || shanoa.Has<Shanoa.TargetRotation>())
            {
                PollForShanoaIdle(shanoa, onIdleFound);
                return;
            }

            onIdleFound();
        }, pollInterval);
        attacks.Add(action);
    }

    private Vector3 GetDynamoPosition()
    {
        var seed = RngSeed;
        unchecked
        {
            seed += 0xA138;
        }
        var random = new Random(seed);

        var maxRadius = 8.0f;
        var angle = random.NextSingle() * 2f * MathF.PI;
        var radius = MathF.Sqrt(random.NextSingle()) * maxRadius;
        return arenaMiddle + radius * MathUtilities.RotationToUnitVector(angle).ToVector3(arenaMiddle.Y);
    }

    private void DynamoAttack()
    {
        if (EntityManager.TryCreateEntity<SirenDynamo>(out var sirenDynamo))
        {
            sirenDynamo
                .Set(new SirenDynamo.Component((e) =>
                    {
                        var player = Dalamud.ObjectTable.LocalPlayer;
                        if (player != null && !player.IsDead)
                        {
                            if (player.HasTranscendance())
                            {
                                VfxSpawn.PlayInvulnerabilityEffect(player);
                            }
                            else
                            {
                                Hysteria.ApplyToTarget(e, 15.0f, 5.0f);
                                DamageDown.ApplyToTarget(e, 60.0f);
                            }
                        }
                    }))
                .Set(new Position(GetDynamoPosition()))
                .Set(new Rotation(0));
        }
    }
}
