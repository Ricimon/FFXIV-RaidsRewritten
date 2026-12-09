using System;
using System.Collections.Generic;
using ECommons.Hooks;
using ECommons.Hooks.ActionEffectTypes;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Utility;
using ZLinq;

namespace RaidsRewritten.Scripts.Encounters.TEA;

public class AnimalFarm : Mechanic
{
    public int RngSeed { get; set; }

    private const uint BjccFlarethrowerActionId = 18502;
    private const uint ApFlarethrowerActionId = 18540;

    private enum Animal
    {
        None,
        Gorilla,
        Bird,
        Shanoa,
    }

    private readonly List<Entity> attacks = [];
    private readonly Dictionary<ulong, Animal> assignedAnimals = [];

    public override void Reset()
    {
        foreach (var attack in attacks)
        {
            attack.Destruct();
        }
        attacks.Clear();
        assignedAnimals.Clear();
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
        if (set.Action.Value.RowId == BjccFlarethrowerActionId || set.Action.Value.RowId == ApFlarethrowerActionId)
        {

        }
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
}