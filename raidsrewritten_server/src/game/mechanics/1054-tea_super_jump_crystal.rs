use crate::{
    game::{
        components::*,
        condition::{self, apply_condition},
        utils::*,
    },
    webserver::{message::*, network_mechanic::NetworkMechanicCommand},
};
use flecs_ecs::prelude::*;
use nalgebra::Vector2;
use std::collections::HashMap;
use tracing::info;
use uuid::Uuid;

#[derive(Component, Debug)]
pub struct SuperJumpCrystal {
    time_to_attack: f32,
    break_delay: f32,
    effect_delay: f32,
    tether_length: f32,
    tether_height: f32,
    cone_length: f32,
    cone_degrees: f32,
    stun_duration: f32,
    crystal_vfx: String,
    cone_vfx: String,
    break_vfx: String,
    break_sfx: String,
    tethered_players: Vec<Entity>,
    cone_hits: HashMap<Entity, u8>,
    phase: Phase,
}

#[derive(Debug)]
enum Phase {
    Spawn,
    Tethered,
    Break,
    Attack,
}

pub fn create_mechanic(entity: EntityView<'_>) -> EntityView<'_> {
    entity.set(SuperJumpCrystal {
        time_to_attack: 20.0,
        break_delay: 0.2,
        effect_delay: 0.2,
        tether_length: 5.0,
        tether_height: 1.0,
        cone_length: 60.0,
        cone_degrees: 22.5,
        stun_duration: 10.0,
        // The earth crystal from DMU P3
        crystal_vfx: "bg/ex2/05_zon_z3/common/vfx/eff/b3795sol01_y1.avfx".to_string(),
        cone_vfx: "vfx/monster/gimmick3/eff/n4ff_b0_g04_c0x.avfx".to_string(),
        // Breaking a tether in TOP
        break_vfx: "vfx/monster/gimmick2/eff/z3of_b0_g15c0c.avfx".to_string(),
        break_sfx: "sound/vfx/monster6/SE_Vfx_Monster_OIIIBossF_Enbug_c.scd".to_string(),
        tethered_players: Vec::new(),
        cone_hits: HashMap::new(),
        phase: Phase::Spawn,
    })
}

pub fn create_systems(world: &World) {
    world
        .system::<(
            &Mechanic,
            &mut SuperJumpCrystal,
            &Position,
            &Party,
            Option<&ExtraMechanicData>,
        )>()
        .each_iter(
            |it, index, (mechanic, crystal, position, party, extra_data)| {
                let entity = it.entity(index);
                let world = &it.world();

                match crystal.phase {
                    Phase::Spawn => {
                        let vfx_id = Uuid::new_v4().as_u128();
                        entity.set(Vfx { id: vfx_id });

                        let hit_players: Vec<u64> = extra_data
                            .map(|d| {
                                d.value
                                    .split(',')
                                    .filter_map(|s| s.parse().ok())
                                    .collect()
                            })
                            .unwrap_or_default();
                        spawn_crystal(world, &party.id, crystal, position, vfx_id, &hit_players);
                        crystal.phase = Phase::Tethered;
                    }

                    Phase::Tethered => {
                        crystal.time_to_attack -= it.delta_time();
                        let broken = broken_tethers(world, crystal, position);
                        if crystal.time_to_attack > 0.0 && broken.is_empty() {
                            return;
                        }

                        entity.remove(Vfx::id());
                        if !broken.is_empty() {
                            play_break(world, &party.id, crystal, position, broken);
                        }
                        crystal.phase = Phase::Break;
                    }

                    Phase::Break => {
                        crystal.break_delay -= it.delta_time();
                        if crystal.break_delay > 0.0 {
                            return;
                        }

                        attack(world, &party.id, crystal, position);
                        crystal.phase = Phase::Attack;
                    }

                    Phase::Attack => {
                        crystal.effect_delay -= it.delta_time();
                        if crystal.effect_delay > 0.0 {
                            return;
                        }

                        for (player, &hits) in &crystal.cone_hits {
                            if hits > 1
                                && let Some(player) = get_entity_view(player, world)
                            {
                                apply_condition(
                                    &player,
                                    condition::Condition::Stun as u128,
                                    condition::Condition::Stun,
                                    crystal.stun_duration,
                                    false,
                                );
                            }
                        }

                        info!(
                            mechanic.request_id,
                            mechanic.mechanic_id, party.id, "Completing Mechanic"
                        );
                        entity.remove(SuperJumpCrystal::id());
                    }
                }
            },
        );
}

fn spawn_crystal(
    world: &WorldRef,
    party_id: &String,
    crystal: &mut SuperJumpCrystal,
    position: &Position,
    vfx_id: u128,
    hit_players: &[u64],
) {
    let Some(pc) = find_party_container(world, party_id) else {
        return;
    };

    // The crystal and the tethers share an ID so they all go away together
    let mut tether_data = vfx_id.to_string();
    pc.each_child(|c| {
        c.try_get::<(&Player, &State)>(|(pl, s)| {
            if s.is_alive && hit_players.contains(&pl.content_id) {
                crystal.tethered_players.push(c.id());
                tether_data.push_str(&format!(",{}", pl.content_id));
            }
        });
    });

    let io = get_socket_io(world);
    pc.each_child(|c| {
        c.try_get::<(&Socket, &Player)>(|(s, _)| {
            send_play_static_vfx(
                io.clone(),
                s.id,
                PlayStaticVfxPayload {
                    id: vfx_id,
                    vfx_path: crystal.crystal_vfx.clone(),
                    world_position_x: position.x,
                    world_position_y: position.y,
                    world_position_z: position.z,
                    ..Default::default()
                },
            );
            send_run_mechanic_command(
                io.clone(),
                s.id,
                RunMechanicCommandPayload {
                    mechanic_command_id: NetworkMechanicCommand::TeaTetherSuperJumpCrystal as i32,
                    world_position_x: Some(position.x),
                    world_position_y: Some(position.y + crystal.tether_height),
                    world_position_z: Some(position.z),
                    rotation: None,
                    extra_data: Some(tether_data.clone()),
                },
            );
        });
    });
}

fn broken_tethers(world: &WorldRef, crystal: &SuperJumpCrystal, position: &Position) -> Vec<u64> {
    let crystal_position = Vector2::new(position.x, position.z);
    let mut broken = Vec::new();
    for player in &crystal.tethered_players {
        if let Some(player) = get_entity_view(player, world) {
            player.try_get::<(&Player, &Position)>(|(pl, p)| {
                if Vector2::new(p.x, p.z).metric_distance(&crystal_position)
                    > crystal.tether_length
                {
                    broken.push(pl.content_id);
                }
            });
        }
    }
    broken
}

fn play_break(
    world: &WorldRef,
    party_id: &String,
    crystal: &SuperJumpCrystal,
    position: &Position,
    broken: Vec<u64>,
) {
    let Some(pc) = find_party_container(world, party_id) else {
        return;
    };

    let io = get_socket_io(world);
    pc.each_child(|c| {
        c.try_get::<(&Socket, &Player)>(|(s, _)| {
            send_play_actor_vfx_on_position(
                io.clone(),
                s.id,
                PlayActorVfxOnPositionPayload {
                    vfx_path: crystal.break_vfx.clone(),
                    world_position_x: position.x,
                    world_position_y: position.y + crystal.tether_height,
                    world_position_z: position.z,
                    rotation: 0.0,
                },
            );
            send_play_actor_vfx_on_target(
                io.clone(),
                s.id,
                PlayActorVfxOnTargetPayload {
                    vfx_path: crystal.break_vfx.clone(),
                    content_id_targets: broken.clone(),
                    custom_id_targets: Vec::new(),
                },
            );
            send_play_sfx(
                io.clone(),
                s.id,
                PlaySfxPayload {
                    sfx_path: crystal.break_sfx.clone(),
                    sfx_index: 0,
                },
            );
        });
    });
}

fn attack(
    world: &WorldRef,
    party_id: &String,
    crystal: &mut SuperJumpCrystal,
    position: &Position,
) {
    let Some(pc) = find_party_container(world, party_id) else {
        return;
    };

    let crystal_position = Vector2::new(position.x, position.z);
    let mut players: Vec<(Entity, Vector2<f32>)> = Vec::new();
    pc.each_child(|c| {
        c.try_get::<(&Player, &Position, &State)>(|(_, p, s)| {
            if s.is_alive {
                players.push((c.id(), Vector2::new(p.x, p.z) - crystal_position));
            }
        });
    });

    let max_angle = (crystal.cone_degrees / 2.0).to_radians();
    for (_, direction) in &players {
        for (player, offset) in &players {
            // The angle is 0 for someone standing right on the crystal, so every cone hits them
            if offset.norm() <= crystal.cone_length && offset.angle(direction) <= max_angle {
                add_affect(&mut crystal.cone_hits, player, 1);
            }
        }
    }

    let io = get_socket_io(world);
    pc.each_child(|c| {
        c.try_get::<(&Socket, &Player)>(|(s, _)| {
            for (_, direction) in &players {
                send_play_actor_vfx_on_position(
                    io.clone(),
                    s.id,
                    PlayActorVfxOnPositionPayload {
                        vfx_path: crystal.cone_vfx.clone(),
                        world_position_x: position.x,
                        world_position_y: position.y,
                        world_position_z: position.z,
                        rotation: vector_to_rotation(direction.x, direction.y),
                    },
                );
            }
        });
    });
}
