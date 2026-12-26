using System;
using System.Collections.Generic;
using System.Numerics;
using ECommons.MathHelpers;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Interop;
using RaidsRewritten.Log;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Scripts.Models;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Encounters.TEA;

public sealed unsafe class IntroCutscene(
    EcsContainer ecsContainer,
    EntityManager entityManager,
    CutsceneCameraOverride cameraOverride,
    ILogger logger) : ISystem
{
    private record struct CameraComponent(Vector3 TargetLookVector, Vector3 TargetVector_1);

    private Flecs.NET.Core.World Stage => ecsContainer.Stage;

    private readonly List<Entity> entities = [];
    private readonly Vector3 arenaCenter = new(100, 0, 100);

    private Entity camera;
    private Entity shanoa;

    public void Register(Flecs.NET.Core.World world)
    {
        world.System<CameraComponent, Position>()
            .DetectChanges()
            .Each((Iter it, int i, ref CameraComponent cameraComponent, ref Position position) =>
            {
                //if (!it.Changed()) { return; }
                var camera = GetCamera();
                camera->Position = position.Value;
                //camera->LookAtVector = cameraComponent.TargetLookVector;
                //camera->Vector_1 = cameraComponent.TargetVector_1;
                //camera->RenderCamera->FoV = 10;
            });
    }

    public void Play()
    {
        PlayCamera();
        PlayScene();
    }

    public void Reset()
    {
        foreach (var entity in entities)
        {
            entity.SafeDestruct();
        }
        entities.Clear();
        cameraOverride.Enabled = false;
    }

    private void CreateDelayedAction(Action action, float delay)
    {
        entities.Add(DelayedAction.Create(ecsContainer.Stage, action, delay));
    }

    private Camera* GetCamera()
    {
        return CameraManager.Instance()->CurrentCamera;
    }

    private void PlayCamera()
    {
        var delay = 0f;

        //delay += 2.0f;
        //CreateDelayedAction(() =>
        //{
        //    cameraOverride.Enabled = true;

        //    var camera = GetCamera();
        //    var cameraPosition = (Vector3)camera->Position;
        //    var cameraRotation = (Quaternion)camera->Rotation;
        //    var movementDirection = Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, cameraRotation) + Vector3.UnitY);
        //    movementDirection = Vector3.UnitY;
        //    var targetPosition = cameraPosition + movementDirection * 90.0f;
        //    var movementDistance = Vector3.Distance(cameraPosition, targetPosition);
        //    var movementDuration = 1.0f;

        //    var cameraEntity = Stage.Entity()
        //        .Set(new Position(cameraPosition))
        //        .Set(new MoveTo(targetPosition, movementDistance / movementDuration))
        //        .Add<Camera>();
        //    entities.Add(cameraEntity);
        //}, delay);
        //return;

        delay += 6.5f;
        CreateDelayedAction(() =>
        {
            cameraOverride.Enabled = true;

            var camera = GetCamera();
            var cameraPosition = camera->Position;
            var cameraRotation = camera->Rotation;
            var movementDirection = cameraRotation * Vector3.UnitZ;
            var targetPosition = cameraPosition + movementDirection * 3.0f;
            var movementDistance = Vector3.Distance(cameraPosition, targetPosition);
            var movementDuration = 6.0f;

            var cameraEntity = Stage.Entity()
                .Set(new CameraComponent(camera->LookAtVector, camera->Vector_1))
                .Set(new Position(cameraPosition))
                .Set(new MoveTo(targetPosition, movementDistance / movementDuration));
            entities.Add(cameraEntity);
            this.camera = cameraEntity;
        }, delay);

        delay += 4.2f;

        CreateDelayedAction(() =>
        {
            cameraOverride.Enabled = true;

            var camera = GetCamera();
            var targetPosition = arenaCenter + new Vector3(-0.2f, 3.5f, 7.0f);
            var startPosition = this.camera.Get<Position>().Value;
            var movementDistance = Vector3.Distance(startPosition, targetPosition);
            var movementDuration = 0.5f;

            this.camera
                //.Set(new CameraComponent(camera->LookAtVector))
                .Set(new MoveTo(targetPosition, movementDistance / movementDuration));
        }, delay);
    }

    private void PlayScene()
    {
        var delay = 0f;
        var shanoaMovespeed = 6.0f;

        var position1 = arenaCenter + new Vector3(0, 0, -25.0f);
        CreateDelayedAction(() =>
        {
            if (entityManager.TryCreateEntity<Shanoa>(out var shanoa))
            {
                shanoa
                    .Set(new Position(position1))
                    .Set(new Rotation(0))
                    .Add<Attack>();
                entities.Add(shanoa);
                this.shanoa = shanoa;
            }
        }, delay);

        delay += 5.0f;

        var position2 = arenaCenter + new Vector3(9.5f, 0, -10.0f);
        CreateDelayedAction(() =>
        {
            if (shanoa.IsValid())
            {
                var nextRotation = MathUtilities.VectorToRotation((position2 - shanoa.Get<Position>().Value).ToVector2());
                shanoa
                    .Set(new Shanoa.TargetPosition(position2))
                    .Set(new Shanoa.TargetRotation(nextRotation));
            }
        }, delay);

        delay += Vector3.Distance(position2, position1) / shanoaMovespeed;

        var position3 = arenaCenter + new Vector3(8.75f, 0, -8.0f);
        CreateDelayedAction(() =>
        {
            if (shanoa.IsValid())
            {
                var nextRotation = MathUtilities.VectorToRotation((position3 - shanoa.Get<Position>().Value).ToVector2());
                shanoa
                    .Set(new Shanoa.TargetPosition(position3))
                    .Set(new Shanoa.TargetRotation(nextRotation));
            }
        }, delay);

        delay += Vector3.Distance(position3, position2) / shanoaMovespeed;

        var position4 = arenaCenter + new Vector3(6.0f, 0, -6.0f);
        CreateDelayedAction(() =>
        {
            if (shanoa.IsValid())
            {
                var nextRotation = MathUtilities.VectorToRotation((position4 - shanoa.Get<Position>().Value).ToVector2());
                shanoa
                    .Set(new Shanoa.TargetPosition(position4))
                    .Set(new Shanoa.TargetRotation(nextRotation));
            }
        }, delay);

        delay += Vector3.Distance(position4, position3) / shanoaMovespeed;

        var position5 = arenaCenter + new Vector3(0, 0, -2.0f);
        CreateDelayedAction(() =>
        {
            if (shanoa.IsValid())
            {
                var nextRotation = MathUtilities.VectorToRotation((position5 - shanoa.Get<Position>().Value).ToVector2());
                shanoa
                    .Set(new Shanoa.TargetPosition(position5))
                    .Set(new Shanoa.TargetRotation(nextRotation));
            }
        }, delay);

        delay += Vector3.Distance(position5, position4) / shanoaMovespeed;

        CreateDelayedAction(() =>
        {
            if (shanoa.IsValid())
            {
                shanoa.Set(new Shanoa.TargetRotation(0));
            }
        }, delay);

        delay += 1.0f;

        CreateDelayedAction(() =>
        {
            if (shanoa.IsValid())
            {
                shanoa.Set(new OneTimeModelTimeline(Shanoa.StretchAnimationId));
            }
        }, delay);

        delay += 3.5f;

        float movementTime = 0;
        var circlePoints = 8;
        var radius = 1.0f;
        var arcDistance = 2 * MathF.PI * radius / circlePoints;
        var circleIndex = 5;
        while(movementTime < 2.5f)
        {
            var r = 2 * MathF.PI * -circleIndex / circlePoints;
            var targetPosition = position5 + 1.0f * MathUtilities.RotationToUnitVector(r).ToVector3(arenaCenter.Y);
            circleIndex = (circleIndex + 1) % circlePoints;
            CreateDelayedAction(() =>
            {
                if (shanoa.IsValid())
                {
                    var targetRotation = MathUtilities.VectorToRotation((targetPosition - shanoa.Get<Position>().Value).ToVector2());
                    shanoa
                        .Set(new Shanoa.TargetPosition(targetPosition))
                        .Set(new Shanoa.TargetRotation(targetRotation));
                }
            }, delay + movementTime);
            movementTime += arcDistance / shanoaMovespeed;
        }

        delay += 2.5f;

        var position6 = arenaCenter + new Vector3(-20.0f, 0, 0);
        position6.Z = position5.Z;
        CreateDelayedAction(() =>
        {
            if (shanoa.IsValid())
            {
                var nextRotation = MathUtilities.VectorToRotation((position6 - shanoa.Get<Position>().Value).ToVector2());
                shanoa
                    .Set(new Shanoa.TargetPosition(position6))
                    .Set(new Shanoa.TargetRotation(nextRotation));
            }
        }, delay);
    }
}
