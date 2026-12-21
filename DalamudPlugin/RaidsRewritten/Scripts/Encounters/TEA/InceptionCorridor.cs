using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.Hooks;
using ECommons.Hooks.ActionEffectTypes;
using ECommons.MathHelpers;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Scripts.Attacks.Omens;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Scripts.Conditions;
using RaidsRewritten.Spawn;
using RaidsRewritten.Utility;
using ZLinq;

namespace RaidsRewritten.Scripts.Encounters.TEA;

public class InceptionCorridor : Mechanic
{
    private const uint AlexanderPrimeBaseId = 0x2C53;
    private const uint PlasmasphereBaseId = 0x2C50;
    private const uint InceptionFormationActionId = 18543;
    private const uint JudgmentCrystalActionId = 18523;
    private const string AttackVfx = "vfx/monster/m0755/eff/m0755sp_04c0x.avfx";
    private const string AttackSfx = "sound/vfx/monster4/SE_Vfx_Monster_Nidhogg_FireWing_c.scd";

    private const float OmenDuration = 6.0f;

    private readonly List<Entity> attacks = [];
    private readonly Vector3 arenaCenter = new(100, 0, 100);

    private bool mechanicExecuted = false;

    public override void Reset()
    {
        foreach (var attack in attacks)
        {
            attack.Destruct();
        }
        attacks.Clear();
        mechanicExecuted = false;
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
        if (mechanicExecuted) { return; }
        if (!set.Action.HasValue) { return; }
        if (set.Action.Value.RowId == JudgmentCrystalActionId)
        {
            Execute();
            mechanicExecuted = true;
        }
    }

    public override void OnActorControl(IGameObject source, uint command, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8, ulong targetId, byte replaying)
    {
        if (mechanicExecuted) { return; }
        if (source.BaseId == AlexanderPrimeBaseId && command == 407 && p1 == 7747) // Alex appearance
        {
            //Logger.Info("alex pos {0}", source.Position);
        }
    }

    public override void DebugSimulate()
    {
        Execute();
    }

    private IGameObject? FindAlexanderPrime()
    {
        foreach (var obj in Dalamud.ObjectTable)
        {
            if (obj.BaseId == AlexanderPrimeBaseId) { return obj; }
        }
        return null;
    }

    private void Execute()
    {
        var alex = FindAlexanderPrime();
        var alexPosition = alex?.Position ?? new(100, 0, 121.5f);

        var direction = Vector3.Normalize(arenaCenter - alexPosition).ToVector2();
        // This makes it look like the hot wing is coming from Alex's wings
        alexPosition -= 3.0f * direction.ToVector3(arenaCenter.Y);
        var rotation = MathUtilities.VectorToRotation(direction);
        var corridorWidth = 8.0f;
        var omenWidth = 8.0f;
        var omenLength = 60.0f;

        var localXDir = MathUtilities.Rotate(direction, 0.5f * MathF.PI);

        var rects = new List<Entity>();
        var v = new[] { -1, 1 };
        foreach (var i in v)
        {
            if (EntityManager.TryCreateEntity<RectangleOmen>(out var rect))
            {
                var position = alexPosition + i * (0.5f * corridorWidth + omenWidth) * localXDir.ToVector3(arenaCenter.Y);
                rect.Set(new Position(position));
                rect.Set(new Scale(new Vector3(omenWidth, 1, omenLength)));
                rect.Set(new Rotation(rotation));
                rect.Set(new OmenDuration(OmenDuration, false));
                rects.Add(rect);
                attacks.Add(rect);
            }
        }

        var action1 = DelayedAction.Create(Stage, () =>
        {
            var v = FakeActor.CreateInvalidModel(Stage)
                .Set(new ActorVfx(AttackVfx))
                .Set(new Position(alexPosition))
                .Set(new Rotation(rotation));
            attacks.Add(v);

            ResourceLoader.PlaySound(AttackSfx, 0);
        }, OmenDuration - 0.3f);
        attacks.Add(action1);

        var action2 = DelayedAction.Create(Stage, () =>
        {
            var player = Dalamud.ObjectTable.LocalPlayer;
            if (player == null || player.IsDead) { return; }
            if (rects.AsValueEnumerable().Any(r => RectangleOmen.IsInOmen(r, player.Position)))
            {
                var effect = DelayedAction.Create(Stage, () =>
                {
                    if (player.HasTranscendance())
                    {
                        VfxSpawn.PlayInvulnerabilityEffect(player);
                    }
                    else
                    {
                        CommonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component _) =>
                        {
                            Hysteria.ApplyToTarget(e, 15.0f, 5.0f);
                            DamageDown.ApplyToTarget(e, 60.0f);
                        });
                    }
                }, 0.25f);
                attacks.Add(effect);
            }

            foreach (var r in rects)
            {
                r.SafeDestruct();
            }
        }, OmenDuration);
        attacks.Add(action2);
    }
}
