using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using AsyncAwaitBestPractices;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons;
using ECommons.Hooks;
using ECommons.Hooks.ActionEffectTypes;
using ECommons.MathHelpers;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Network;
using RaidsRewritten.Scripts.Attacks;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Scripts.Conditions;
using RaidsRewritten.Scripts.Models;
using RaidsRewritten.Spawn;
using RaidsRewritten.Utility;
using ZLinq;

namespace RaidsRewritten.Scripts.Encounters.TEA;

public class AnimalFarm : Mechanic
{
    public int RngSeed { get; set; }

    private const uint BjccFlarethrowerActionId = 18502;
    private const uint ApFlarethrowerActionId = 18540;
    private const float HallucinatingDuration = 10.0f;
    private const uint ShanoaBaseId = 0x2C51;

    private const float SludgeAttackOmenDuration = 3.0f;
    private const string AbsorbMarkerVfxPath1 = "vfx/monster/m0982/eff/m0982sp006c0c.avfx";
    private const string AbsorbMarkerVfxPath2 = "vfx/monster/m0982/eff/m0982sp006t0c.avfx";

    private enum Animal : int
    {
        None = 0,
        Gorilla = 1,
        Bird = 2,
        Shanoa = 3,
    }

    private readonly List<Entity> attacks = [];
    private readonly OrderedDictionary<ulong, Animal> assignedAnimals = [];
    private readonly Vector3 arenaMiddle = new(100, 0, 100);

    private int ApFlarethrowersCasted = 0;
    private Vector3 shanoaPosition;
    private Entity bananas;

