using System;
using System.Numerics;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Interop;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Attacks;

public class SirenDynamo(ResourceLoader resourceLoader, Lazy<EntityManager> entityManager) : IEntity, ISystem
{
    public record struct Component(Action<Entity> OnHit, bool DonutCreated = false);

    public Entity Create(World world)
    {
        return world.Entity()
            .Set(new Component())
            .Set(new Position())
            .Set(new Rotation());
    }

    public void Register(World world)
    {
        world.System<Component, Position, Rotation>()
            .Each((Iter it, int i, ref Component component, ref Position position, ref Rotation rotation) =>
            {
                var entity = it.Entity(i);

                if (!component.DonutCreated)
                {
                    component.DonutCreated = true;

                    if (entityManager.Value.TryCreateEntity<Donut>(out var donut1) &&
                        entityManager.Value.TryCreateEntity<Donut>(out var donut2))
                    {
                        donut1
                            .Set(new Donut.Component(
                                InnerRadius: 3.0f / 43.0f,
                                OmenVfxPath: "vfx/omen/eff/gl_sircle_5003bf.avfx",
                                OmenDuration: 0.75f,
                                AttackVfxDelay: 0f,
                                AttackVfxPath: "vfx/monster/m0069/eff/m0069sp_14c1y2.avfx",
                                OnHitDelay: 0.15f,
                                OnHit: component.OnHit))
                            .Set(new Position(position.Value + 2.25f * Vector3.UnitY))
                            .Set(new Rotation(rotation.Value))
                            .Set(new Scale(43.0f * Vector3.One))
                            .ChildOf(entity);

                        donut2
                            .Set(new Donut.Component(
                                InnerRadius: default,
                                OmenVfxPath: null,
                                OmenDuration: 0.75f,
                                AttackVfxDelay: default,
                                AttackVfxPath: "vfx/monster/m0069/eff/m0069sp_14c0y2.avfx",
                                OnHitDelay: default,
                                OnHit: (_) => { }
                                ))
                            .Set(new Position(position.Value + 6.0f * Vector3.UnitY))
                            .Set(new Rotation(rotation.Value))
                            .ChildOf(entity);

                        DelayedAction.Create(it.Stage(), () =>
                        {
                            resourceLoader.PlaySound("sound/vfx/monster10/SE_Vfx_Monster_m0069_sp14.scd", 0);
                        }, 0.75f)
                        .ChildOf(entity);
                    }
                }
                else
                {
                    if (!entity.HasChildren())
                    {
                        entity.Destruct();
                    }
                }
            });
    }
}
