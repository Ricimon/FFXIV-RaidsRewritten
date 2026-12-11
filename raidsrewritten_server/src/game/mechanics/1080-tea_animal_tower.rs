use crate::{
    game::{
        components::*,
        condition::{self, apply_condition},
        utils::*,
    },
    webserver::{message::*, network_mechanic::NetworkMechanicCommand},
};
use distances::vectors::euclidean;
use flecs_ecs::prelude::*;
use std::collections::HashMap;
use tracing::info;
use uuid::Uuid;

#[derive(Component, Debug)]
pub struct AnimalTower {
    time_to_snapshot: f32,
    attack_delay: f32,
    effect_delay: f32,
    failure_attack_delay: f32,
    failure_effect_delay: f32,
    radius: f32,
    tower_vfx: String,
    attack_vfx: String,
    failure_attack_vfx: String,
    phase: Phase,
    animal: Animal,
}

#[derive(Debug)]
enum Phase {
    Start,
    Omen,
    Snapshot,
    Attack,
    Failure,
    FailureAttack,
    Gorilla, // special state for gorilla
}

#[derive(Debug, PartialEq, Eq)]
enum Animal {
    None,
    Gorilla,
    Bird,
    Shanoa,
}

const REGULAR_TOWER_VFX: &str = "vfx/omen/eff/general_trap_o2x.avfx";
const SHANOA_TOWER_VFX: &str = "vfx/omen/eff/hori_3trap_o1v.avfx";
const REGULAR_TOWER_ATTACK_VFX: &str = "vfx/monster/gimmick2/eff/d2ac2_b4_g01c0c.avfx";
const SHANOA_TOWER_ATTACK_VFX: &str = "vfx/monster/gimmick5/eff/x6fd_b_gim14_c0v.avfx";
const SHANOA_TOWER_ATTACK_SFX: &str = "sound/vfx/monster9/SE_Vfx_Monster_m0933_gim14.scd";
const REGULAR_TOWER_FAILURE_VFX: &str = "vfx/monster/d1025/eff/d1025_sp12_bunsan_zentai_t0s.avfx";
const SHANOA_TOWER_FAILURE_VFX: &str = "vfx/monster/gimmick5/eff/x6fd_b_gim15_c0v.avfx";
const SHANOA_TOWER_FAILURE_SFX: &str = "sound/vfx/monster9/SE_Vfx_Monster_m0933_gim15.scd";
const BANANAS_FAILURE_VFX: &str = "vfx/monster/m0785/eff/m0785_sp010_c0v.avfx";
const BANANAS_FAILURE_SFX: &str = "sound/vfx/monster8/SE_Vfx_Monster_m0785_sp10.scd";

