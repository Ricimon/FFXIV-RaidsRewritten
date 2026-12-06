using System.Collections.Generic;
using System.Numerics;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Scripts.Conditions;

namespace RaidsRewritten.Scripts.Attacks;

public class TrineSurround : IEntity, ISystem
{
    public record struct Component(int Rows, int Columns, (int x, int y) SurroundedPosition);

    private const string TrineVfxPath = "vfx/monster/gimmick3/eff/d2az_b0_g01t0c.avfx";

    public Entity Create(World world)
    {
        return world.Entity()
            .Set(new Component())
            .Set(new Position())
            .Add<Attack>();
    }

    public void Register(World world)
    {
        world.System<Component, Position>()
            .Each((Iter it, int i, ref Component component, ref Position position) =>
            {
                var entity = it.Entity(i);

                entity.Add<DestructIfNoChildren>();

                var gridDistance = 11.0f;
                for (var j = 0; j < component.Rows; j++)
                {
                    for (var k = 0; k < component.Columns; k++)
                    {
                        var x = (j - component.SurroundedPosition.x) * gridDistance;
                        var y = (k - component.SurroundedPosition.y) * gridDistance;

                        List<(float x, float y)> offsets = [
                            // Draw +x -y
                            (1, -1),
                            // Draw -x +y
                            (-1, 1)
                            ];

                        if (j == k)
                        {
                            // Draw +x +y
                            offsets.Add((1, 1));
                        }

                        if (j == 0 && k == 0)
                        {
                            // Draw -x -y
                            offsets.Add((-1, -1));
                        }

                        if (x != 0 || y != 0)
                        {
                            // Draw on grid position
                            offsets.Add((0, 0));
                        }

                        //if (component.Rows == 1 && component.Columns == 1)
                        //{
                        //    offsets.Add((2.5f, 0));
                        //    offsets.Add((-2.5f, 0));
                        //    offsets.Add((0, 2.5f));
                        //    offsets.Add((0, -2.5f));
                        //}

                        foreach (var offset in offsets)
                        {
                            var sx = x + offset.x * 0.5f * gridDistance;
                            var sy = y + offset.y * 0.5f * gridDistance;
                            var p = position.Value;
                            p.X += sx;
                            p.Z += sy;
                            Circle.CreateEntity(it.Stage())
                                .Set(new Position(p))
                                .Set(new Scale(6.0f * Vector3.One))
                                .Set(new Circle.Component(0, 0, TrineVfxPath, 0.5f, (e) =>
                                {
                                    Stun.ApplyToTarget(e, 10.0f);
                                }))
                                .ChildOf(entity);
                        }
                    }
                }

                entity.Remove<Component>();
            });
    }
}
