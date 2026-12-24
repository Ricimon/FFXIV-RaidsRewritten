using System;
using System.Collections.Generic;
using System.Text;
using AsyncAwaitBestPractices;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.GameFunctions;
using ECommons.GameHelpers.LegacyPlayer;
using ECommons.Hooks;
using ECommons.Hooks.ActionEffectTypes;
using ECommons.ObjectLifeTracker;
using RaidsRewritten.IPC;
using RaidsRewritten.Log;
using RaidsRewritten.Memory;
using RaidsRewritten.Network;
using RaidsRewritten.Scripts.Encounters;
using RaidsRewritten.Utility;
using ZLinq;

namespace RaidsRewritten;

public sealed class EncounterManager(
    DalamudServices dalamud,
    MapEffectProcessor mapEffectProcessor,
    ObjectEffectProcessor objectEffectProcessor,
    ActorControlProcessor actorControlProcessor,
    TetherProcessor tetherProcessor,
    StatusPartyListProcessor statusPartyListProcessor,
    MoodlesIPC moodlesIPC,
    Configuration configuration,
    NetworkClient networkClient,
    IEncounter[] encounters,
    ILogger logger) : IDalamudHook
{
    public IEncounter[] Encounters => encounters;
    public IEncounter? ActiveEncounter { get; private set; }
    public IEncounter? ForcedEncounter { get; private set; }
    public bool IsEncounterOverridden => this.ForcedEncounter != null;
    public bool InCombat => inCombat ?? false;

    public event Action? EncounterLoaded;

    private readonly List<string> BlacklistedPcVfx = [
        "vfx/common/eff/dk02ht_zan0m.avfx",
        "vfx/common/eff/dk03ht_bct0m.avfx",
        "vfx/common/eff/dk03ht_mct0s.avfx",
        "vfx/common/eff/dk04ht_cur0h.avfx",
        "vfx/common/eff/dk04ht_ear0h.avfx",
        "vfx/common/eff/dk04ht_ele0h.avfx",
        "vfx/common/eff/dk04ht_hpt0h.avfx",
        "vfx/common/eff/dk04ht_win0h.avfx",
        "vfx/common/eff/cmat_aoz0f.avfx",
    ];
    private readonly Dictionary<uint, IEncounter> encounterMap = encounters.AsValueEnumerable().ToDictionary(e => e.TerritoryId, e => e);

    private bool? inCombat = null;
    private byte weather = 0;

    public void HookToDalamud()
    {
        mapEffectProcessor.Init(OnMapEffect);
        objectEffectProcessor.Init(OnObjectEffect);
        actorControlProcessor.Init(OnActorControl);
        tetherProcessor.Init(OnTetherCreate, OnTetherRemoval);
        AttachedInfo.Init(logger, OnStartingCast, OnVFXSpawn);
        DirectorUpdate.Init(OnDirectorUpdate);
        ObjectLife.Init();
        ObjectLife.OnObjectCreation += OnObjectCreation;
        ActionEffect.ActionEffectEntryEvent += OnActionEffect;
        ActionEffect.ActionEffectEvent += OnActionEffectEvent;

        dalamud.ClientState.TerritoryChanged += this.OnTerritoryChanged;
        OnTerritoryChanged(dalamud.ClientState.TerritoryType);
        dalamud.Framework.Update += OnFrameworkUpdate;
    }

    public void ForceActivateEncounter(IEncounter? encounter)
    {
        this.ForcedEncounter = encounter;
        if (encounter == null)
        {
            OnTerritoryChanged(dalamud.ClientState.TerritoryType);
            return;
        }

        this.SetActiveEncounter(encounter, "Force-activated encounter: {0}");
    }

    private void SetActiveEncounter(IEncounter encounter, string logMessage)
    {
        this.ActiveEncounter?.Unload();
        statusPartyListProcessor.Reset();

        this.ActiveEncounter = encounter;
        encounter.RefreshMechanics();
        logger.Info(logMessage, encounter.Name);
        if (!configuration.EverythingDisabled)
        {
            moodlesIPC.CheckMoodles();
            EncounterLoaded?.Invoke();
        }
    }

    public void Dispose()
    {
        AttachedInfo.Dispose();
        DirectorUpdate.Dispose();
        ObjectLife.Dispose();
        ActionEffect.Dispose();
        dalamud.ClientState.TerritoryChanged -= this.OnTerritoryChanged;
        dalamud.Framework.Update -= OnFrameworkUpdate;
    }

    private void OnTerritoryChanged(uint obj)
    {
        if (this.ForcedEncounter != null)
        {
            this.SetActiveEncounter(this.ForcedEncounter, "Active encounter overridden to {0}");
            return;
        }

        if (this.encounterMap.TryGetValue(obj, out var encounter))
        {
            this.SetActiveEncounter(encounter, "Active encounter set to {0}");
        }
        else
        {
            ActiveEncounter?.Unload();
            ActiveEncounter = null;
            statusPartyListProcessor.Reset();
            networkClient.DisconnectAsync().SafeFireAndForget();
        }
    }

    private void OnMapEffect(uint Position, ushort Param1, ushort Param2)
    {
        var text = $"MAP_EFFECT: {Position}, {Param1}, {Param2}";
        logger.Trace(text);

        if (configuration.EverythingDisabled) { return; }

        if (ActiveEncounter != null)
        {
            foreach(var mechanic in ActiveEncounter.GetMechanics())
            {
                mechanic.OnMapEffect(Position, Param1, Param2);
            }
        }
    }

    private void OnObjectEffect(uint Target, uint Param1, uint Param2)
    {
        var gameObject = dalamud.ObjectTable.SearchByEntityId(Target);
        if (gameObject == null) { return; }

        var text = $"OBJECT_EFFECT: on {gameObject.Name} 0x{Target:X}/0x{gameObject.GameObjectId:X} data {Param1}, {Param2}";
        logger.Trace(text);

        if (configuration.EverythingDisabled) { return; }
    }

    private void OnStartingCast(uint source, uint castId)
    {
        var sourceObject = dalamud.ObjectTable.SearchByEntityId(source);
        if (sourceObject == null) { return; }
        if (sourceObject is not IBattleChara battleChara) { return; }

        if (sourceObject is IPlayerCharacter)
        {
            return;
        }

        var actionName = "<Unknown>";
        var actionSheet = dalamud.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>(dalamud.ClientState.ClientLanguage);
        if (actionSheet.TryGetRow(battleChara.CastActionId, out var action))
        {
            actionName = action.Name.ExtractText();
        }
        var text = $"CAST: {battleChara.Name} (0x{battleChara.EntityId:X}|{battleChara.NameId}|{battleChara.Position}) starts casting {actionName} ({battleChara.CastActionId})";
        logger.Trace(text);

        if (configuration.EverythingDisabled) { return; }

        if (ActiveEncounter != null)
        {
            foreach (var mechanic in ActiveEncounter.GetMechanics())
            {
                mechanic.OnStartingCast(action, battleChara);
            }
        }
    }

    private void OnVFXSpawn(uint target, string vfxPath)
    {
        if (Utils.BlacklistedVFX.AsValueEnumerable().Contains(vfxPath)) { return; }

        var text = new StringBuilder($"VFX: {vfxPath}");

        var obj = dalamud.ObjectTable.SearchByEntityId(target);
        if (obj != null)
        {
            if (obj is ICharacter c)
            {
                if (c is IPlayerCharacter && BlacklistedPcVfx.Contains(vfxPath)) { return; }
                var targetText = c.AddressEquals(dalamud.ObjectTable.LocalPlayer) ? "me" : (c is IPlayerCharacter pc ? pc.GetJob().ToString() : c.BaseId.ToString() ?? "Unknown");
                unsafe
                {
                    text.Append($" spawned on {targetText}, npc id={c.NameId}, model id={c.Struct()->ModelContainer.ModelCharaId}, name npc id={c.NameId}, position={c.Position}, name={c.Name}");
                }
            }
            else
            {
                unsafe
                {
                    text.Append($" spawned on {obj.BaseId}, npc id={obj.Struct()->GetNameId()}, position={obj.Position}");
                }
            }
        }
        logger.Trace(text.ToString());

        if (configuration.EverythingDisabled) { return; }
        if (ActiveEncounter != null)
        {
            foreach (var mechanic in ActiveEncounter.GetMechanics())
            {
                mechanic.OnVFXSpawn(obj, vfxPath);
            }
        }
    }

    private void OnDirectorUpdate(nint a1, uint a2, DirectorUpdateCategory a3, uint a4, uint a5, int a6, int a7, int a8, int a9)
    {
        var text = $"DIRECTOR_UPDATE: {a3}, 0x{a4:X8}, 0x{a5:X8}, 0x{a6:X8}, 0x{a7:X8}, 0x{a8:X8}, 0x{a9:X8}";
        logger.Trace(text);

        if (configuration.EverythingDisabled) { return; }
        if (ActiveEncounter != null)
        {
            if (a3 == DirectorUpdateCategory.Commence ||
                a3 == DirectorUpdateCategory.Recommence)
            {
                ActiveEncounter.IncrementRngSeed();
                moodlesIPC.CheckMoodles();
                ClearNetworkedMechanics();
                ClearNetworkedConditions();
            }
            foreach (var mechanic in ActiveEncounter.GetMechanics())
            {
                mechanic.OnDirectorUpdate(a3);
            }
        }
    }

    private unsafe void OnObjectCreation(nint newObjectPointer)
    {
        dalamud.Framework.Run(() =>
        {
            var text = new StringBuilder("OBJECT_CREATED: ");
            var obj = dalamud.ObjectTable.AsValueEnumerable().FirstOrDefault(x => x.Address == newObjectPointer);
            if (obj == null)
            {
                text.Append($"0x{newObjectPointer:X}");
                logger.Trace(text.ToString());

                if (configuration.EverythingDisabled) { return; }

                if (ActiveEncounter != null)
                {
                    foreach (var mechanic in ActiveEncounter.GetMechanics())
                    {
                        mechanic.OnObjectCreation(newObjectPointer, null);
                    }
                }
                return;
            }

            if (obj.Name.TextValue.Length > 0)
            {
                text.Append($"{obj.Name} ");
            }
            text.Append($"(0x{newObjectPointer:X}|{obj.Position})");
            text.Append($" Kind {obj.ObjectKind}");
            text.Append($" BaseId 0x{obj.BaseId:X}");
            text.Append($" EntityId 0x{obj.EntityId:X}");
            logger.Trace(text.ToString());

            if (configuration.EverythingDisabled) { return; }

            if (ActiveEncounter != null)
            {
                foreach (var mechanic in ActiveEncounter.GetMechanics())
                {
                    mechanic.OnObjectCreation(newObjectPointer, obj);
                }
            }
        });
    }

    private void OnActionEffect(uint ActionID, ushort animationID, ActionEffectType type, uint sourceID, ulong targetIOD, uint damage)
    {

    }

    private void OnActionEffectEvent(ActionEffectSet set)
    {
        var text = new StringBuilder("ACTION: ");

        // Ignore actions from other players
        //var source = set.Source;
        //var target = set.Target;
        //if (source != null &&
        //    source.ObjectKind == ObjectKind.Player &&
        //    source.EntityId != this.dalamud.ClientState.LocalPlayer?.EntityId)
        //{
        //    return;
        //}

        text.Append(set.ToString());
        logger.Trace(text.ToString());

        if (configuration.EverythingDisabled) { return; }

        if (ActiveEncounter != null)
        {
            foreach (var mechanic in ActiveEncounter.GetMechanics())
            {
                mechanic.OnActionEffectEvent(set);
            }
        }
    }

    private void OnActorControl(uint sourceId, uint command, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8, ulong targetId, byte replaying)
    {
        var source = dalamud.ObjectTable.SearchByEntityId(sourceId);
        if (source == null) { return; }
        if (source is not IBattleChara battleChara) { return; }

        if (source is IPlayerCharacter)
        {
            return;
        }

        var text = new StringBuilder($"ACTOR_CONTROL: source {source.Name} (0x{source.BaseId:X}|0x{sourceId:X})");
        text.Append($", command {command}, {p1}, {p2}, {p3}, {p4}, {p5}, {p6}, {p7}, {p8}");
        text.Append($", targetId 0x{targetId:X}, replaying {replaying}");
        logger.Trace(text.ToString());

        if (configuration.EverythingDisabled) { return; }

        if (ActiveEncounter != null)
        {
            foreach (var mechanic in ActiveEncounter.GetMechanics())
            {
                mechanic.OnActorControl(source, command, p1, p2, p3, p4, p5, p6, p7, p8, targetId, replaying);
            }
        }
    }

    private void OnTetherCreate(uint source, uint target, uint data2, uint data3, uint data5)
    {
        var sourceObject = dalamud.ObjectTable.SearchByEntityId(source);
        var targetObject = dalamud.ObjectTable.SearchByEntityId(target);
        if (sourceObject == null || targetObject == null) { return; }

        var text = new StringBuilder($"TETHER_CREATE: source {sourceObject.Name} (0x{source:X}), target {targetObject.Name} (0x{target:X}), {data2}, {data3}, {data5}");
        logger.Trace(text.ToString());

        if (configuration.EverythingDisabled) { return; }

        if (ActiveEncounter != null)
        {
            foreach (var mechanic in ActiveEncounter.GetMechanics())
            {
                mechanic.OnTetherCreate(sourceObject, targetObject, data2, data3, data5);
            }
        }
    }

    private void OnTetherRemoval(uint source, uint data2, uint data3, uint data5)
    {
        var sourceObject = dalamud.ObjectTable.SearchByEntityId(source);
        if (sourceObject == null) { return; }

        var text = new StringBuilder($"TETHER_REMOVE: source {sourceObject.Name} (0x{source:X}), {data2}, {data3}, {data5}");
        logger.Trace(text.ToString());

        if (configuration.EverythingDisabled) { return; }

        if (ActiveEncounter != null)
        {
            foreach (var mechanic in ActiveEncounter.GetMechanics())
            {
                mechanic.OnTetherRemoval(sourceObject, data2, data3, data5);
            }
        }
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (!configuration.EverythingDisabled && ActiveEncounter != null)
        {
            foreach (var mechanic in ActiveEncounter.GetMechanics())
            {
                mechanic.OnFrameworkUpdate(framework);
            }
        }

        UpdateCombatState();
        UpdateWeather();
    }

    private void UpdateCombatState()
    {
        var combatState = dalamud.Condition[ConditionFlag.InCombat];
        if (dalamud.Condition[ConditionFlag.DutyRecorderPlayback])
        {
            if (dalamud.ObjectTable.LocalPlayer == null) { return; }

            unsafe
            {
                var chara = dalamud.ObjectTable.LocalPlayer.Character();
                if (chara == null) { return; }

                combatState = chara->InCombat;
            }
        }

        if (!this.inCombat.HasValue)
        {
            this.inCombat = combatState;
            return;
        }

        if (combatState)
        {
            if (!this.inCombat.Value)
            {
                this.inCombat = true;
                logger.Trace("COMBAT STARTED");
                if (configuration.EverythingDisabled) { return; }

                statusPartyListProcessor.Reset();

                if (ActiveEncounter != null)
                {
                    foreach (var mechanic in ActiveEncounter.GetMechanics())
                    {
                        mechanic.OnCombatStart();
                    }
                }
            }
        }
        else
        {
            if (this.inCombat.Value)
            {
                this.inCombat = false;
                logger.Trace("COMBAT ENDED");
                if (configuration.EverythingDisabled) { return; }

                ClearNetworkedMechanics();
                ClearNetworkedConditions();

                if (ActiveEncounter != null)
                {
                    foreach (var mechanic in ActiveEncounter.GetMechanics())
                    {
                        mechanic.OnCombatEnd();
                    }
                }
            }
        }
    }

    private void UpdateWeather()
    {
        unsafe
        {
            var weatherManager = FFXIVClientStructs.FFXIV.Client.Game.WeatherManager.Instance();
            if (weatherManager == null) { return; }
            var weather = weatherManager->GetCurrentWeather();
            if (this.weather == weather) { return; }

            logger.Trace($"WEATHER: {weather}");

            var prevWeather = this.weather;
            this.weather = weather;

            if (configuration.EverythingDisabled) { return; }
            if (prevWeather > 0 && ActiveEncounter != null)
            {
                foreach (var mechanic in ActiveEncounter.GetMechanics())
                {
                    mechanic.OnWeatherChange(weather);
                }
            }
        }
    }

    private void ClearNetworkedMechanics()
    {
        networkClient.SendAsync(new Message
        {
            action = Message.Action.ClearMechanics,
        }).SafeFireAndForget();
    }

    private void ClearNetworkedConditions()
    {
        networkClient.SendAsync(new Message
        {
            action = Message.Action.ClearConditions,
        }).SafeFireAndForget();
    }
}
