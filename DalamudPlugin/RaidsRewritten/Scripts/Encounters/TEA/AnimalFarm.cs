using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons;
using ECommons.Hooks;
using ECommons.Hooks.ActionEffectTypes;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Scripts.Conditions;
using RaidsRewritten.Utility;
using ZLinq;

namespace RaidsRewritten.Scripts.Encounters.TEA;

public class AnimalFarm : Mechanic
{
    public int RngSeed { get; set; }

    private const uint BjccFlarethrowerActionId = 18502;
    private const uint ApFlarethrowerActionId = 18540;
    private const float HallucinatingDuration = 10.0f;

    private enum Animal
    {
        None,
        Gorilla,
        Bird,
        Shanoa,
    }

    private readonly List<Entity> attacks = [];
    private readonly OrderedDictionary<ulong, Animal> assignedAnimals = [];

    private int ApFlarethrowersCasted = 0;

    public override void Reset()
    {
        foreach (var attack in attacks)
        {
            attack.Destruct();
        }
        attacks.Clear();
        assignedAnimals.Clear();
        ApFlarethrowersCasted = 0;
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
        }
    }

    public override void DebugSimulate()
    {
        var player = Dalamud.ObjectTable.LocalPlayer;
        if (player == null) { return; }
        AssignAnimals();
        ApplyHallucinating(++ApFlarethrowersCasted, player);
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
}