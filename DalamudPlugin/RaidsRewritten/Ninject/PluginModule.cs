using System;
using Dalamud.Interface.Windowing;
using Ninject;
using Ninject.Activation;
using Ninject.Modules;
using RaidsRewritten.Game;
using RaidsRewritten.Cutscenes;
using RaidsRewritten.Input;
using RaidsRewritten.Interop;
using RaidsRewritten.IPC;
using RaidsRewritten.Log;
using RaidsRewritten.Memory;
using RaidsRewritten.Network;
using RaidsRewritten.Scripts;
using RaidsRewritten.Scripts.Attacks;
using RaidsRewritten.Scripts.Attacks.Omens;
using RaidsRewritten.Scripts.Conditions;
using RaidsRewritten.Scripts.Encounters;
using RaidsRewritten.Scripts.Encounters.E1S;
using RaidsRewritten.Scripts.Encounters.TEA;
using RaidsRewritten.Scripts.Encounters.UCOB;
using RaidsRewritten.Scripts.Models;
using RaidsRewritten.Scripts.Systems;
using RaidsRewritten.Spawn;
using RaidsRewritten.UI;
using RaidsRewritten.UI.View;

namespace RaidsRewritten.Ninject;

public class PluginModule : NinjectModule
{
    public override void Load()
    {
        // External Libraries (and taken code)
        Bind<DalamudServices>().ToSelf();
        Bind<MapEffectProcessor>().ToSelf().InSingletonScope();
        Bind<ObjectEffectProcessor>().ToSelf().InSingletonScope();
        Bind<ActorControlProcessor>().ToSelf().InSingletonScope();
        Bind<TetherProcessor>().ToSelf().InSingletonScope();
        Bind<ResourceLoader>().ToSelf().InSingletonScope();
        Bind<VfxSpawn>().ToSelf().InSingletonScope();
        Bind<ChatBubbleService>().ToSelf();
        Bind<IDalamudHook, StatusCommonProcessor>().To<StatusCommonProcessor>().InSingletonScope();
        Bind<IDalamudHook, StatusProcessor>().To<StatusProcessor>().InSingletonScope();
        Bind<IDalamudHook, StatusCustomProcessor>().To<StatusCustomProcessor>().InSingletonScope();
        Bind<IDalamudHook, StatusPartyListProcessor>().To<StatusPartyListProcessor>().InSingletonScope();
        Bind<IDalamudHook, StatusTargetInfoProcessor>().To<StatusTargetInfoProcessor>().InSingletonScope();
        Bind<IDalamudHook, StatusTargetInfoBuffDebuffProcessor>().To<StatusTargetInfoBuffDebuffProcessor>().InSingletonScope();
        Bind<IDalamudHook, StatusFocusTargetProcessor>().To<StatusFocusTargetProcessor>().InSingletonScope();
        Bind<IDalamudHook, StatusFlyPopupTextProcessor>().To<StatusFlyPopupTextProcessor>().InSingletonScope();

        // IPC
        Bind<MoodlesIPC>().ToSelf().InSingletonScope();

        // Plugin classes
        Bind<Plugin>().ToSelf().InSingletonScope();
        Bind<IDalamudHook>().To<PluginUIContainer>().InSingletonScope();
        Bind<IDalamudHook>().To<CommandDispatcher>().InSingletonScope();
        Bind<IDalamudHook, EncounterManager>().To<EncounterManager>().InSingletonScope();
        Bind<Lazy<EncounterManager>>().ToMethod(c => new Lazy<EncounterManager>(() => c.Kernel.Get<EncounterManager>()));
        Bind<IDalamudHook, EntityManager>().To<EntityManager>().InSingletonScope();
        Bind<Lazy<EntityManager>>().ToMethod(c => new Lazy<EntityManager>(() => c.Kernel.Get<EntityManager>()));
        Bind<Mechanic.Factory>().ToSelf();
        Bind<InputEventSource>().ToSelf().InSingletonScope();
        Bind<EcsContainer>().ToSelf().InSingletonScope();
        Bind<IDalamudHook, EcsRunner>().To<EcsRunner>().InSingletonScope();
        Bind<CommonQueries>().ToSelf().InSingletonScope();
        Bind<NetworkClient>().ToSelf().InSingletonScope();
        Bind<NetworkClientMessageHandler>().ToSelf().WhenInjectedInto<NetworkClient>().InSingletonScope();
        Bind<NetworkClientUi>().ToSelf();
        Bind<StatusManager>().ToSelf().InSingletonScope();

        // Native control overrides
        Bind<CutsceneStore>().ToSelf().InSingletonScope();
        Bind<PerfectAlexanderTransformation>().ToSelf().InSingletonScope();
        Bind<IDalamudHook, PerfectAlexanderEncounterReplacement>().To<PerfectAlexanderEncounterReplacement>().InSingletonScope();
        Bind<IDalamudHook, PerfectAlexanderCutscenePreview>().To<PerfectAlexanderCutscenePreview>().InSingletonScope();
        Bind<IDalamudHook>().To<PerfectAlexanderCameraOverride>().InSingletonScope();
        Bind<PlayerManager>().ToSelf().InSingletonScope();
        Bind<PlayerMovementOverride>().ToSelf().WhenInjectedInto<PlayerManager>().InSingletonScope();
        Bind<PlayerCameraOverride>().ToSelf().WhenInjectedInto<PlayerManager>().InSingletonScope();
        Bind<ActionManagerEx>().ToSelf().WhenInjectedInto<PlayerManager>().InSingletonScope();
        Bind<HotbarManager>().ToSelf().WhenInjectedInto<PlayerManager>().InSingletonScope();
        Bind<IDalamudHook, CutsceneCameraOverride>().To<CutsceneCameraOverride>().InSingletonScope();

        // Views and Presenters
        Bind<WindowSystem>().ToMethod(_ => new(PluginInitializer.Name)).InSingletonScope();
        Bind<IPluginUIView, EffectsRenderer>().To<EffectsRenderer>().InSingletonScope();
        Bind<IPluginUIView, MainWindow>().To<MainWindow>().InSingletonScope();
        Bind<IPluginUIView, CutsceneEditorWindow>().To<CutsceneEditorWindow>().InSingletonScope();
        Bind<IPluginUIView, HelpWindow>().To<HelpWindow>().InSingletonScope();
        Bind<IPluginUIView, ChangelogWindow>().To<ChangelogWindow>().InSingletonScope();

        // Data
        Bind<Configuration>().ToMethod(GetConfiguration).InSingletonScope();

        // Encounters
        Bind<IEncounter>().To<EdenPrimeTest>().InSingletonScope();
        Bind<IEncounter>().To<UcobRewritten>().InSingletonScope();
        Bind<IEncounter>().To<TeaRewritten>().InSingletonScope();

        // Entities
        // Models
        Bind<IEntity>().To<Chefbingus>();
        Bind<IEntity>().To<Gear>();
        Bind<IEntity>().To<Bolt>();
        Bind<IEntity, ISystem>().To<Shanoa>();
        Bind<IEntity, ISystem>().To<SteamChakram>();
        Bind<IEntity>().To<Bananas>();
        // Omens
        Bind<IEntity>().To<CircleOmen>();
        Bind<IEntity>().To<Fan90Omen>();
        Bind<IEntity>().To<Fan120Omen>();
        Bind<IEntity>().To<RectangleOmen>();
        Bind<IEntity>().To<LineOmen>();
        Bind<IEntity>().To<ShortStarOmen>();
        Bind<IEntity>().To<LongStarOmen>();
        Bind<IEntity>().To<ExaflareOmen>();
        Bind<IEntity>().To<OneThirdDonutOmen>();
        Bind<IEntity>().To<ConflagDonut>();
        Bind<IEntity>().To<KnockbackOmen>();
        Bind<ISystem>().To<TetherOmen>();
        Bind<IEntity, ISystem>().To<NisiTowerOmen>();
        Bind<IEntity, ISystem>().To<RotatingLockOnOmen>();

        // Attacks
        Bind<IEntity, ISystem>().To<TwisterObstacleCourse>();
        Bind<IEntity, ISystem>().To<Twister>();
        Bind<IEntity, ISystem>().To<RollingBall>();
        Bind<IEntity, ISystem>().To<Fan>();
        Bind<IEntity, ISystem>().To<Circle>();
        Bind<IEntity, ISystem>().To<Donut>();
        Bind<IEntity, ISystem>().To<Scripts.Attacks.LightningCorridor>();
        Bind<IEntity, ISystem>().To<Exaflare>();
        Bind<IEntity, ISystem>().To<ExaflareRow>();
        Bind<IEntity, ISystem>().To<Scripts.Attacks.LiquidHeaven>();
        Bind<IEntity, ISystem>().To<JumpableShockwave>();
        Bind<IEntity, ISystem>().To<Dreadknight>();
        Bind<IEntity, ISystem>().To<ADS>();
        Bind<IEntity, ISystem>().To<DistanceSnapshotTether>();
        Bind<IEntity, ISystem>().To<Puddle>();
        Bind<IEntity, ISystem>().To<ExpandingPuddle>();
        Bind<IEntity, ISystem>().To<Star>();
        Bind<IEntity, ISystem>().To<Tornado>();
        Bind<IEntity, ISystem>().To<OctetDonut>();
        Bind<IEntity, ISystem>().To<RepellingCannonADS>();
        Bind<IEntity, ISystem>().To<CircleBladeMelusine>();
        Bind<IEntity, ISystem>().To<NerveGasKaliya>();
        Bind<IEntity, ISystem>().To<VoidGate>();
        Bind<IEntity, ISystem>().To<ArticulatedBit>();
        Bind<IEntity, ISystem>().To<FireTornadoEntity>();
        Bind<ISystem>().To<FireTornadoEntity.Donut>();
        Bind<ISystem>().To<FireTornadoEntity.Cone>();
        Bind<IEntity, ISystem>().To<GearBeam>();
        Bind<IEntity, ISystem>().To<Screw>();
        Bind<IEntity, ISystem>().To<TrineSurround>();
        Bind<IEntity, ISystem>().To<SirenDynamo>();
        Bind<IEntity, ISystem>().To<TransfigurationZone>();

        // Systems
        Bind<ISystem>().To<Player>();
        Bind<ISystem>().To<DelayedAction>();
        Bind<ISystem>().To<FlecsSystem>();
        Bind<ISystem>().To<TransformSystem>();
        Bind<ISystem>().To<VfxSystem>();
        Bind<ISystem>().To<OmenSystem>();
        Bind<ISystem, IDalamudHook>().To<ModelSystem>().InSingletonScope();
        Bind<ISystem>().To<PropSystem>().InSingletonScope();
        Bind<ISystem>().To<FileReplacementSystem>();
        Bind<ISystem>().To<InputSystem>();
        Bind<ISystem>().To<NetworkClientSystem>();
        Bind<ISystem>().To<StatusSystem>();
        Bind<ISystem>().To<PartyPlayersSystem>();
        Bind<ISystem>().To<PlayerModelSystem>();
        Bind<ISystem, Scripts.Encounters.TEA.IntroCutscene>().To<Scripts.Encounters.TEA.IntroCutscene>().InSingletonScope();

        // Conditions
        Bind<ISystem>().To<Condition>();
        Bind<IDalamudHook>().To<Knockback>();
        Bind<ISystem>().To<Temperature>();
        Bind<ISystem>().To<Paralysis>();
        Bind<ISystem>().To<Hysteria>();
        Bind<ISystem>().To<Hallucinating>();

        // Logging
        Bind<ILogger>().To<DalamudLogger>();
        Bind<DalamudLoggerProvider>().ToSelf();

        // Misc
        Bind<Random>().ToConstant(new Random());
    }

    private Configuration GetConfiguration(IContext context)
    {
        var configuration = 
            PluginInitializer.PluginInterface.GetPluginConfig() as Configuration
            ?? new Configuration();
        configuration.Initialize(PluginInitializer.PluginInterface);
        return configuration;
    }
}
