mod ecs_container;
mod game;
mod system_messages;
mod webserver;

use crate::system_messages::MessageToEcs;
use std::sync::{Arc, Mutex, mpsc};
use tracing::info;
use tracing_subscriber::prelude::*;
use tracing_subscriber::{EnvFilter, fmt};

// The server operates on two primary systems:
// - socketioxide for the webserver logic
// - flecs_ecs for the game server logic
// The webserver handles http and websocket callback events.
// The ECS system runs an update loop on its own thread that progresses the World every tick interval.
// socketioxide SocketIo object can be cheaply cloned, so it's directly cloned and used in the ECS system.
// The ECS World can also used in the webserver through an Arc type.
// However, this is only used when retrieving data from the ECS system for an HTTP request as this does lock the World to the accessing thread.
// For most ECS operations that are triggered from a webserver event, messages are sent through a Channel.
// The ECS system can then pick up these messages every game tick to process and affect the ECS World.

#[tokio::main]
async fn main() -> Result<(), Box<dyn std::error::Error>> {
    // Log info+ by default
    // Use RUST_LOG environment variable to customize log level
    tracing_subscriber::registry()
        .with(fmt::layer())
        .with(
            EnvFilter::try_from_default_env()
                .or_else(|_| EnvFilter::try_new("info"))
                .unwrap(),
        )
        .init();

    let (tx_to_ecs, rx_from_ws) = mpsc::channel::<MessageToEcs>();

    let (layer, io) = webserver::create_layer();
    let world = ecs_container::create_world();
    // https://doc.rust-lang.org/book/ch16-03-shared-state.html#atomic-reference-counting-with-arct
    let world_mutex = Arc::new(Mutex::new(world));

    ecs_container::run_world(&world_mutex, rx_from_ws, &io);

    let name = env!("CARGO_PKG_NAME");
    let version = env!("CARGO_PKG_VERSION");
    info!("Starting {} v{}", name, version);

    // The webserver occupies the main thread
    webserver::run_webserver(layer, io, tx_to_ecs, world_mutex)
        .await
        .unwrap();

    Ok(())
}
