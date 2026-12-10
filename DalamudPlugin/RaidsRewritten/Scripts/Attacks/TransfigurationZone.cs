using System.Numerics;
using ECommons.MathHelpers;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Scripts.Conditions;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Attacks;

public class TransfigurationZone(CommonQueries commonQueries) : IEntity, ISystem
{
    public record struct Component(ulong TargetId, int TransfigurationModel, bool TargetWasInZone = false);

    public Entity Create(World world)
    {
        return world.Entity()
            .Set(new Component())
            .Set(new Position())
            .Set(new UniformScale());
    }

    public void Register(World world)
    {
        world.System<Component, Position, UniformScale>()
            .Each((ref Component component, ref Position position, ref UniformScale scale) =>
            {
                var targetId = component.TargetId;
                var transfigurationModel = component.TransfigurationModel;

                var playerEntity = commonQueries.AllPlayersQuery.Find((Entity e, ref Player.Component player) =>
                    e.TryGet(out Player.ContentId contentId) && contentId.Value == targetId
                );

                if (playerEntity.IsValid() && playerEntity.TryGet(out Player.Component playerComponent))
                {
                    var player = playerComponent.PlayerCharacter;
                    if (player == null) { return; }

                    if (Vector2.Distance(position.Value.ToVector2(), player.Position.ToVector2()) <= scale.Value)
                    {
                        var hasTransfiguration = false;
                        playerEntity.Children((child) =>
                        {
                            if (!hasTransfiguration &&
                                child.TryGet(out Condition.Id conditionId) && conditionId.Value == ConditionTable.Id.Transfiguration &&
                                child.TryGet(out ModelOverride mo) && mo.Id == transfigurationModel)
                            {
                                hasTransfiguration = true;
                            }
                        });

                        if (!hasTransfiguration)
                        {
                            Transfiguration.ApplyToTarget(playerEntity, transfigurationModel, float.PositiveInfinity);
                        }

                        component.TargetWasInZone = true;
                    }
                    else if (component.TargetWasInZone)
                    {
                        RemoveTransfiguration(playerEntity, transfigurationModel);
                        component.TargetWasInZone = false;
                    }
                }
            });

        world.Observer<Component>()
            .Event(Ecs.OnRemove)
            .Each((Entity e, ref Component _) =>
            {
                var component = e.Get<Component>();

                if (component.TargetWasInZone)
                {
                    var targetId = component.TargetId;
                    var playerEntity = commonQueries.AllPlayersQuery.Find((Entity e, ref Player.Component player) =>
                        e.TryGet(out Player.ContentId contentId) && contentId.Value == targetId
                    );

                    if (playerEntity.IsValid())
                    {
                        RemoveTransfiguration(playerEntity, component.TransfigurationModel);
                    }
                }
            });
    }

    private void RemoveTransfiguration(Entity target, int transfigurationModel)
    {
        target.Children((child) =>
        {
            if (child.TryGet(out Condition.Id conditionId) && conditionId.Value == ConditionTable.Id.Transfiguration &&
                child.TryGet(out ModelOverride mo) && mo.Id == transfigurationModel)
            {
                child.Stage().Destruct();
            }
        });
    }
}
