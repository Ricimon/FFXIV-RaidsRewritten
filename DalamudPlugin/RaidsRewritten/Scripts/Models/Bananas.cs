using System;
using System.Numerics;
using Flecs.NET.Core;
using RaidsRewritten.Scripts.Components;

namespace RaidsRewritten.Scripts.Models;

public class Bananas : IEntity
{
    public Entity Create(World world)
    {
        var container = world.Entity()
            .Set(new Position())
            .Set(new Rotation())
            .Set(new Scale(Vector3.One));

        world.Entity()
            .Set(new Prop(new()
            {
                WeaponModelId =
                {
                    Id = 9001,
                    Type = 97,
                    Variant = 1,
                },
            }))
            .Set(new LocalPosition(new(0, 0.68f, -0.3f)))
            .Set(new LocalFullRotation(Quaternion.CreateFromYawPitchRoll(0, 0.45f * MathF.PI, 0)))
            .Set(new LocalScale(Vector3.One))
            .ChildOf(container);

        return container;
    }
}
