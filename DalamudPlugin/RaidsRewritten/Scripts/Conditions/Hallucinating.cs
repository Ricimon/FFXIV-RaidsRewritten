using System.Collections.Generic;
using System.Numerics;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Conditions;

public class Hallucinating : ISystem
{
    private const string IconId = "hallucinating";

    public record struct Component(ulong TransfiguredPlayer, int TransfigurationModel);

    public static void ApplyToTarget(
        Entity target,
        ulong transfiguredPlayer,
        int transfigurationModel,
        float duration,
        bool extendDuration = false,
        bool overrideExistingDuration = false)
    {
        ApplyToTarget(target, transfiguredPlayer, transfigurationModel, duration, ConditionTable.Id.Hallucinating, extendDuration, overrideExistingDuration);
    }

    public static void ApplyToTarget(
        Entity target,
        ulong transfiguredPlayer,
        int transfigurationModel,
        float duration,
        BigInteger id,
        bool extendDuration = false,
        bool overrideExistingDuration = false,
        bool isClientControlled = true)
    {
        DelayedAction.Create(target.Stage().CsWorld(), (ref Iter it) =>
        {
            var world = it.Stage();

            // Remove previous instance as its Transfiguration component must also be removed with it.
            var toDestruct = new List<Entity>();
            target.Children(child =>
            {
                if (child.Has<Component>())
                {
                    // Avoid the falloff flytext on a replacement operation like this
                    var toRemoveFrom = new List<Entity>();
                    child.Children(Ecs.DependsOn, child2 => { toRemoveFrom.Add(child2); });
                    foreach(var trf in toRemoveFrom) { trf.Remove<FlyText>(); }
                    toDestruct.Add(child);
                }
            });
            foreach (var td in toDestruct) { td.Destruct(); }

            var condition = Condition.ApplyToTarget(target, "Hallucinating", duration, id, extendDuration, overrideExistingDuration, isClientControlled);

            condition
                .Set(new Component(transfiguredPlayer, transfigurationModel))
                .Set(new Condition.NetworkMessage(Network.Message.Condition.Hallucinating))
                .Set(new Condition.StatusIconReplacement(IconId, ConditionTable.IconToReplace.Hallucinating))
                .Set(new Condition.Status(ConditionTable.IconToReplace.Hallucinating, "Hallucinating", "Extreme heat is causing hallucinatory visions."))
                .Set(new Condition.StatusTooltip("Hallucinating (RaidsRewritten)"))
                .Add<Condition.IgnoreOnDeath>()
                .Add<Condition.StatusEnfeeblement>();

            // Application VFX
            // This VFX is too delayed, so instead play it manually from Flarethrower snapshot
            //if (target.Has<Player.LocalPlayer>())
            //{
            //    world.Entity()
            //        .Set(new ActorVfx("vfx/monster/m0835/eff/m0835_sp14_c2v.avfx"))
            //        .ChildOf(condition);
            //}
        }, 0, true).ChildOf(target);
    }

    public void Register(World world)
    {
        world.System<Component>()
            .With<Player.LocalPlayer>().Up()
            .Each((Iter it, int i, ref Component component) =>
            {
                var targetPlayerId = component.TransfiguredPlayer;
                var targetPlayer = it.Stage().Query<Player.ContentId>().Find((ref c) => c.Value == targetPlayerId);

                if (targetPlayer.IsValid() && !targetPlayer.HasChild<Transfiguration.Component>())
                {
                    Transfiguration.ApplyToTarget(targetPlayer, component.TransfigurationModel, float.PositiveInfinity, ConditionTable.Id.HallucinatingTransfiguration);
                }
            });

        world.Observer<Component>()
            .With<Player.LocalPlayer>().Up().Filter()
            .Event(Ecs.OnRemove)
            .Each((Iter it, int i, ref Component _) =>
            {
                var component = it.Entity(i).Get<Component>();

                var targetPlayerId = component.TransfiguredPlayer;
                var targetPlayer = it.World().Query<Player.ContentId>().Find((ref c) => c.Value == targetPlayerId);

                if (targetPlayer.IsValid())
                {
                    targetPlayer.Children(child =>
                    {
                        if (child.Has<Transfiguration.Component>() &&
                            child.TryGet(out Condition.Id id) &&
                            id.Value == ConditionTable.Id.HallucinatingTransfiguration)
                        {
                            child.Stage().Destruct();
                        }
                    });
                }
            });
    }
}
