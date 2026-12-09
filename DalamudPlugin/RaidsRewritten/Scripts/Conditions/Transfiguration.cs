using System.Collections.Generic;
using System.Numerics;
using Flecs.NET.Core;
using RaidsRewritten.Scripts.Components;

namespace RaidsRewritten.Scripts.Conditions;

public class Transfiguration
{
    public static class Model
    {
        public const int Gorilla = 735;
        public const int Bird = 39;
        public const int Shanoa = 438;
    }

    public struct Component;

    private static readonly Dictionary<int, (float YOffset, float Scale)> ModelOverrideConfig = new()
    {
        { 39,  (1.0f, 1.0f) }, // Bird
        { 438, (0.0f, 1.5f) }, // Shanoa
    };

    public static void ApplyToTarget(
        Entity target,
        int modelOverrideId,
        float duration,
        bool extendDuration = false,
        bool overrideExistingDuration = false)
    {
        ApplyToTarget(target, modelOverrideId, duration, ConditionTable.Id.Transfiguration, extendDuration, overrideExistingDuration);
    }

    public static void ApplyToTarget(
        Entity target,
        int modelOverrideId,
        float duration,
        BigInteger id,
        bool extendDuration = false,
        bool overrideExistingDuration = false,
        bool isClientControlled = true)
    {
        DelayedAction.Create(target.Stage().CsWorld(), (ref Iter it) =>
        {
            var world = it.Stage();

            var condition = Condition.ApplyToTarget(target, "Transfigured", duration, id, extendDuration, overrideExistingDuration, isClientControlled);

            float yOffset = 0;
            float scale = 1;
            if (ModelOverrideConfig.TryGetValue(modelOverrideId, out var config))
            {
                yOffset = config.YOffset;
                scale = config.Scale;
            }

            condition
                .Set(new ModelOverride(modelOverrideId, yOffset, scale))
                .Add<Component>()
                .Add<Condition.IgnoreOnDeath>()
                .Add<Condition.StatusEnfeeblement>();
        }, 0, true).ChildOf(target);
    }
}
