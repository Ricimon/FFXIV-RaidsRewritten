using System.Numerics;
using Newtonsoft.Json;

namespace RaidsRewritten.Network;

public struct Message
{
    public enum Action : uint
    {
        None = 0,

        // To server
        UpdatePlayer = 1,
        UpdateStatus = 2,
        StartMechanic = 3,
        ClearMechanics = 4,
        SyncConditionsOnSelf = 5,
        ClearConditions = 6,
        UpdateFakePlayer = 7,

        // To client
        // Deprecated: 51, 55
        ApplyCondition = 52, // deprecate
        UpdatePartyStatus = 53,
        PlayStaticVfx = 54,
        PlayActorVfxOnTarget = 56,
        PlayActorVfxOnPosition = 57,
        StopVfx = 58,
        UpdateConditions = 59,
        RunMechanicCommand = 60,
        PlaySfx = 61,
    }
    [JsonProperty(PropertyName = "a")]
    public Action action;

    // Common ============

    public enum Role : uint
    {
        None = 0,
        Tank = 1,
        Healer = 2,
        Dps = 3,
    }

    public enum Condition : uint
    {
        None = 0,
        Stun = 1,
        Paralysis = 2,
        Bind = 3,
        Heavy = 4,
        Hysteria = 5,
        Pacify = 6,
        Sleep = 7,
        Knockback = 8,
        FireResistanceDown = 9,
        Flattened = 10,
        MagicVulnerabilityUp = 11,
        DamageDown = 12,
        UmbralTilt = 13,
        AstralTilt = 14,
        Hallucinating = 15,
    }

    // To server ============

    public struct UpdatePlayerPayload
    {
        public ulong contentId;
        public string name;
        public Role role;
        public string party;
    }
    [JsonProperty(PropertyName = "up")]
    public UpdatePlayerPayload? updatePlayer;

    public struct UpdateStatusPayload
    {
        [JsonProperty(PropertyName = "x")]
        public float worldPositionX;
        [JsonProperty(PropertyName = "y")]
        public float worldPositionY;
        [JsonProperty(PropertyName = "z")]
        public float worldPositionZ;
        [JsonProperty(PropertyName = "a")]
        public bool isAlive;
    }
    [JsonProperty(PropertyName = "us")]
    public UpdateStatusPayload? updateStatus;

    public struct StartMechanicPayload
    {
        [JsonProperty(PropertyName = "ri")]
        public string requestId;
        [JsonProperty(PropertyName = "mi")]
        public uint mechanicId;
        [JsonProperty(PropertyName = "x")]
        public float? worldPositionX;
        [JsonProperty(PropertyName = "y")]
        public float? worldPositionY;
        [JsonProperty(PropertyName = "z")]
        public float? worldPositionZ;
        [JsonProperty(PropertyName = "r")]
        public float? rotation;
        [JsonProperty(PropertyName = "ed")]
        public string? extraData;
    }
    [JsonProperty(PropertyName = "sm")]
    public StartMechanicPayload? startMechanic;

    public struct SyncConditionsOnSelf
    {
        public struct ConditionDetails
        {
            // Json deserialization cannot deserialize to UInt128, it has to deserialize to BigInteger
            public BigInteger id;
            [JsonProperty(PropertyName = "c")]
            public Condition condition;
            [JsonProperty(PropertyName = "t")]
            public float timeRemaining;
            [JsonProperty(PropertyName = "n")]
            public bool newlyApplied;
        }
        [JsonProperty(PropertyName = "c")]
        public ConditionDetails[] conditions;
    }
    [JsonProperty(PropertyName = "scos")]
    public SyncConditionsOnSelf? syncConditionsOnSelf;

    public struct UpdateFakePlayerPayload
    {
        [JsonProperty(PropertyName = "i")]
        public ulong contentId;
        [JsonProperty(PropertyName = "n")]
        public string name;
        [JsonProperty(PropertyName = "r")]
        public Role role;
        [JsonProperty(PropertyName = "p")]
        public string party;
        [JsonProperty(PropertyName = "x")]
        public float worldPositionX;
        [JsonProperty(PropertyName = "y")]
        public float worldPositionY;
        [JsonProperty(PropertyName = "z")]
        public float worldPositionZ;
        [JsonProperty(PropertyName = "a")]
        public bool isAlive;
    }
    [JsonProperty(PropertyName = "ufp")]
    public UpdateFakePlayerPayload? updateFakePlayer;

    // To client ============

    public struct ApplyConditionPayload
    {
        [JsonProperty(PropertyName = "c")]
        public Condition condition;
        [JsonProperty(PropertyName = "d")]
        public float duration;
        [JsonProperty(PropertyName = "kbx")]
        public float? knockbackDirectionX;
        [JsonProperty(PropertyName = "kbz")]
        public float? knockbackDirectionZ;
    }
    [JsonProperty(PropertyName = "ac")]
    public ApplyConditionPayload? applyCondition;

