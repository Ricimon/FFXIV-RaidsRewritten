using System;
using System.Numerics;
using ECommons.MathHelpers;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Systems;

public class TransformSystem : ISystem
{
    public void Register(World world)
    {
        world.System<LocalPosition>()
            .Each((Entity e, ref LocalPosition localPosition) =>
            {
                var parentPosition = Vector3.Zero;
                float? parentRotation = null;
                Vector3? parentScale = null;
                var parent = e.Parent();
                while (parent.IsValid())
                {
                    if (parent.TryGet(out Position p))
                    {
                        parentPosition += p.Value;
                    }
                    if (!parentRotation.HasValue && parent.TryGet(out Rotation r))
                    {
                        parentRotation = r.Value;
                    }
                    if (!parentScale.HasValue && parent.TryGet(out Scale s))
                    {
                        parentScale = s.Value;
                    }
                    parent = parent.Parent();
                }

                var lp = MathUtilities.Rotate(localPosition.Value.ToVector2(), parentRotation ?? 0).ToVector3(localPosition.Value.Y);
                lp = Vector3.Multiply(parentScale ?? Vector3.One, lp);
                e.Set(new Position(parentPosition + lp));
            });

        world.System<LocalRotation>()
            .Each((Entity e, ref LocalRotation localRotation) =>
            {
                float parentRotation = 0;
                var parent = e.Parent();
                while (parent.IsValid())
                {
                    if (parent.TryGet(out Rotation r))
                    {
                        parentRotation = r.Value;
                        break;
                    }
                    parent = parent.Parent();
                }

                e.Set(new Rotation(parentRotation + localRotation.Value));
            });

        world.System<LocalFullRotation>()
            .Each((Entity e, ref LocalFullRotation localRotation) =>
            {
                Quaternion parentRotation = Quaternion.Identity;
                var parent = e.Parent();
                while (parent.IsValid())
                {
                    if (parent.TryGet(out FullRotation fr))
                    {
                        parentRotation = fr.Value;
                        break;
                    }
                    else if (parent.TryGet(out Rotation r))
                    {
                        parentRotation = MathUtilities.RotationToQuaternion(r.Value);
                        break;
                    }
                    parent = parent.Parent();
                }

                e.Set(new FullRotation(parentRotation * localRotation.Value));
            });

        world.System<LocalScale>()
            .Each((Entity e, ref LocalScale localScale) =>
            {
                var parentScale = Vector3.One;
                var parent = e.Parent();
                while (parent.IsValid())
                {
                    if (parent.TryGet(out Scale s))
                    {
                        parentScale = Vector3.Multiply(parentScale, s.Value);
                    }
                    parent = parent.Parent();
                }

                e.Set(new Scale(Vector3.Multiply(parentScale, localScale.Value)));
            });

        world.System<AngularVelocity, Rotation>()
            .Each((Iter it, int i, ref AngularVelocity angularVelocity, ref Rotation rotation) =>
            {
                rotation.Value += angularVelocity.Value * it.DeltaTime();
            });

        world.System<FullAngularVelocity, FullRotation>()
            .Each((Iter it, int i, ref FullAngularVelocity angularVelocity, ref FullRotation rotation) =>
            {
                // https://math.stackexchange.com/a/39565
                // https://gamedev.stackexchange.com/a/181279
                var d = angularVelocity.Value * it.DeltaTime();
                var m = d.Length();
                if (m == 0)
                {
                    return;
                }
                var v = d / m;
                v *= MathF.Sin(m / 2.0f);

                var deltaRotation = new Quaternion(v.X, v.Y, v.Z, MathF.Cos(m / 2.0f));
                rotation.Value = deltaRotation * rotation.Value;
                rotation.Value = Quaternion.Normalize(rotation.Value);
            });

        world.System<Position, MoveTo>()
            .Each((Iter it, int i, ref Position position, ref MoveTo moveTo) =>
            {
                var distance = Vector3.Distance(moveTo.Value, position.Value);
                var maxDistance = it.DeltaTime() * moveTo.MovementSpeed;
                if (distance <= maxDistance)
                {
                    position.Value = moveTo.Value;
                    it.Entity(i).Remove<MoveTo>();
                }
                else
                {
                    var direction = Vector3.Normalize(moveTo.Value - position.Value);
                    position.Value += maxDistance * direction;
                }
            });

        world.System<FollowPosition, Position>()
            .Each((Entity e, ref FollowPosition follow, ref Position position) =>
            {
                if (follow.Target == null || !follow.Target.IsValid())
                {
                    e.Destruct();
                    return;
                }

                position.Value = follow.Target.Position;
            });

        world.System<FollowDrawObject>()
            .Each((Entity e, ref FollowDrawObject fdo) =>
            {
                unsafe
                {
                    var drawObject = (FFXIVClientStructs.FFXIV.Client.Graphics.Scene.DrawObject*)fdo.DrawObjectPointer;
                    if (drawObject == null)
                    {
                        e.Remove<FollowDrawObject>();
                        return;
                    }

                    drawObject->Rotation.ToSystemQuaternion().ToAxisAngle(out var axis, out var angle);
                    angle *= Vector3.Dot(Vector3.Normalize(axis), Vector3.UnitY);
                    e.Set(new Position(drawObject->Position + (FFXIVClientStructs.FFXIV.Common.Math.Vector3)fdo.PositionOffset));
                    e.Set(new Rotation(angle));
                }
            });
    }
}
