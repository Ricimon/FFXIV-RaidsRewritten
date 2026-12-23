#[repr(i32)]
pub enum NetworkMechanicCommand {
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
