using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RaidsRewritten.Interop;
using RaidsRewritten.Network;
using RaidsRewritten.UI.Util;
using RaidsRewritten.UI.View;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Encounters.TEA;

public class TeaRewritten : IEncounter
{
    public uint TerritoryId => 887;

    public string Name => "TEA Rewritten";

    // Config
    private string RngSeedKey => $"{Name}.RngSeed";
    private string BlindProgModeKey => $"{Name}.BlindProgMode";
    private string FireTornadoKey => $"{Name}.FireTornado";
    private string PickyDollsKey => $"{Name}.PickyDolls";
    private string SurfsUpKey => $"{Name}.SurfsUp";
    private string HawkTowerKey => $"{Name}.HawkTower";
    private string KKickKey => $"{Name}.KKick";
    private string ShanoaParkKey => $"{Name}.ShanoaPark";
    private string NisiTowersKey => $"{Name}.NisiTowers";
    private string ChakramBallsKey => $"{Name}.ChakramBalls";
    private string IcePlusKey => $"{Name}.IcePlus";
    private string MoreChakramsKey => $"{Name}.MoreChakrams";
    private string SuperJumpPlusKey => $"{Name}.SuperJumpPlus";
    private string GearBeamKey => $"{Name}.GearBeam";
    private string ScrewdriverKey => $"{Name}.Screwdriver";
    private string InceptionCorridorKey => $"{Name}.InceptionCorridor";
    private string AnimalFarmKey => $"{Name}.AnimalFarm";
    private string JWaveSpreadsKey => $"{Name}.JWaveSpreads";
    private string WormholeSuperJumpKey => $"{Name}.WormholeSuperJump";
    private string LightDarkTowersKey => $"{Name}.LightDarkTowers";

    private readonly Mechanic.Factory mechanicFactory;
    private readonly DalamudServices dalamud;
    private readonly Configuration configuration;
    private readonly NetworkClient networkClient;
    private readonly NetworkClientUi networkClientUi;
    private readonly PerfectAlexanderCutscenePreview cutscenePreview;
    private readonly CutsceneEditorWindow sceneEditor;

    private readonly List<Mechanic> mechanics = [];
    private readonly Dictionary<string, bool> defaultBoolSettings;
    private readonly Dictionary<string, int> defaultIntSettings;
    private readonly HashSet<string> networkedMechanics;

    public TeaRewritten(Mechanic.Factory mechanicFactory, DalamudServices dalamud, Configuration configuration, NetworkClient networkClient, NetworkClientUi networkClientUi, PerfectAlexanderCutscenePreview cutscenePreview, CutsceneEditorWindow sceneEditor)
    {
        this.mechanicFactory = mechanicFactory;
        this.dalamud = dalamud;
        this.configuration = configuration;
        this.networkClient = networkClient;
        this.networkClientUi = networkClientUi;
        this.cutscenePreview = cutscenePreview;
        this.sceneEditor = sceneEditor;

        this.defaultBoolSettings = new()
        {
            { FireTornadoKey, true },
            { PickyDollsKey, true },
            { SurfsUpKey, true },
            { HawkTowerKey, true },
            { KKickKey, true },
            { ShanoaParkKey, true },
            { NisiTowersKey, true },
            { ChakramBallsKey, true },
            { IcePlusKey, true },
            { MoreChakramsKey, true },
            { SuperJumpPlusKey, false },
            { GearBeamKey, true },
            { ScrewdriverKey, true },
            { InceptionCorridorKey, true },
            { AnimalFarmKey, true },
            { JWaveSpreadsKey, true },
            { WormholeSuperJumpKey, true },
            { LightDarkTowersKey, true },
        };

        this.defaultIntSettings = new()
        {
        };

        this.networkedMechanics = [
            FireTornadoKey,
            HawkTowerKey,
            ShanoaParkKey,
            NisiTowersKey,
            SuperJumpPlusKey,
            ScrewdriverKey,
            AnimalFarmKey,
            JWaveSpreadsKey,
            WormholeSuperJumpKey,
            LightDarkTowersKey,
            ];
    }

    public IEnumerable<Mechanic> GetMechanics()
    {
        return mechanics;
    }