    public struct UpdatePartyStatusPayload
    {
        [JsonProperty(PropertyName = "c")]
        public byte connectedPlayersInParty;
    }
    [JsonProperty(PropertyName = "ups")]
    public UpdatePartyStatusPayload? updatePartyStatus;

    public struct PlayStaticVfxPayload
    {
        public BigInteger id;
        [JsonProperty(PropertyName = "v")]
        public string vfxPath;
        [JsonProperty(PropertyName = "o")]
        public bool isOmen;
        [JsonProperty(PropertyName = "x")]
        public float worldPositionX;
        [JsonProperty(PropertyName = "y")]
        public float worldPositionY;
        [JsonProperty(PropertyName = "z")]
        public float worldPositionZ;
        [JsonProperty(PropertyName = "r")]
        public float rotation;
        [JsonProperty(PropertyName = "sx")]
        public float? scaleX;
        [JsonProperty(PropertyName = "sy")]
        public float? scaleY;
        [JsonProperty(PropertyName = "sz")]
        public float? scaleZ;
    }
    [JsonProperty(PropertyName = "psv")]
    public PlayStaticVfxPayload? playStaticVfx;

    public struct PlayActorVfxOnTargetPayload
    {
        [JsonProperty(PropertyName = "v")]
        public string vfxPath;
        [JsonProperty(PropertyName = "ct")]
        public ulong[] contentIdTargets;
        [JsonProperty(PropertyName = "it")]
        public string[] customIdTargets;
    }
    [JsonProperty(PropertyName = "pavt")]
    public PlayActorVfxOnTargetPayload? playActorVfxOnTarget;

    public struct PlayActorVfxOnPositionPayload
    {
        [JsonProperty(PropertyName = "v")]
        public string vfxPath;
        [JsonProperty(PropertyName = "x")]
        public float worldPositionX;
        [JsonProperty(PropertyName = "y")]
        public float worldPositionY;
        [JsonProperty(PropertyName = "z")]
        public float worldPositionZ;
        [JsonProperty(PropertyName = "r")]
        public float rotation;
    }
    [JsonProperty(PropertyName = "pavp")]
    public PlayActorVfxOnPositionPayload? playActorVfxOnPosition;

    public struct StopVfxPayload
    {
        public BigInteger id;
    }
    [JsonProperty(PropertyName = "sv")]
    public StopVfxPayload? stopVfx;

    public struct UpdateConditionsPayload
    {
        public struct ConditionDetails
        {
            public BigInteger id;
            [JsonProperty(PropertyName = "c")]
            public Condition condition;
            [JsonProperty(PropertyName = "t")]
            public float timeRemaining;
            [JsonProperty(PropertyName = "n")]
            public bool newlyApplied;
            [JsonProperty(PropertyName = "cc")]
            public bool isClientControlled;

            [JsonProperty(PropertyName = "kbx")]
            public float knockbackDirectionX;
            [JsonProperty(PropertyName = "kbz")]
            public float knockbackDirectionZ;

            [JsonProperty(PropertyName = "psi")]
            public float paralysisStunInterval;
            [JsonProperty(PropertyName = "psd")]
            public float paralysisStunDuration;

            [JsonProperty(PropertyName = "hri")]
            public float hysteriaRedirectionInterval;
        }
        public struct Player
        {
            [JsonProperty(PropertyName = "i")]
            public ulong contentId;
            [JsonProperty(PropertyName = "c")]
            public ConditionDetails[] conditions;
        }
        [JsonProperty(PropertyName = "p")]
        public Player[] players;
    }
    [JsonProperty(PropertyName = "uc")]
    public UpdateConditionsPayload? updateConditions;

    public struct RunMechanicCommandPayload
    {
        [JsonProperty(PropertyName = "i")]
        public int mechanicCommandId;
        [JsonProperty(PropertyName = "x")]
        public float? worldPositionX;
        [JsonProperty(PropertyName = "y")]
        public float? worldPositionY;
        [JsonProperty(PropertyName = "z")]
        public float? worldPositionZ;
        [JsonProperty(PropertyName = "r")]
        public float? rotation;
        [JsonProperty(PropertyName = "ed")]
        public string? extraData;
    }
    [JsonProperty(PropertyName = "rmc")]
    public RunMechanicCommandPayload? runMechanicCommand;

    public struct PlaySfxPayload
    {
        [JsonProperty(PropertyName = "s")]
        public string sfxPath;
        [JsonProperty(PropertyName = "i")]
        public int sfxIndex;
    }
    [JsonProperty(PropertyName = "ps")]
    public PlaySfxPayload? playSfx;
}