    public override void Reset()
    {
        foreach (var attack in attacks)
        {
            attack.Destruct();
        }
        attacks.Clear();
        assignedAnimals.Clear();
        ApFlarethrowersCasted = 0;
        shanoaPosition = default;

        Stage.DeleteWith<Hallucinating.Component>();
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

    public override void OnObjectCreation(nint newObjectPointer, IGameObject? newObject)
    {
        if (newObject == null) { return; }
        if (newObject.BaseId == ShanoaBaseId)
        {
            shanoaPosition = newObject.Position;
        }
    }

    public override void OnActionEffectEvent(ActionEffectSet set)
    {
        if (set.Source == null || !set.Action.HasValue) { return; }
        var player = Dalamud.ObjectTable.LocalPlayer;
        if (player == null) { return; }

        if (set.Action.Value.RowId == BjccFlarethrowerActionId)
        {
            AssignAnimals();
            if (set.TargetEffects.Length > 0)
            {
                var targetId = set.TargetEffects[0].TargetID;
                if (targetId == player.GameObjectId)
                {
                    ApplyHallucinating(1, player);
                }
            }
        }

        else if (set.Action.Value.RowId == ApFlarethrowerActionId)
        {
            AssignAnimals();
            ApFlarethrowersCasted++;
            if (set.TargetEffects.Length > 0)
            {
                var targetId = set.TargetEffects[0].TargetID;
                if (targetId == player.GameObjectId)
                {
                    ApplyHallucinating(ApFlarethrowersCasted + 1, player);
                }
            }

            if (ApFlarethrowersCasted == 5)
            {
                var action = DelayedAction.Create(Stage, SpawnAnimalAreas, 2.0f);
                attacks.Add(action);
            }
        }
    }

    public override void OnNetworkMechanicCommand(Message.RunMechanicCommandPayload payload)
    {
        switch (payload.mechanicCommandId)
        {
            case (int)NetworkMechanicCommand.TeaUpdateBananasState:
                {
                    if (string.IsNullOrEmpty(payload.extraData)) { return; }
                    var arguments = payload.extraData.Split(',');
                    if (arguments.Length == 0) { return; }
                    if (!byte.TryParse(arguments[0], CultureInfo.InvariantCulture, out var success)) { return; }
                    if (success != 0)
                    {
                        if (arguments.Length < 2) { return; }
                        if (!ulong.TryParse(arguments[1], CultureInfo.InvariantCulture, out var targetId)) { return; }
                        if (!bananas.IsValid() || !bananas.TryGet(out Position position)) { return; }

                        var playerEntity = CommonQueries.PlayerIdQuery.Find((ref id) => id.Value == targetId);
                        if (!playerEntity.IsValid() || !playerEntity.TryGet(out Player.Component player)) { return; }

                        var vfx = FakeActor.CreateInvalidModel(Stage)
                            .Set(new Position(position.Value))
                            .Set(new ActorVfx(AbsorbMarkerVfxPath1))
                            .Set(new ActorVfxTarget(player.PlayerCharacter));
                        attacks.Add(vfx);

                        var action = DelayedAction.Create(Stage, () =>
                        {
                            if (playerEntity.IsValid())
                            {
                                Stage.Entity().Set(new ActorVfx(AbsorbMarkerVfxPath2)).ChildOf(playerEntity);
                            }
                        }, 0.4f);
                        attacks.Add(action);
                    }
                    bananas.SafeDestruct();
                }
                break;
        }
    }

    public override void DebugSimulate()
    {
        AssignAnimals();

        SpawnAnimalAreas();

        //var player = Dalamud.ObjectTable.LocalPlayer;
        //if (player == null) { return; }
        //ApplyHallucinating(++ApFlarethrowersCasted, player);
    }

    private void AssignAnimals()
    {
        if (assignedAnimals.Count > 0)
        {
            return;
        }

        var seed = RngSeed;
        unchecked
        {
            seed += 0xC47;
        }
        var random = new Random(seed);

        var playerIds = new List<ulong>();
        CommonQueries.AllPlayersQuery.Each((Entity e, ref Player.Component player) =>
        {
            if (player.PlayerCharacter == null) { return; }
            if (e.TryGet(out Player.ContentId contentId))
            {
                playerIds.Add(contentId.Value);
            }
        });

        playerIds = [.. playerIds.AsValueEnumerable().OrderBy(i => i).OrderBy(v => random.Next())];

        for (var i = 0; i < playerIds.Count; i++)
        {
            if (i == 0)
            {
                assignedAnimals[playerIds[i]] = Animal.Gorilla;
            }
            else if (i >= 1 && i <= 2)
            {
                assignedAnimals[playerIds[i]] = Animal.Bird;
            }
            else if (i >= 3 && i <= 5)
            {
                assignedAnimals[playerIds[i]] = Animal.Shanoa;
            }
            else
            {
                assignedAnimals[playerIds[i]] = Animal.None;
            }
        }
    }

    private void ApplyHallucinating(int flarethrowerNumber, IGameObject player)
    {
        var gorillas = assignedAnimals.AsValueEnumerable().Where(kv => kv.Value == Animal.Gorilla);
        var birds = assignedAnimals.AsValueEnumerable().Where(kv => kv.Value == Animal.Bird);
        var shanoas = assignedAnimals.AsValueEnumerable().Where(kv => kv.Value == Animal.Shanoa);

        ulong animalPlayer = 1;
        Animal animal = Animal.None;
        if (flarethrowerNumber == 1)
        {
            animalPlayer = gorillas.ElementAtOrDefault(0).Key;
            animal = Animal.Gorilla;
        }
        else if (flarethrowerNumber == 2)
        {
            animalPlayer = birds.ElementAtOrDefault(0).Key;
            animal = Animal.Bird;
        }
        else if (flarethrowerNumber == 3)
        {
            animalPlayer = birds.ElementAtOrDefault(1).Key;
            animal = Animal.Bird;
        }
        else if (flarethrowerNumber == 4)
        {
            animalPlayer = shanoas.ElementAtOrDefault(0).Key;
            animal = Animal.Shanoa;
        }
        else if (flarethrowerNumber == 5)
        {
            animalPlayer = shanoas.ElementAtOrDefault(1).Key;
            animal = Animal.Shanoa;
        }
        else if (flarethrowerNumber == 6)
        {
            animalPlayer = shanoas.ElementAtOrDefault(2).Key;
            animal = Animal.Shanoa;
        }

        VfxSpawn.SpawnActorVfx("vfx/monster/m0835/eff/m0835_sp14_c2v.avfx", player, player);
        var action = DelayedAction.Create(Stage, () =>
        {
            CommonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component player) =>
            {
                var animalModel = animal switch
                {
                    Animal.Gorilla => Transfiguration.Model.Gorilla,
                    Animal.Bird => Transfiguration.Model.Bird,
                    Animal.Shanoa => Transfiguration.Model.Shanoa,
                    _ => 0,
                };
                Hallucinating.ApplyToTarget(e, animalPlayer, animalModel, HallucinatingDuration);
            });
        }, 0.5f);
        attacks.Add(action);
    }

    private void SpawnAnimalAreas()
    {
        var seed = RngSeed;
        unchecked
        {
            seed += 0xB16D;
        }
        var random = new Random(seed);

        var swapBananaAndSludge = random.Next(2) == 0 ? -1 : 1;
        var shanoaSwap = shanoaPosition.Z < arenaMiddle.Z ? -1 : 1;

        var sludgePosition = arenaMiddle + 14.0f * swapBananaAndSludge * Vector3.UnitX;
        var bananaPosition = arenaMiddle - 14.0f * swapBananaAndSludge * Vector3.UnitX;
        var shanoaTowerPosition = arenaMiddle + 15.0f * shanoaSwap * Vector3.UnitZ;
        var noAnimalPosition = arenaMiddle - 15.0f * shanoaSwap * Vector3.UnitZ;

        // Sludge
        if (EntityManager.TryCreateEntity<Circle>(out var sludgeAttack))
        {
            sludgeAttack
                .Set(new Circle.Component(SludgeAttackOmenDuration, 0f, "vfx/monster/gimmick/eff/d2a6_boss_gimmick07_0t.avfx", 0.2f, (e) =>
                {
                    var player = Dalamud.ObjectTable.LocalPlayer;
                    if (player == null || player.IsDead) { return; }
                    if (player.HasTranscendance())
                    {
                        VfxSpawn.PlayInvulnerabilityEffect(player);
                    }
                    else
                    {
                        Stun.ApplyToTarget(e, 15.0f);
                        DamageDown.ApplyToTarget(e, 60.0f);
                    }
                }))
                .Set(new Position(sludgePosition))
                .Set(new Scale(4.5f * Vector3.One));
            attacks.Add(sludgeAttack);

            var action = DelayedAction.Create(Stage, () =>
            {
                // Puddle
                if (EntityManager.TryCreateEntity<Puddle>(out var puddle))
                {
                    puddle
                        .Set(new Puddle.Component(
                            "bgcommon/world/common/vfx_for_btl/b0872/eff/b0872_yuka_o.avfx", 1.0f / 4.5f,
                            0, (e) =>
                            {
                                var player = Dalamud.ObjectTable.LocalPlayer;
                                if (player == null || player.IsDead) { return; }
                                if (!assignedAnimals.TryGetValue(player.GetContentId(), out var animal) || animal != Animal.Bird)
                                {
                                    Heavy.ApplyToTarget(e, 30.0f);
                                }
                            }))
                        .Set(new Position(sludgePosition))
                        .Set(new Scale(4.5f * Vector3.One));
                    attacks.Add(puddle);
                }

                // Transfiguration Zone
                foreach (var target in assignedAnimals.AsValueEnumerable().Where(kv => kv.Value == Animal.Bird).Select(kv => kv.Key))
                {
                    if (EntityManager.TryCreateEntity<TransfigurationZone>(out var zone))
                    {
                        zone
                            .Set(new TransfigurationZone.Component(target, Transfiguration.Model.Bird))
                            .Set(new Position(sludgePosition))
                            .Set(new UniformScale(5.0f));
                        attacks.Add(zone);
                    }
                }

                // Network call
                NetworkClient.SendAsync(new Message
                {
                    action = Message.Action.StartMechanic,
                    startMechanic = new()
                    {
                        mechanicId = (uint)NetworkMechanic.TeaAnimalTower,
                        requestId = nameof(NetworkMechanic.TeaAnimalTower) + "_bird",
                        worldPositionX = sludgePosition.X,
                        worldPositionY = sludgePosition.Y,
                        worldPositionZ = sludgePosition.Z,
                        rotation = 0,
                        extraData = $"{(int)Animal.Bird}",
                    }
                }).SafeFireAndForget();
            }, SludgeAttackOmenDuration + 0.2f);
            attacks.Add(action);
        }

        // Banana
        if (EntityManager.TryCreateEntity<Circle>(out var bananaAttack))
        {
            bananaAttack
                .Set(new Circle.Component(SludgeAttackOmenDuration, 0.25f, "vfx/pop/m0318/eff/m0318_pop01h.avfx", 0.25f, (e) =>
                {
                    var player = Dalamud.ObjectTable.LocalPlayer;
                    if (player == null || player.IsDead) { return; }
                    if (player.HasTranscendance())
                    {
                        VfxSpawn.PlayInvulnerabilityEffect(player);
                    }
                    else
                    {
                        Stun.ApplyToTarget(e, 15.0f);
                        DamageDown.ApplyToTarget(e, 60.0f);
                    }
                }))
                .Set(new Position(bananaPosition))
                .Set(new Scale(2.0f * Vector3.One));
            attacks.Add(bananaAttack);

            var action = DelayedAction.Create(Stage, () =>
            {
                // Bananas
                if (EntityManager.TryCreateEntity<Bananas>(out bananas))
                {
                    bananas.Set(new Position(bananaPosition + 10.0f * Vector3.UnitY))
                        .Set(new Rotation(MathUtilities.VectorToRotation(arenaMiddle.ToVector2() - bananaPosition.ToVector2())))
                        .Set(new Scale(1.5f * Vector3.One))
                        .Set(new MoveTo(bananaPosition, 40.0f));
                    attacks.Add(bananas);

                    var vfxAction = DelayedAction.Create(Stage, () =>
                    {
                        if (bananas.IsValid())
                        {
                            var vfx = FakeActor.CreateInvalidModel(Stage)
                                .Set(new ActorVfx("vfx/lockon/eff/m0796_trg_count_0a1.avfx"))
                                .Set(new Position(bananaPosition + 1.0f * Vector3.UnitY))
                                .ChildOf(bananas);
                            attacks.Add(vfx);
                        }
                    }, 0.7f).ChildOf(bananas);
                    attacks.Add(vfxAction);
                }

                // Transfiguration Zone
                var gorillaTargets = assignedAnimals.AsValueEnumerable().Where(kv => kv.Value == Animal.Gorilla).Select(kv => kv.Key).ToList();
                foreach (var target in gorillaTargets)
                {
                    if (EntityManager.TryCreateEntity<TransfigurationZone>(out var zone))
                    {
                        zone
                            .Set(new TransfigurationZone.Component(target, Transfiguration.Model.Gorilla))
                            .Set(new Position(bananaPosition))
                            .Set(new UniformScale(5.0f));
                        attacks.Add(zone);
                    }
                }

                // Network call
                var networkAction = DelayedAction.Create(Stage, () =>
                {
                    NetworkClient.SendAsync(new Message
                    {
                        action = Message.Action.StartMechanic,
                        startMechanic = new()
                        {
                            mechanicId = (uint)NetworkMechanic.TeaAnimalTower,
                            requestId = nameof(NetworkMechanic.TeaAnimalTower) + "_gorilla",
                            worldPositionX = bananaPosition.X,
                            worldPositionY = bananaPosition.Y,
                            worldPositionZ = bananaPosition.Z,
                            rotation = 0,
                            extraData = $"{(int)Animal.Gorilla},{string.Join(',', gorillaTargets)}",
                        }
                    }).SafeFireAndForget();
                }, 1.0f);
                attacks.Add(networkAction);
            }, SludgeAttackOmenDuration);
            attacks.Add(action);
        }

        // Shanoa
        var shanoaAction = DelayedAction.Create(Stage, () =>
        {
            // Transfiguration Zone
            var shanoaTargets = assignedAnimals.AsValueEnumerable().Where(kv => kv.Value == Animal.Shanoa).Select(kv => kv.Key).ToList();
            foreach (var target in shanoaTargets)
            {
                if (EntityManager.TryCreateEntity<TransfigurationZone>(out var zone))
                {
                    zone
                        .Set(new TransfigurationZone.Component(target, Transfiguration.Model.Shanoa))
                        .Set(new Position(shanoaTowerPosition))
                        .Set(new UniformScale(5.0f));
                    attacks.Add(zone);
                }
            }

            // Network call
            NetworkClient.SendAsync(new Message
            {
                action = Message.Action.StartMechanic,
                startMechanic = new()
                {
                    mechanicId = (uint)NetworkMechanic.TeaAnimalTower,
                    requestId = nameof(NetworkMechanic.TeaAnimalTower) + "_shanoa",
                    worldPositionX = shanoaTowerPosition.X,
                    worldPositionY = shanoaTowerPosition.Y,
                    worldPositionZ = shanoaTowerPosition.Z,
                    rotation = 0,
                    extraData = $"{(int)Animal.Shanoa},{string.Join(',', shanoaTargets)}",
                }
            }).SafeFireAndForget();
        }, SludgeAttackOmenDuration + 0.2f);
        attacks.Add(shanoaAction);

        // No animal
        var noAnimalAction = DelayedAction.Create(Stage, () =>
        {
            // Network call
            NetworkClient.SendAsync(new Message
            {
                action = Message.Action.StartMechanic,
                startMechanic = new()
                {
                    mechanicId = (uint)NetworkMechanic.TeaAnimalTower,
                    requestId = nameof(NetworkMechanic.TeaAnimalTower) + "_none",
                    worldPositionX = noAnimalPosition.X,
                    worldPositionY = noAnimalPosition.Y,
                    worldPositionZ = noAnimalPosition.Z,
                    rotation = 0,
                    extraData = $"{(int)Animal.None}",
                }
            }).SafeFireAndForget();
        }, SludgeAttackOmenDuration + 0.2f);
        attacks.Add(noAnimalAction);

        // Cleanup
        var cleanupAction = DelayedAction.Create(Stage, () =>
        {
            foreach (var attack in attacks)
            {
                attack.SafeDestruct();
            }
            attacks.Clear();
        }, SludgeAttackOmenDuration + 8.0f);
        attacks.Add(cleanupAction);
    }
}