    public void RefreshMechanics()
    {
        Unload();

        var rngSeedString = configuration.GetEncounterSetting(RngSeedKey, string.Empty);
        int rngSeed = RandomUtilities.HashToRngSeed(rngSeedString);

        if (GetEncounterSetting(FireTornadoKey))
        {
            mechanics.Add(mechanicFactory.Create<FireTornado>());
        }
        if (GetEncounterSetting(PickyDollsKey))
        {
            var pickyDolls = mechanicFactory.Create<PickyDolls>();
            pickyDolls.RngSeed = rngSeed;
            mechanics.Add(pickyDolls);
        }
        if (GetEncounterSetting(SurfsUpKey))
        {
            var surfsUp = mechanicFactory.Create<SurfsUp>();
            mechanics.Add(surfsUp);
        }
        if (GetEncounterSetting(HawkTowerKey))
        {
            var hawkTower = mechanicFactory.Create<HawkTower>();
            mechanics.Add(hawkTower);
        }
        if (GetEncounterSetting(KKickKey))
        {
            var kkick = mechanicFactory.Create<KKick>();
            mechanics.Add(kkick);
        }
        if (GetEncounterSetting(ShanoaParkKey))
        {
            var nisiTowers = GetEncounterSetting(NisiTowersKey);
            var shanoaPark = mechanicFactory.Create<ShanoaPark>();
            shanoaPark.EasyMode = !nisiTowers;
            mechanics.Add(shanoaPark);
            if (nisiTowers)
            {
                var shanoaAndNisi = mechanicFactory.Create<ShanoaAndNisi>();
                shanoaAndNisi.RngSeed = rngSeed;
                shanoaAndNisi.ShanoaPark = shanoaPark;
                mechanics.Add(shanoaAndNisi);
            }
            var shanoaAndAlexPrime = mechanicFactory.Create<ShanoaAndAlexPrime>();
            shanoaAndAlexPrime.RngSeed = rngSeed;
            shanoaAndAlexPrime.ShanoaPark = shanoaPark;
            mechanics.Add(shanoaAndAlexPrime);
        }
        if (GetEncounterSetting(ShanoaParkKey) && GetEncounterSetting(FireTornadoKey))
        {
            var shanoaAndFireTornado = mechanicFactory.Create<ShanoaAndFireTornado>();
            mechanics.Add(shanoaAndFireTornado);
        }
        if (GetEncounterSetting(ChakramBallsKey))
        {
            var chakramBalls = mechanicFactory.Create<ChakramBalls>();
            chakramBalls.RngSeed = rngSeed;
            mechanics.Add(chakramBalls);
        }
        if (GetEncounterSetting(IcePlusKey))
        {
            var icePlus = mechanicFactory.Create<IcePlus>();
            icePlus.RngSeed = rngSeed;
            mechanics.Add(icePlus);
        }
        if (GetEncounterSetting(MoreChakramsKey))
        {
            var moreChakrams = mechanicFactory.Create<MoreChakrams>();
            moreChakrams.RngSeed = rngSeed;
            mechanics.Add(moreChakrams);
        }
        if (GetEncounterSetting(SuperJumpPlusKey))
        {
            mechanics.Add(mechanicFactory.Create<SuperJumpPlus>());
        }
        if (GetEncounterSetting(GearBeamKey))
        {
            var gearBeam = mechanicFactory.Create<GearBeams>();
            gearBeam.RngSeed = rngSeed;
            mechanics.Add(gearBeam);
        }
        if (GetEncounterSetting(ScrewdriverKey))
        {
            var screwdriver = mechanicFactory.Create<Screwdriver>();
            screwdriver.RngSeed = rngSeed;
            mechanics.Add(screwdriver);
        }
        if (GetEncounterSetting(InceptionCorridorKey))
        {
            mechanics.Add(mechanicFactory.Create<InceptionCorridor>());
        }
        if (GetEncounterSetting(AnimalFarmKey))
        {
            var animalFarm = mechanicFactory.Create<AnimalFarm>();
            animalFarm.RngSeed = rngSeed;
            mechanics.Add(animalFarm);
        }
        if (GetEncounterSetting(JWaveSpreadsKey))
        {
            mechanics.Add(mechanicFactory.Create<JWaveSpreads>());
        }
        if (GetEncounterSetting(WormholeSuperJumpKey))
        {
            mechanics.Add(mechanicFactory.Create<WormholeSuperJump>());
        }
        if (GetEncounterSetting(LightDarkTowersKey))
        {
            var lightDarkTowers = mechanicFactory.Create<LightDarkTowers>();
            lightDarkTowers.RngSeed = rngSeed;
            mechanics.Add(lightDarkTowers);
        }
    }

    public void Unload()
    {
        foreach (var mechanic in mechanics)
        {
            mechanic.Reset();
        }
        mechanics.Clear();
    }

