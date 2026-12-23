namespace RaidsRewritten.Network;

// To server
public enum NetworkMechanic : uint
{
    None = 0,
    Spread = 1,
    Enumeration = 10,
    ExplosiveTrap = 20,
    // TEA - to server
    TeaFireTornado1 = 1000,
    TeaHawkBlasterTower = 1010,
    TeaBlasstyChargeHit = 1011,
    TeaLimitCutEnd = 1012,
    TeaSpawnShanoa = 1020,
    TeaShowShanoaGuidanceMarkers = 1021,
    TeaMoveShanoa = 1022,
    TeaFireTornadoAttackShanoa = 1023,
    TeaShowShanoa = 1026,
    TeaHideShanoa = 1027,
    TeaUpdateNisiStatus = 1028,
    TeaNisiTower = 1029,
    TeaSuperJumpEnumeration = 1050,
    TeaApocalypticRaySpreads = 1051,
    TeaJWaveSpread = 1052,
    TeaWormholeSuperJump = 1053,
    TeaSuperJumpCrystal = 1054,
    TeaScrewdriverTarget = 1060,
    TeaLightDarkTowers = 1070,
    TeaAnimalTower = 1080,
}

// To client
public enum NetworkMechanicCommand : int
{
    // TEA
    TeaShowShanoa = -1020,
    TeaShowShanoaGuidanceMarkers = -1021,
    TeaMoveShanoa = -1022,
    TeaFireTornadoAttackShanoa = -1023,
    TeaShanoaRunsAway = -1024,
    TeaShanoaAbsorbsMarker = -1025,
    TeaHideShanoa = -1027,
    TeaUpdateShanoaNisiStatus = -1028,
    TeaUpdateNisiTower = -1029,
    TeaUpdateWormholeSuperJump = -1053,
    TeaTetherSuperJumpCrystal = -1054,
    TeaUpdateScrewdriverState = -1060,
    TeaSpawnLightDarkTower = -1070,
    TeaPopLightDarkTower = -1071,
    TeaUpdateBananasState = -1080,
}
