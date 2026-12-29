using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using AsyncAwaitBestPractices;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using ECommons.Hooks;
using ECommons.MathHelpers;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Network;
using RaidsRewritten.Scripts.Attacks;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Scripts.Conditions;
using RaidsRewritten.Spawn;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Encounters.TEA;

public class WormholeSuperJump : Mechanic
{
    // Keep in sync with the server
    public enum Phase
    {
        Spawn = 0,
        SuperJump = 1,
        Turn = 2,
        Snapshot = 3,
        ApocalypticRay = 4,
        Leave = 5,
        Teleport = 6,
        Land = 7,
    }

    private const uint AlexanderPrimeBaseId = 0x2C53;
    // Alex becomes targetable when he first shows up, after Inception and after Wormhole
    private const int TargetableAfterWormhole = 3;
    private const float SpawnDelay = 2.0f;

    private const int BruteJusticeModelId = 1357;
    private const ushort IdleTimeline = 34;
    // Same warp out and in as the end of P2 and timestop
    private const ushort WarpOutTimeline = 7737;
    private const ushort WarpInTimeline = 7747;
    // Super Jump's cast, mon_sp_c
    private const ushort CastingStartTimeline = 134;
    private const ushort CastingTimeline = 135;
    private const ushort SuperJumpTimeline = 3204;
    private const ushort ApocalypticRayTimeline = 3205;

    // Both come from the Wormhole Formation wormholes
    private const string WormholeVfx = "bg/ex1/02_dra_d2/common/vfx/eff/b0982zige1_o.avfx";
    private const string TeleportVfx = "bg/ex1/02_dra_d2/common/vfx/eff/b0982zige2_o.avfx";
    // Alexander's own warp out and in
    private const string WarpOutVfx = "vfx/monster/m0354/eff/m0354warp1_0c.avfx";
    private const string WarpInVfx = "vfx/monster/m0354/eff/m0354warp3_0c.avfx";
    // The real fail state explosion from Wormhole Formation
    private const string WormholeExplosionVfx = "vfx/monster/gimmick2/eff/d2ac2_b4_g10c0c.avfx";

    private const string CastingVfx = "vfx/common/eff/mon_eisyo03t.avfx";
    // Both from BJ's Super Jump timeline (mon_sp004), which doesn't play them on our model
    private const string TakeOffVfx = "vfx/common/eff/cmma_shoot1c.avfx";
    private const string LandingVfx = "vfx/monster/m0300/eff/m0300sp04c0t.avfx";
    // From BJ's Apocalyptic Ray timeline (mon_sp005)
    private const string ApocalypticRayVfx = "vfx/monster/m0300/eff/m0300sp05c0t.avfx";

    // Same as the real one in the fight
    private const float BruteJusticeScale = 0.45f;
    // Second stage size, after one soak. Keep in sync with wormhole_radius on the server
    private const float WormholeScale = 0.75f;
    // Small enough to sit fully outside the wall
    private const float ExitWormholeScale = 0.5f;
    // Warp in, idle and the 3.9s cast add up to the server's cast_time
    private const float WarpInDuration = 2.0f;
    private const float IdleBeforeCast = 1.6f;
    // He crouches before leaving the ground
    private const float JumpWindup = 0.4f;
    // Windup plus this has to match the server's landing_time
    private const float JumpDuration = 0.6f;
    private const float JumpHeight = 5.0f;
    // Keep under the server's turn_time so he's done turning before the ray
    private const float TurnDuration = 0.75f;
    // Keep under the server's teleport_time so he's moved before the ray
    private const float TeleportDelay = 1.5f;
    // Hides him being moved, has to fit in TeleportDelay
    private const float WarpFadeDuration = 1.0f;
    private const float FadeOutDuration = 1.5f;

