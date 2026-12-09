using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Flecs.NET.Bindings;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Interop;
using RaidsRewritten.Log;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Scripts.Conditions;
using RaidsRewritten.Spawn;
using RaidsRewritten.Utility;
using SocketIOClient;
using ZLinq;

namespace RaidsRewritten.Network;

public sealed class NetworkClientMessageHandler(
    DalamudServices dalamud,
    ResourceLoader resourceLoader,
    VfxSpawn vfxSpawn,
    EcsContainer ecsContainer,
    CommonQueries commonQueries,
    Lazy<EncounterManager> encounterManager,
    Configuration configuration,
    ILogger logger)
{
    public NetworkClient? Client { get; set; }

    private World World => ecsContainer.World;
    private World Stage => ecsContainer.Stage;

    public void OnConnect()
    {
        if (!encounterManager.Value.InCombat || dalamud.Condition[ConditionFlag.DutyRecorderPlayback])
        {
            encounterManager.Value.ActiveEncounter?.RefreshMechanics();
        }
    }

    public void OnDisconnect()
    {
        if (!encounterManager.Value.InCombat || dalamud.Condition[ConditionFlag.DutyRecorderPlayback])
        {
            encounterManager.Value.ActiveEncounter?.RefreshMechanics();
        }
    }

    public Task OnMessage(IEventContext ctx)
    {
        if (configuration.EverythingDisabled)
        {
            return Task.CompletedTask;
        }

        Message message;
        try
        {
            message = ctx.GetValue<Message>(0);
        }
        catch (JsonException jsonEx)
        {
            logger.Error("Failed to read server JSON data. You may need to update the plugin. Error:\n{0}", jsonEx.ToString());
            return Task.CompletedTask;
        }
        catch (Exception e)
        {
            logger.Error(e.ToString());
            return Task.CompletedTask;
        }

        switch (message.action)
        {
            case Message.Action.ApplyCondition:
                if (message.applyCondition != null) { ApplyCondition(message.applyCondition.Value); }
                break;
            case Message.Action.UpdatePartyStatus:
                if (message.updatePartyStatus != null) { UpdatePartyStatus(message.updatePartyStatus.Value); }
                break;
            case Message.Action.PlayStaticVfx:
                if (message.playStaticVfx != null) { PlayStaticVfx(message.playStaticVfx.Value); }
                break;
            case Message.Action.PlayActorVfxOnTarget:
                if (message.playActorVfxOnTarget != null) { PlayActorVfxOnTarget(message.playActorVfxOnTarget.Value); }
                break;
            case Message.Action.PlayActorVfxOnPosition:
                if (message.playActorVfxOnPosition != null) { PlayActorVfxOnPosition(message.playActorVfxOnPosition.Value); }
                break;
            case Message.Action.StopVfx:
                if (message.stopVfx != null) { StopVfx(message.stopVfx.Value); }
                break;
            case Message.Action.UpdateConditions:
                if (message.updateConditions != null) { UpdateConditions(message.updateConditions.Value); }
                break;
            case Message.Action.RunMechanicCommand:
                if (message.runMechanicCommand != null) { RunMechanicCommand(message.runMechanicCommand.Value); }
                break;
            case Message.Action.PlaySfx:
                if (message.playSfx != null) { PlaySfx(message.playSfx.Value); }
                break;
        }
        return Task.CompletedTask;
    }

    private void ApplyCondition(Message.ApplyConditionPayload payload)
    {
        // Despite these operations not destructing any entities, any kind of operations on the EcsWorld have to be forwarded
        // to the main thread here or else Flecs could cause the game to crash.
        dalamud.Framework.Run(() =>
        {
            switch (payload.condition)
            {
                case Message.Condition.Stun:
                    commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                    {
                        Stun.ApplyToTarget(e, payload.duration);
                    });
                    break;
            }
        });
    }

    private void UpdatePartyStatus(Message.UpdatePartyStatusPayload payload)
    {
        Client?.ConnectedPlayersInParty = payload.connectedPlayersInParty;
    }

    private void PlayStaticVfx(Message.PlayStaticVfxPayload payload)
    {
        if (!GameUtilities.IsValidVfxPath(payload.vfxPath)) { return; }

        dalamud.Framework.Run(() =>
        {
            var e = Stage.Entity()
                .Set(new StaticVfx(payload.vfxPath))
                .Set(new VfxId(payload.id))
                .Set(new Position(new(payload.worldPositionX, payload.worldPositionY, payload.worldPositionZ)))
                .Set(new Rotation(payload.rotation))
                .Set(new Scale(new(payload.scaleX ?? 0, payload.scaleY ?? 0, payload.scaleZ ?? 0)))
                .Add<Attack>();

            if (payload.isOmen)
            {
                e.Add<Omen>();
            }
        });
    }

    private void PlayActorVfxOnTarget(Message.PlayActorVfxOnTargetPayload payload)
    {
        if (!GameUtilities.IsValidVfxPath(payload.vfxPath)) { return; }

        if (payload.contentIdTargets.Length == 0) { return; }

        dalamud.Framework.Run(() =>
        {
            var targetCharas = new List<(IBattleChara, int)>();
            foreach (var po in dalamud.ObjectTable.PlayerObjects)
            {
                if (po == null) { continue; }
                BattleChara bc;
                unsafe
                {
                    var bcA = (BattleChara*)po.Address;
                    if (bcA == null) { continue; }
                    bc = *bcA;
                }

                var count = payload.contentIdTargets.Count(bc.ContentId);
                if (count > 0)
                {
                    targetCharas.Add((po, count));
                }
            }

            foreach (var (target, count) in targetCharas)
            {
                for (var i = 0; i < count; i++)
                {
                    vfxSpawn.SpawnActorVfx(payload.vfxPath, target, target);
                }
            }

            // TODO: Use customIdTargets
        });
    }

    private void PlayActorVfxOnPosition(Message.PlayActorVfxOnPositionPayload payload)
    {
        if (!GameUtilities.IsValidVfxPath(payload.vfxPath)) { return; }

        dalamud.Framework.Run(() =>
        {
            FakeActor.CreateInvalidModel(Stage)
                .Set(new ActorVfx(payload.vfxPath))
                .Set(new Position(new(payload.worldPositionX, payload.worldPositionY, payload.worldPositionZ)))
                .Set(new Rotation(payload.rotation));
        });
    }

    private void StopVfx(Message.StopVfxPayload payload)
    {
        dalamud.Framework.Run(() =>
        {
            using var q = World.Query<VfxId>();
            q.Each((Iter it, int i, ref VfxId vfxId) =>
            {
                if (vfxId.Value == payload.id)
                {
                    it.Entity(i).Stage().Destruct();
                }
            });
        });
    }

    private void UpdateConditions(Message.UpdateConditionsPayload payload)
    {
        dalamud.Framework.Run(() =>
        {
            foreach (var p in payload.players)
            {
                using var pq = World.Query<Player.ContentId>();
                var playerEntity = pq.Find((ref id) => id.Value == p.contentId);
                if (playerEntity.IsValid())
                {
                    var isLocalPlayer = playerEntity.Has<Player.LocalPlayer>();

                    var conditionIds = p.conditions.AsValueEnumerable().Select(c => c.id).ToList();

                    // Cleanup conditions that no longer exist
                    using var q = World
                        .QueryBuilder<Condition.Component, Condition.Id>()
                        .With<Condition.ServerCondition>()
                        .With(flecs.EcsChildOf, playerEntity)
                        .Build();

                    q.Each((Entity e, ref Condition.Component _, ref Condition.Id id) =>
                    {
                        if (!conditionIds.Contains(id.Value))
                        {
                            e.Stage().Destruct();
                        }
                    });

                    foreach (var c in p.conditions)
                    {
                        if (c.isClientControlled && isLocalPlayer)
                        {
                            // Ignore client controlled statuses that the local player created
                            continue;
                        }

                        bool foundExistingCondition = false;

                        if (!c.newlyApplied)
                        {
                            // Update existing condition
                            q.Each((Entity e, ref Condition.Component condition, ref Condition.Id id) =>
                            {
                                if (id.Value == c.id)
                                {
                                    // Note: This will NOT update the condition type if it changed for some reason
                                    // TODO: Latency-adjust this value
                                    condition.TimeRemaining = c.timeRemaining;
                                    foundExistingCondition = true;
                                }
                            });
                        }

                        // Create new condition
                        if (!foundExistingCondition)
                        {
                            switch (c.condition)
                            {
                                case Message.Condition.Stun:
                                    Stun.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.Paralysis:
                                    Paralysis.ApplyToTarget(playerEntity, c.timeRemaining, c.paralysisStunInterval, c.paralysisStunDuration, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.Bind:
                                    Bind.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.Heavy:
                                    Heavy.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.Hysteria:
                                    Hysteria.ApplyToTarget(playerEntity, c.timeRemaining, c.hysteriaRedirectionInterval, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.Pacify:
                                    Pacify.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.Sleep:
                                    Sleep.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.Knockback:
                                    Knockback.ApplyToTarget(playerEntity, new(c.knockbackDirectionX, 0, c.knockbackDirectionZ), c.timeRemaining, false, isClientControlled: false);
                                    break;
                                case Message.Condition.FireResistanceDown:
                                    FireResistanceDown.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.Flattened:
                                    Flattened.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.MagicVulnerabilityUp:
                                    MagicVulnerabilityUp.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.DamageDown:
                                    DamageDown.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.AstralTilt:
                                    AstralTilt.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.UmbralTilt:
                                    UmbralTilt.ApplyToTarget(playerEntity, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                                case Message.Condition.Hallucinating:
                                    // Another player's hallucinating doesn't need target and model info
                                    Hallucinating.ApplyToTarget(playerEntity, 1, 0, c.timeRemaining, c.id, overrideExistingDuration: true, isClientControlled: false);
                                    break;
                            }
                        }
                    }
                }
            }
        });
    }

    private void RunMechanicCommand(Message.RunMechanicCommandPayload payload)
    {
        // This makes it easier to enable the use of many main-thread only operations on Dalamud
        dalamud.Framework.Run(() =>
        {
            if (encounterManager.Value.ActiveEncounter != null)
            {
                foreach (var mechanic in encounterManager.Value.ActiveEncounter.GetMechanics())
                {
                    mechanic.OnNetworkMechanicCommand(payload);
                }
            }
        });
    }

    private void PlaySfx(Message.PlaySfxPayload payload)
    {
        if (!GameUtilities.IsValidSfxPath(payload.sfxPath)) { return; }

        dalamud.Framework.Run(() =>
        {
            resourceLoader.PlaySound(payload.sfxPath, payload.sfxIndex);
        });
    }
}