pub fn create_mechanic(entity: EntityView<'_>) -> EntityView<'_> {
    entity.set(AnimalTower {
        time_to_snapshot: 5.0,
        attack_delay: 0.2,
        effect_delay: 0.2,
        failure_attack_delay: 1.0,
        failure_effect_delay: 0.1,
        radius: 3.0,
        tower_vfx: String::new(),
        attack_vfx: String::new(),
        failure_attack_vfx: String::new(),
        phase: Phase::Start,
        animal: Animal::None,
    })
}

pub fn create_systems(world: &World) {
    world
        .system::<(
            &Mechanic,
            &mut AnimalTower,
            &Position,
            &Rotation,
            &ExtraMechanicData,
            &Party,
        )>()
        .each_iter(
            |it, index, (mechanic, tower, position, rotation, extra_data, party)| {
                let entity = it.entity(index);
                let world = &it.world();

                match tower.phase {
                    Phase::Start => 'start: {
                        let extra_data: Vec<&str> = extra_data.value.split(',').collect();
                        if !extra_data.is_empty()
                            && let Ok(animal_type) = extra_data[0].parse::<u8>()
                        {
                            // 0 = None
                            // 1 = Gorilla
                            // 2 = Bird
                            // 3 = Shanoa

                            match animal_type {
                                0 => {
                                    tower.animal = Animal::None;
                                    tower.tower_vfx = REGULAR_TOWER_VFX.to_string();
                                    tower.attack_vfx = REGULAR_TOWER_ATTACK_VFX.to_string();
                                    tower.failure_attack_vfx =
                                        REGULAR_TOWER_FAILURE_VFX.to_string();
                                }
                                1 => {
                                    tower.animal = Animal::Gorilla;
                                    // Special Gorilla stuff...
                                    tower.phase = Phase::Gorilla;
                                    tower.failure_attack_vfx = BANANAS_FAILURE_VFX.to_string();
                                    return;
                                }
                                2 => {
                                    tower.animal = Animal::Bird;
                                    tower.tower_vfx = REGULAR_TOWER_VFX.to_string();
                                    tower.attack_vfx = REGULAR_TOWER_ATTACK_VFX.to_string();
                                    tower.failure_attack_vfx =
                                        REGULAR_TOWER_FAILURE_VFX.to_string();
                                }
                                3 => {
                                    tower.animal = Animal::Shanoa;
                                    tower.tower_vfx = SHANOA_TOWER_VFX.to_string();
                                    tower.attack_vfx = SHANOA_TOWER_ATTACK_VFX.to_string();
                                    tower.failure_attack_vfx = SHANOA_TOWER_FAILURE_VFX.to_string();
                                }
                                _ => {
                                    break 'start;
                                }
                            }

                            tower.phase = Phase::Omen;
                            return;
                        }
                    }

                    Phase::Omen => {
                        // Send all players the tower vfx
                        if !entity.has(Vfx::id()) {
                            let vfx_id = Uuid::new_v4().as_u128();
                            entity.set(Vfx { id: vfx_id });

                            if let Some(pc) = find_party_container(world, &party.id) {
                                let io = get_socket_io(world);
                                pc.each_child(|c| {
                                    c.try_get::<(&Socket, &Player)>(|(s, _)| {
                                        send_play_static_vfx(
                                            io.clone(),
                                            s.id,
                                            PlayStaticVfxPayload {
                                                id: vfx_id,
                                                vfx_path: tower.tower_vfx.clone(),
                                                is_omen: true,
                                                world_position_x: position.x,
                                                world_position_y: position.y,
                                                world_position_z: position.z,
                                                rotation: rotation.value,
                                                scale_x: Some(tower.radius),
                                                scale_y: Some(
                                                    tower.radius
                                                        * if tower.animal == Animal::Shanoa {
                                                            2.0
                                                        } else {
                                                            1.0
                                                        },
                                                ),
                                                scale_z: Some(tower.radius),
                                            },
                                        );
                                    });
                                });
                            }
                        }

                        tower.time_to_snapshot -= it.delta_time();
                        if tower.time_to_snapshot > 0.0 {
                            return;
                        }

                        // Snapshot
                        entity.remove(Vfx::id());

                        let mut affects: HashMap<Entity, u8> = HashMap::new();

                        let mut only_affect: Option<Vec<u64>> = None;
                        if tower.animal == Animal::Shanoa {
                            only_affect = Some(Vec::new());
                            for (i, value) in extra_data.value.split(',').enumerate() {
                                if i != 0
                                    && let Ok(content_id) = value.parse::<u64>()
                                    && let Some(ref mut only_affect) = only_affect
                                {
                                    only_affect.push(content_id);
                                }
                            }
                        }

                        if let Some(pc) = find_party_container(world, &party.id) {
                            pc.each_child(|c1| {
                                c1.try_get::<(&Player, &Position, &State)>(|(pl, p, s)| {
                                    if !s.is_alive {
                                        return;
                                    }

                                    if let Some(only_affect) = &only_affect
                                        && !only_affect.contains(&pl.content_id)
                                    {
                                        return;
                                    }

                                    let p1 = [position.x, position.z];
                                    let p2 = [p.x, p.z];
                                    let distance: f32 = euclidean(&p1, &p2);

                                    if distance <= tower.radius {
                                        let mut has_vuln = false;
                                        c1.each_child(|c2| {
                                            c2.try_get::<&Condition>(|condition| {
                                                if condition.condition
                                                    == condition::Condition::FireResistanceDown
                                                {
                                                    has_vuln = true;
                                                }
                                            });
                                        });
                                        add_affect(&mut affects, &c1, if has_vuln { 2 } else { 1 });
                                    }
                                });
                            });
                        }

                        entity.set(Affects {
                            player_entities: affects,
                        });

                        tower.phase = Phase::Snapshot;
                        return;
                    }

                    Phase::Snapshot => {
                        tower.attack_delay -= it.delta_time();
                        if tower.attack_delay > 0.0 {
                            return;
                        }

                        if let Some(pc) = find_party_container(world, &party.id) {
                            let io = get_socket_io(world);
                            pc.each_child(|c| {
                                c.try_get::<&Socket>(|s| {
                                    // Play attack vfx
                                    send_play_actor_vfx_on_position(
                                        io.clone(),
                                        s.id,
                                        PlayActorVfxOnPositionPayload {
                                            vfx_path: tower.attack_vfx.clone(),
                                            world_position_x: position.x,
                                            world_position_y: position.y,
                                            world_position_z: position.z,
                                            rotation: rotation.value,
                                        },
                                    );

                                    if tower.animal == Animal::Shanoa {
                                        send_play_sfx(
                                            io.clone(),
                                            s.id,
                                            PlaySfxPayload {
                                                sfx_path: SHANOA_TOWER_ATTACK_SFX.to_string(),
                                                sfx_index: 0,
                                            },
                                        );
                                    }
                                });
                            });
                        }

                        tower.phase = Phase::Attack;
                        return;
                    }

                    Phase::Attack => {
                        tower.effect_delay -= it.delta_time();
                        if tower.effect_delay > 0.0 {
                            return;
                        }

                        let mut affect_count = 0;
                        entity.try_get::<&Affects>(|a| {
                            affect_count = a.player_entities.len();
                            for (e, &count) in &a.player_entities {
                                let player = e.entity_view(world);
                                apply_condition(
                                    &player,
                                    condition::Condition::FireResistanceDown as u128,
                                    condition::Condition::FireResistanceDown,
                                    5.0,
                                    false,
                                );
                                if count > 1 {
                                    apply_condition(
                                        &player,
                                        condition::Condition::Stun as u128,
                                        condition::Condition::Stun,
                                        15.0,
                                        false,
                                    );
                                    apply_condition(
                                        &player,
                                        condition::Condition::DamageDown as u128,
                                        condition::Condition::DamageDown,
                                        60.0,
                                        false,
                                    );
                                }
                            }
                        });

                        let mut needed_affect_count = 2;
                        if tower.animal == Animal::Shanoa {
                            needed_affect_count = 3;
                        }
                        if affect_count < needed_affect_count {
                            tower.phase = Phase::Failure;
                            return;
                        }
                    }

                    Phase::Failure => {
                        tower.failure_attack_delay -= it.delta_time();
                        if tower.failure_attack_delay > 0.0 {
                            return;
                        }

                        if let Some(pc) = find_party_container(world, &party.id) {
                            let io = get_socket_io(world);
                            pc.each_child(|c| {
                                c.try_get::<&Socket>(|s| {
                                    // Play attack vfx
                                    send_play_actor_vfx_on_position(
                                        io.clone(),
                                        s.id,
                                        PlayActorVfxOnPositionPayload {
                                            vfx_path: tower.failure_attack_vfx.clone(),
                                            world_position_x: position.x,
                                            world_position_y: position.y,
                                            world_position_z: position.z,
                                            rotation: rotation.value,
                                        },
                                    );

                                    if tower.animal == Animal::Shanoa {
                                        send_play_sfx(
                                            io.clone(),
                                            s.id,
                                            PlaySfxPayload {
                                                sfx_path: SHANOA_TOWER_FAILURE_SFX.to_string(),
                                                sfx_index: 0,
                                            },
                                        );
                                    }
                                });
                            });
                        }

                        tower.phase = Phase::FailureAttack;
                        return;
                    }

                    Phase::FailureAttack => {
                        tower.failure_effect_delay -= it.delta_time();
                        if tower.failure_effect_delay > 0.0 {
                            return;
                        }

                        if let Some(pc) = find_party_container(world, &party.id) {
                            pc.each_child(|c| {
                                c.try_get::<(&Player, &State)>(|(_, s)| {
                                    if !s.is_alive {
                                        return;
                                    }
                                    let player = c.entity_view(world);
                                    apply_condition(
                                        &player,
                                        condition::Condition::Hysteria as u128,
                                        condition::Condition::Hysteria,
                                        15.0,
                                        false,
                                    )
                                    .entity_view(world)
                                    .set(
                                        conditions::Hysteria {
                                            redirection_interval: 5.0,
                                        },
                                    );
                                    apply_condition(
                                        &player,
                                        condition::Condition::DamageDown as u128,
                                        condition::Condition::DamageDown,
                                        60.0,
                                        false,
                                    );
                                });
                            });
                        }
                    }

                    Phase::Gorilla => {
                        tower.time_to_snapshot -= it.delta_time();
                        if tower.time_to_snapshot > 0.0 {
                            return;
                        }

                        let mut affect: u64 = 0;

                        let mut only_affect: Vec<u64> = Vec::new();
                        for (i, value) in extra_data.value.split(',').enumerate() {
                            if i != 0
                                && let Ok(content_id) = value.parse::<u64>()
                            {
                                only_affect.push(content_id);
                            }
                        }

                        if let Some(pc) = find_party_container(world, &party.id) {
                            pc.each_child(|c1| {
                                c1.try_get::<(&Player, &Position, &State)>(|(pl, p, s)| {
                                    if affect != 0 || !s.is_alive {
                                        return;
                                    }

                                    if !only_affect.contains(&pl.content_id) {
                                        return;
                                    }

                                    let p1 = [position.x, position.z];
                                    let p2 = [p.x, p.z];
                                    let distance: f32 = euclidean(&p1, &p2);

                                    if distance <= tower.radius {
                                        affect = pl.content_id;
                                    }
                                });
                            });
                        }

                        if let Some(pc) = find_party_container(world, &party.id) {
                            let io = get_socket_io(world);
                            pc.each_child(|c| {
                                if affect != 0 {
                                    // Success
                                    c.try_get::<(&Socket, &Player)>(|(s, _)| {
                                        send_run_mechanic_command(
                                            io.clone(),
                                            s.id,
                                            RunMechanicCommandPayload {
                                                mechanic_command_id:
                                                    NetworkMechanicCommand::TeaUpdateBananasState
                                                        as i32,
                                                world_position_x: Some(position.x),
                                                world_position_y: Some(position.y),
                                                world_position_z: Some(position.z),
                                                rotation: Some(rotation.value),
                                                extra_data: Some(format!("1,{affect}")),
                                            },
                                        );
                                    });
                                } else {
                                    // Failure
                                    c.try_get::<(&Socket, &Player)>(|(s, _)| {
                                        send_run_mechanic_command(
                                            io.clone(),
                                            s.id,
                                            RunMechanicCommandPayload {
                                                mechanic_command_id:
                                                    NetworkMechanicCommand::TeaUpdateBananasState
                                                        as i32,
                                                world_position_x: Some(position.x),
                                                world_position_y: Some(position.y),
                                                world_position_z: Some(position.z),
                                                rotation: Some(rotation.value),
                                                extra_data: Some(String::from("0,")),
                                            },
                                        );

                                        send_play_actor_vfx_on_position(
                                            io.clone(),
                                            s.id,
                                            PlayActorVfxOnPositionPayload {
                                                vfx_path: tower.failure_attack_vfx.clone(),
                                                world_position_x: position.x,
                                                world_position_y: position.y,
                                                world_position_z: position.z,
                                                rotation: rotation.value,
                                            },
                                        );

                                        send_play_sfx(
                                            io.clone(),
                                            s.id,
                                            PlaySfxPayload {
                                                sfx_path: BANANAS_FAILURE_SFX.to_string(),
                                                sfx_index: 0,
                                            },
                                        );
                                    });

                                    c.try_get::<(&Player, &State)>(|(_, s)| {
                                        if !s.is_alive {
                                            return;
                                        }
                                        let player = c.entity_view(world);
                                        apply_condition(
                                            &player,
                                            condition::Condition::Hysteria as u128,
                                            condition::Condition::Hysteria,
                                            15.0,
                                            false,
                                        )
                                        .entity_view(world)
                                        .set(
                                            conditions::Hysteria {
                                                redirection_interval: 5.0,
                                            },
                                        );
                                        apply_condition(
                                            &player,
                                            condition::Condition::DamageDown as u128,
                                            condition::Condition::DamageDown,
                                            60.0,
                                            false,
                                        );
                                    });
                                }
                            });
                        }
                    }
                }

                info!(
                    mechanic.request_id,
                    mechanic.mechanic_id, party.id, "Completing Mechanic"
                );
                entity.remove(AnimalTower::id());
            },
        );
}