    private const float ApocalypticRayLength = 40.0f;
    private const int ApocalypticRayDegrees = 90;
    private const float ApocalypticRayTickInterval = 1.0f;
    // Uses the gl_sircle_3004 texture, so the hole is 4/30 of its scale
    private const string DynamoVfx = "vfx/omen/eff/n5r7_b3_g05o0w.avfx";
    private const float DynamoVfxScale = 30.0f / 4.0f;
    private const string DynamoAttackVfx = "vfx/monster/m0354/eff/m0354sp04c0c.avfx";
    private const string DynamoAttackSfx = "sound/vfx/monster4/SE_Vfx_Monster_AlxPrime_DonutLaser_c.scd";
    // Half of Sacrament's 16y width
    private const float DynamoSafeRadius = 8.0f;
    // The server snapshots it, this just fills the omen
    private const float DynamoDuration = 3.0f;
    private const float DamageDownDuration = 60.0f;

    private readonly List<Entity> attacks = [];

    private Entity bruteJustice;
    private Entity castingVfx;
    private Entity wormhole;
    private Entity exitWormhole;
    private Entity dynamo;
    private float bruteJusticeAlpha = 1.0f;
    private float bruteJusticeTargetAlpha = 1.0f;
    private bool jumping = false;
    private Vector3 jumpStart;
    private Vector3 jumpEnd;
    private float jumpElapsed;
    private bool turning = false;
    private float turnStart;
    private float turnAngle;
    private float turnElapsed;
    private int timesTargetable = 0;
    private int timesExecuted = 0;