    public void IncrementRngSeed()
    {
        string rngSeed = configuration.GetEncounterSetting(RngSeedKey, string.Empty);
        rngSeed = EncounterUtilities.IncrementRngSeed(rngSeed);
        configuration.EncounterSettings[RngSeedKey] = rngSeed;
        configuration.Save();
        this.dalamud.ChatGui.PrintSystemMessage($"RNG seed is now {rngSeed}", PluginInitializer.Name);
        RefreshMechanics();
    }

    public void DrawConfig()
    {
        var debug = false;
#if DEBUG
        debug = true;
#endif
        if (ImGui.Button("Open cutscene editor")) { sceneEditor.Visible = true; }
        if (cutscenePreview.IsActive)
        {
            if (ImGui.Button("Stop cutscene preview")) { cutscenePreview.RequestStop(); }
        }
        else
        {
            if (ImGui.Button("Preview Perfect Alexander transformation (experimental)")) { cutscenePreview.RequestTransformationPreview(); }
            if (ImGui.Button("Preview TEA introduction")) { cutscenePreview.RequestPreview(); }
        }
        ImGui.TextWrapped("Preview from an inn room with Hyperborea loaded and its exploration session off. Press Esc or use /rr stoppreview to stop and return. Press Shift+Esc if the HUD stays hidden after returning.");
        if (ImGui.Button("Clear stuck loading overlay")) { cutscenePreview.RequestClearLoading(); }
        if (cutscenePreview.Status.Length > 0) { ImGui.TextWrapped(cutscenePreview.Status); }

        var arenaPan = configuration.GetEncounterSetting(PerfectAlexanderCameraOverride.SettingKey, false);
        if (ImGui.Checkbox("Pan around arena during Perfect Alexander cutscene", ref arenaPan))
        {
            configuration.EncounterSettings[PerfectAlexanderCameraOverride.SettingKey] = arenaPan.ToString();
            configuration.Save();
        }

        networkClientUi.DrawConfig();
        ImGui.Spacing();

        if (ImGui.Button("Apply Intended Difficulty"))
        {
            ApplyIntendedFightSettings();
        }
        ImGui.SameLine();
        if (ImGui.Button("Disable Everything"))
        {
            DisableEverything();
        }

        ImGui.SetNextItemWidth(140);
        string rngSeed = configuration.GetEncounterSetting(RngSeedKey, string.Empty);
        if (ImGui.InputText("RNG Seed", ref rngSeed, 100))
        {
            configuration.EncounterSettings[RngSeedKey] = rngSeed;
            configuration.Save();
            RefreshMechanics();
        }
        ImGui.SameLine();
        Common.HelpMarker("Make sure all players are on the same RNG seed");

        if (configuration.GetEncounterSetting(BlindProgModeKey, true))
        {
            using (var iconFont = ImRaii.PushFont(UiBuilder.IconFont))
            {
                var errorIcon = FontAwesomeIcon.EyeSlash.ToIconString();
                ImGui.Text(errorIcon);
            }
            ImGui.SameLine();
            ImGui.Text("Blind prog mode, mechanic names hidden");

            var intendedDifficultyActive = true;
            foreach(var setting in defaultBoolSettings)
            {
                if (configuration.GetEncounterSetting(setting.Key, setting.Value) != setting.Value)
                {
                    intendedDifficultyActive = false;
                    break;
                }
            }
            if (!intendedDifficultyActive)
            {
                using (var iconFont = ImRaii.PushFont(UiBuilder.IconFont))
                {
                    var errorIcon = FontAwesomeIcon.ExclamationTriangle.ToIconString();
                    ImGui.TextColored(Vector4Colors.Yellow, errorIcon);
                }
                ImGui.SameLine();
                ImGui.Text("Intended difficulty is not active");
            }

            if (!networkClient.IsConnected)
            {
                using (var iconFont = ImRaii.PushFont(UiBuilder.IconFont))
                {
                    var errorIcon = FontAwesomeIcon.ExclamationTriangle.ToIconString();
                    ImGui.TextColored(Vector4Colors.Yellow, errorIcon);
                }
                ImGui.SameLine();
                ImGui.Text("A server connection is required for some mechanics");
            }
            if (ImGui.Button("Show Mechanic Toggles"))
            {
                configuration.EncounterSettings[BlindProgModeKey] = bool.FalseString;
                configuration.Save();
            }
            return;
        }

        bool fireTornado = GetEncounterSetting(FireTornadoKey);
        using (ImRaii.Disabled(!networkClient.IsConnected && !debug))
        {
            if (ImGui.Checkbox("Fire Tornado", ref fireTornado))
            {
                configuration.EncounterSettings[FireTornadoKey] =
                    fireTornado ? bool.TrueString : bool.FalseString;
                configuration.Save();
                RefreshMechanics();
            }
        }
        ServerRequiredTooltip();

        bool pickyDolls = GetEncounterSetting(PickyDollsKey);
        if (ImGui.Checkbox("Picky Dolls", ref pickyDolls))
        {
            configuration.EncounterSettings[PickyDollsKey] =
                pickyDolls ? bool.TrueString : bool.FalseString;
            configuration.Save();
            RefreshMechanics();
        }

        bool surfsUp = GetEncounterSetting(SurfsUpKey);
        if (ImGui.Checkbox("Surfs Up!", ref surfsUp))
        {
            configuration.EncounterSettings[SurfsUpKey] =
                surfsUp ? bool.TrueString : bool.FalseString;
            configuration.Save();
            RefreshMechanics();
        }

        bool hawkTower = GetEncounterSetting(HawkTowerKey);
        using (ImRaii.Disabled(!networkClient.IsConnected && !debug))
        {
            if (ImGui.Checkbox("Hawk Tuawer (tower)", ref hawkTower))
            {
                configuration.EncounterSettings[HawkTowerKey] =
                    hawkTower ? bool.TrueString : bool.FalseString;
                configuration.Save();
                RefreshMechanics();
            }
        }
        ServerRequiredTooltip();

        bool kkick = GetEncounterSetting(KKickKey);
        if (ImGui.Checkbox("K-Kick", ref kkick))
        {
            configuration.EncounterSettings[KKickKey] =
                kkick ? bool.TrueString : bool.FalseString;
            configuration.Save();
            RefreshMechanics();
        }

        bool shanoaPark = GetEncounterSetting(ShanoaParkKey);
        using (ImRaii.Disabled(!networkClient.IsConnected && !debug))
        {
            if (ImGui.Checkbox("Shanoa Park", ref shanoaPark))
            {
                configuration.EncounterSettings[ShanoaParkKey] =
                    shanoaPark ? bool.TrueString : bool.FalseString;
                configuration.Save();
                RefreshMechanics();
            }
        }
        ServerRequiredTooltip();

        bool nisiTowers = GetEncounterSetting(NisiTowersKey);
        using (ImRaii.Disabled(!networkClient.IsConnected && !debug))
        {
            if (ImGui.Checkbox("Nisi Towers", ref nisiTowers))
            {
                configuration.EncounterSettings[NisiTowersKey] =
                    nisiTowers ? bool.TrueString : bool.FalseString;
                configuration.Save();
                RefreshMechanics();
            }
        }
        ServerRequiredTooltip();

        bool chakramBalls = GetEncounterSetting(ChakramBallsKey);
        if (ImGui.Checkbox("Rolling Balls", ref chakramBalls))
        {
            configuration.EncounterSettings[ChakramBallsKey] =
                chakramBalls ? bool.TrueString : bool.FalseString;
            configuration.Save();
            RefreshMechanics();
        }

        bool icePlus = GetEncounterSetting(IcePlusKey);
        if (ImGui.Checkbox("Ice+", ref icePlus))
        {
            configuration.EncounterSettings[IcePlusKey] =
                icePlus ? bool.TrueString : bool.FalseString;
            configuration.Save();
            RefreshMechanics();
        }

        bool moreChakrams = GetEncounterSetting(MoreChakramsKey);
        if (ImGui.Checkbox("More Chakrams", ref moreChakrams))
        {
            configuration.EncounterSettings[MoreChakramsKey] =
                moreChakrams ? bool.TrueString : bool.FalseString;
            configuration.Save();
            RefreshMechanics();
        }

        bool gearBeam = GetEncounterSetting(GearBeamKey);
        if (ImGui.Checkbox("Gear Weal", ref gearBeam))
        {
            configuration.EncounterSettings[GearBeamKey] =
                gearBeam ? bool.TrueString : bool.FalseString;
            configuration.Save();
            RefreshMechanics();
        }

        bool screwdriver = GetEncounterSetting(ScrewdriverKey);
        using (ImRaii.Disabled(!networkClient.IsConnected && !debug))
        {
            if (ImGui.Checkbox("Screwdriver", ref screwdriver))
            {
                configuration.EncounterSettings[ScrewdriverKey] =
                    screwdriver ? bool.TrueString : bool.FalseString;
                configuration.Save();
                RefreshMechanics();
            }
        }
        ServerRequiredTooltip();

        bool inceptionCorridor = GetEncounterSetting(InceptionCorridorKey);
        if (ImGui.Checkbox("Hot Inception", ref inceptionCorridor))
        {
            configuration.EncounterSettings[InceptionCorridorKey] =
                inceptionCorridor ? bool.TrueString : bool.FalseString;
            configuration.Save();
            RefreshMechanics();
        }

        bool animalFarm = GetEncounterSetting(AnimalFarmKey);
        using (ImRaii.Disabled(!networkClient.IsConnected && !debug))
        {
            if (ImGui.Checkbox("Animal Farm", ref animalFarm))
            {
                configuration.EncounterSettings[AnimalFarmKey] =
                    animalFarm ? bool.TrueString : bool.FalseString;
                configuration.Save();
                RefreshMechanics();
            }
        }
        ServerRequiredTooltip();

        bool wormholeSuperJump = GetEncounterSetting(WormholeSuperJumpKey);
        using (ImRaii.Disabled(!networkClient.IsConnected && !debug))
        {
            if (ImGui.Checkbox("Actual Wormholes", ref wormholeSuperJump))
            {
                configuration.EncounterSettings[WormholeSuperJumpKey] =
                    wormholeSuperJump ? bool.TrueString : bool.FalseString;
                configuration.Save();
                RefreshMechanics();
            }
        }
        ServerRequiredTooltip();

        bool jWaveSpreads = GetEncounterSetting(JWaveSpreadsKey);
        using (ImRaii.Disabled(!networkClient.IsConnected && !debug))
        {
            if (ImGui.Checkbox("JS-Waves", ref jWaveSpreads))
            {
                configuration.EncounterSettings[JWaveSpreadsKey] =
                    jWaveSpreads ? bool.TrueString : bool.FalseString;
                configuration.Save();
                RefreshMechanics();
            }
        }
        ServerRequiredTooltip();

        bool lightDarkTowers = GetEncounterSetting(LightDarkTowersKey);
        using (ImRaii.Disabled(!networkClient.IsConnected && !debug))
        {
            if (ImGui.Checkbox("Tilted Towers", ref lightDarkTowers))
            {
                configuration.EncounterSettings[LightDarkTowersKey] =
                    lightDarkTowers ? bool.TrueString : bool.FalseString;
                configuration.Save();
                RefreshMechanics();
            }
        }
        ServerRequiredTooltip();

        ImGui.Spacing();
        ImGui.Text("Scrapped Mechanics");

        bool superJumpPlus = GetEncounterSetting(SuperJumpPlusKey);
        using (ImRaii.Disabled(!networkClient.IsConnected && !debug))
        {
            if (ImGui.Checkbox("Super Super Jump", ref superJumpPlus))
            {
                configuration.EncounterSettings[SuperJumpPlusKey] =
                    superJumpPlus ? bool.TrueString : bool.FalseString;
                configuration.Save();
                RefreshMechanics();
            }
        }
        ServerRequiredTooltip();

        if (!configuration.GetEncounterSetting(BlindProgModeKey, true) &&
            ImGui.Button("Hide Mechanic Toggles (blind prog mode)"))
        {
            configuration.EncounterSettings[BlindProgModeKey] = bool.TrueString;
            configuration.Save();
        }
    }

    private bool GetEncounterSetting(string key)
    {
        var debug = false;
#if DEBUG
        debug = true;
#endif

        if (networkedMechanics.Contains(key) && !debug)
        {
            return configuration.GetEncounterSetting(key, defaultBoolSettings[key]) &&
                networkClient.IsConnected;
        }
        else
        {
            return configuration.GetEncounterSetting(key, defaultBoolSettings[key]);
        }
    }

    private void ServerRequiredTooltip()
    {
        if (!networkClient.IsConnected && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip("Requires a server connection");
        }
    }

    private void ApplyIntendedFightSettings()
    {
        foreach (var setting in defaultBoolSettings)
        {
            configuration.EncounterSettings.Remove(setting.Key);
        }

        foreach (var setting in defaultIntSettings)
        {
            configuration.EncounterSettings.Remove(setting.Key);
        }

        configuration.Save();
        RefreshMechanics();
    }

    private void DisableEverything()
    {
        foreach (var setting in defaultBoolSettings)
        {
            configuration.EncounterSettings[setting.Key] = bool.FalseString;
        }

        configuration.Save();
        RefreshMechanics();
    }
}