    public override void Reset()
    {
        foreach (var attack in attacks)
        {
            attack.SafeDestruct();
        }
        attacks.Clear();
        bruteJustice = default;
        castingVfx = default;
        wormhole = default;
        exitWormhole = default;
        dynamo = default;
        bruteJusticeAlpha = 1.0f;
        bruteJusticeTargetAlpha = 1.0f;
        jumping = false;
        turning = false;
        timesTargetable = 0;
        timesExecuted = 0;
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

    public override void OnFrameworkUpdate(IFramework framework)
    {
        if (!bruteJustice.IsValid()) { return; }

        var delta = (float)framework.UpdateDelta.TotalSeconds;
        UpdateJump(delta);
        UpdateTurn(delta);
        UpdateFade(delta);
    }

    private void UpdateJump(float delta)
    {
        if (!jumping) { return; }

        jumpElapsed += delta;
        var t = MathF.Min(jumpElapsed / JumpDuration, 1.0f);
        var position = new Vector3(
            MathUtilities.Tween(jumpStart.X, jumpEnd.X, t, MathUtilities.Ease.EaseInOutSine),
            MathUtilities.Lerp(jumpStart.Y, jumpEnd.Y, t) + 4.0f * JumpHeight * t * (1.0f - t),
            MathUtilities.Tween(jumpStart.Z, jumpEnd.Z, t, MathUtilities.Ease.EaseInOutSine));
        bruteJustice.Set(new Position(position));

        if (t < 1.0f) { return; }

        jumping = false;
        Stage.Entity()
            .Set(new ActorVfx(LandingVfx))
            .ChildOf(bruteJustice);
        CreateDynamo();
    }

    private IGameObject? FindAlexanderPrime()
    {
        foreach (var obj in Dalamud.ObjectTable)
        {
            if (obj.BaseId == AlexanderPrimeBaseId) { return obj; }
        }
        return null;
    }

    private void CreateDynamo()
    {
        var center = FindAlexanderPrime()?.Position ?? new Vector3(100.0f, 0.0f, 100.0f);

        dynamo.SafeDestruct();
        dynamo = Stage.Entity()
            .Set(new StaticVfx(DynamoVfx))
            .Set(new Position(center))
            .Set(new Rotation(0.0f))
            .Set(new Scale(DynamoSafeRadius * DynamoVfxScale * Vector3.One))
            .Set(new OmenDuration(DynamoDuration, false))
            .Add<Attack>()
            .Add<Omen>();
        attacks.Add(dynamo);
    }

    // Goes off at the same time as the wormhole
    private void SnapshotDynamo()
    {
        if (!dynamo.IsValid() || !dynamo.TryGet(out Position center)) { return; }

        attacks.Add(FakeActor.CreateInvalidModel(Stage)
            .Set(new Position(center.Value))
            .Set(new ActorVfx(DynamoAttackVfx)));
        ResourceLoader.PlaySound(DynamoAttackSfx, 0);

        var player = Dalamud.ObjectTable.LocalPlayer;
        if (player != null && !player.IsDead &&
            Vector2.Distance(player.Position.ToVector2(), center.Value.ToVector2()) >= DynamoSafeRadius)
        {
            if (player.HasTranscendance())
            {
                VfxSpawn.PlayInvulnerabilityEffect(player);
            }
            else
            {
                CommonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component _) =>
                {
                    DamageDown.ApplyToTarget(e, DamageDownDuration);
                });
            }
        }
        dynamo.SafeDestruct();
    }

    private void TurnTo(float rotation)
    {
        if (!bruteJustice.TryGet(out Rotation current)) { return; }

        turnStart = current.Value;
        // Shortest way round
        turnAngle = MathF.IEEERemainder(rotation - current.Value, 2.0f * MathF.PI);
        turnElapsed = 0.0f;
        turning = true;
    }

    private void UpdateTurn(float delta)
    {
        if (!turning) { return; }

        turnElapsed += delta;
        var t = MathF.Min(turnElapsed / TurnDuration, 1.0f);
        bruteJustice.Set(new Rotation(turnStart + turnAngle * t));
        turning = t < 1.0f;
    }

    private void UpdateFade(float delta)
    {
        if (bruteJusticeAlpha == bruteJusticeTargetAlpha) { return; }

        var step = delta / WarpFadeDuration;
        bruteJusticeAlpha = bruteJusticeAlpha < bruteJusticeTargetAlpha
            ? MathF.Min(bruteJusticeAlpha + step, bruteJusticeTargetAlpha)
            : MathF.Max(bruteJusticeAlpha - step, bruteJusticeTargetAlpha);
        bruteJustice.Set(new Alpha(bruteJusticeAlpha));
    }

    public override void OnActorControl(IGameObject source, uint command, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8, ulong targetId, byte replaying)
    {
        // Command 54, p1 1 is become targetable
        if (source.BaseId == AlexanderPrimeBaseId && command == 54 && p1 == 1)
        {
            timesTargetable++;
            if (timesTargetable == TargetableAfterWormhole)
            {
                attacks.Add(DelayedAction.Create(Stage, StartMechanic, SpawnDelay));
            }
        }
    }

    public override void DebugSimulate()
    {
        StartMechanic();
    }

    private void StartMechanic()
    {
        timesExecuted++;
        NetworkClient.SendAsync(new Message
        {
            action = Message.Action.StartMechanic,
            startMechanic = new Message.StartMechanicPayload
            {
                requestId = "WormholeSuperJump_" + timesExecuted,
                mechanicId = (uint)NetworkMechanic.TeaWormholeSuperJump,
            }
        }).SafeFireAndForget();
    }

    public override void OnNetworkMechanicCommand(Message.RunMechanicCommandPayload payload)
    {
        if (payload.mechanicCommandId != (int)NetworkMechanicCommand.TeaUpdateWormholeSuperJump) { return; }
        if (string.IsNullOrEmpty(payload.extraData)) { return; }
        var arguments = payload.extraData.Split(',');
        if (arguments.Length < 7) { return; }
        if (!int.TryParse(arguments[0], CultureInfo.InvariantCulture, out var phase)) { return; }
        if (!float.TryParse(arguments[1], CultureInfo.InvariantCulture, out var wormholeX)) { return; }
        if (!float.TryParse(arguments[2], CultureInfo.InvariantCulture, out var wormholeZ)) { return; }
        if (!float.TryParse(arguments[3], CultureInfo.InvariantCulture, out var exitWormholeX)) { return; }
        if (!float.TryParse(arguments[4], CultureInfo.InvariantCulture, out var exitWormholeZ)) { return; }
        if (!int.TryParse(arguments[5], CultureInfo.InvariantCulture, out var usedWormhole)) { return; }
        if (!float.TryParse(arguments[6], CultureInfo.InvariantCulture, out var apocalypticRayDuration)) { return; }

        var position = new Vector3(
            payload.worldPositionX ?? default,
            payload.worldPositionY ?? default,
            payload.worldPositionZ ?? default);
        var rotation = payload.rotation ?? default;

        switch ((Phase)phase)
        {
            case Phase.Spawn:
                Spawn(position, rotation,
                    new Vector3(wormholeX, position.Y, wormholeZ),
                    new Vector3(exitWormholeX, position.Y, exitWormholeZ));
                break;
            case Phase.SuperJump:
                SuperJump(position, rotation);
                break;
            case Phase.Turn:
                TurnTo(rotation);
                StartCastingVfx();
                break;
            case Phase.Snapshot:
                SnapshotDynamo();
                if (usedWormhole == 0)
                {
                    ExplodeWormhole();
                }
                break;
            case Phase.Teleport:
                Teleport(position, rotation);
                break;
            case Phase.ApocalypticRay:
                ApocalypticRay(position, rotation, apocalypticRayDuration);
                break;
            case Phase.Leave:
                Leave();
                break;
        }
    }

    private void Spawn(Vector3 position, float rotation, Vector3 wormholePosition, Vector3 exitWormholePosition)
    {
        bruteJustice.SafeDestruct();
        bruteJustice = Stage.Entity()
            .Set(new Model(BruteJusticeModelId))
            .Set(new Position(position))
            .Set(new Rotation(rotation))
            .Set(new UniformScale(BruteJusticeScale))
            .Set(new TimelineBase(IdleTimeline))
            .Set(new OneTimeModelTimeline(WarpInTimeline))
            .Add<Attack>();
        attacks.Add(bruteJustice);

        var cast = DelayedAction.Create(Stage, () =>
        {
            if (!bruteJustice.IsValid()) { return; }
            bruteJustice
                .Set(new TimelineBase(CastingTimeline))
                .Set(new OneTimeModelTimeline(CastingStartTimeline));
            StartCastingVfx();
        }, WarpInDuration + IdleBeforeCast);
        attacks.Add(cast);

        wormhole.SafeDestruct();
        wormhole = CreateWormhole(wormholePosition, WormholeScale);
        attacks.Add(wormhole);

        // Can't be reached, just shows where BJ comes out if he takes the other one
        exitWormhole.SafeDestruct();
        exitWormhole = CreateWormhole(exitWormholePosition, ExitWormholeScale);
        attacks.Add(exitWormhole);
    }

    // Arena vfx, only shows up as a static vfx, not on an actor
    private Entity CreateWormhole(Vector3 position, float scale)
    {
        return Stage.Entity()
            .Set(new StaticVfx(WormholeVfx))
            .Set(new Position(position))
            .Set(new Rotation(0.0f))
            .Set(new Scale(scale * Vector3.One))
            .Add<Attack>();
    }

    private void StartCastingVfx()
    {
        castingVfx.SafeDestruct();
        castingVfx = Stage.Entity()
            .Set(new ActorVfx(CastingVfx))
            .ChildOf(bruteJustice);
    }

    private void SuperJump(Vector3 landingPosition, float rotation)
    {
        if (!bruteJustice.IsValid() || !bruteJustice.TryGet(out Position start)) { return; }

        castingVfx.SafeDestruct();
        Stage.Entity()
            .Set(new ActorVfx(TakeOffVfx))
            .ChildOf(bruteJustice);
        bruteJustice
            .Set(new Rotation(rotation))
            .Set(new TimelineBase(IdleTimeline))
            .Set(new OneTimeModelTimeline(SuperJumpTimeline));

        // Flown in OnFrameworkUpdate once he's off the ground
        jumpStart = start.Value;
        jumpEnd = landingPosition;
        jumpElapsed = 0.0f;
        var takeOff = DelayedAction.Create(Stage, () => jumping = true, JumpWindup);
        attacks.Add(takeOff);
    }

    private void Teleport(Vector3 position, float rotation)
    {
        if (!bruteJustice.IsValid() || !bruteJustice.TryGet(out Position entry)) { return; }

        // Light up both ends first so it's clear where he's going
        attacks.Add(CreateTeleportVfx(entry.Value));
        attacks.Add(CreateTeleportVfx(position));
        attacks.Add(CreateWarpVfx(WarpOutVfx, entry.Value));
        bruteJusticeTargetAlpha = 0.0f;

        var move = DelayedAction.Create(Stage, () =>
        {
            if (!bruteJustice.IsValid()) { return; }
            bruteJustice
                .Set(new Position(position))
                .Set(new Rotation(rotation));
            attacks.Add(CreateWarpVfx(WarpInVfx, position));
            bruteJusticeTargetAlpha = 1.0f;
            StartCastingVfx();

            // Both ends are used up
            wormhole.SafeDestruct();
            exitWormhole.SafeDestruct();
        }, TeleportDelay);
        attacks.Add(move);
    }

    // Left behind where he warps instead of following him around
    private Entity CreateWarpVfx(string path, Vector3 position)
    {
        return FakeActor.CreateInvalidModel(Stage)
            .Set(new Position(position))
            .Set(new ActorVfx(path));
    }

    private Entity CreateTeleportVfx(Vector3 position)
    {
        return FakeActor.CreateInvalidModel(Stage)
            .Set(new Position(position))
            .Set(new ActorVfx(TeleportVfx));
    }

    private void ApocalypticRay(Vector3 position, float rotation, float duration)
    {
        if (!bruteJustice.IsValid()) { return; }

        castingVfx.SafeDestruct();
        bruteJustice
            .Set(new Position(position))
            .Set(new Rotation(rotation))
            // Otherwise he goes back to the last timeline when the ray's done
            .Set(new TimelineBase(IdleTimeline))
            .Set(new OneTimeModelTimeline(ApocalypticRayTimeline));
        // The timeline doesn't play its own vfx on our model
        Stage.Entity()
            .Set(new ActorVfx(ApocalypticRayVfx))
            .ChildOf(bruteJustice);

        // No omen for the ray, same as the real one in P2
        // Lingers, so tick it like the real thing
        for (var t = 0.0f; t < duration; t += ApocalypticRayTickInterval)
        {
            var tick = DelayedAction.Create(Stage, () =>
            {
                if (EntityManager.TryCreateEntity<Fan>(out var fan))
                {
                    fan
                        .Set(new Position(position))
                        .Set(new Rotation(rotation))
                        .Set(new Scale(ApocalypticRayLength * Vector3.One))
                        .Set(new Fan.Component(OnApocalypticRayHit, ApocalypticRayDegrees));
                }
            }, t);
            attacks.Add(tick);
        }
    }

    private void OnApocalypticRayHit(Entity e)
    {
        var player = Dalamud.ObjectTable.LocalPlayer;
        if (player == null || player.IsDead) { return; }
        if (player.HasTranscendance())
        {
            VfxSpawn.PlayInvulnerabilityEffect(player);
        }
        else
        {
            DamageDown.ApplyToTarget(e, DamageDownDuration);
        }
    }

    // Hysteria comes from the server
    private void ExplodeWormhole()
    {
        if (!wormhole.IsValid()) { return; }
        if (!wormhole.TryGet(out Position wormholePosition)) { return; }

        var explosion = FakeActor.CreateInvalidModel(Stage)
            .Set(new Position(wormholePosition.Value))
            .Set(new ActorVfx(WormholeExplosionVfx));
        attacks.Add(explosion);
        wormhole.SafeDestruct();
    }

    private void Leave()
    {
        if (bruteJustice.IsValid() && bruteJustice.TryGet(out Model model))
        {
            bruteJustice
                .Set(new OneTimeModelTimeline(WarpOutTimeline))
                .Set(new ModelFadeOut(model.ObjectIndex, FadeOutDuration, FadeOutDuration));
        }

        var cleanup = DelayedAction.Create(Stage, () =>
        {
            wormhole.SafeDestruct();
            exitWormhole.SafeDestruct();
        }, FadeOutDuration);
        attacks.Add(cleanup);
    }
}
