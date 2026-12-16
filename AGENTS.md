# AGENTS.md: rules for coding agents on ETERNAL DAMNATION

## The game

ETERNAL DAMNATION is a first-person horde shooter in MonoGame (C#, .NET 9, DesktopGL).
You play a horned knight in a ruined industrial city, overrun by an AI machine horde: Swarm Drones (fast, fragile, in their hundreds),
Hunter-Killers, Glitchers and armoured Mech Tanks that hold chokepoints.
You fight with one weapon at a time from two banks: melee (sword, fists, chainsaw, lawn mower), spells (fireball, lightning, void blast,
shield bubble), a rifle, and a second bank of explosives toggled with Q.

**W14 slice:** survive 2:00 (`Tuning.SurviveSeconds`) to win. HP 0 loses. Both end on a result screen with a restart.
Flow: Title → Playing ⇄ Paused → Won / Dead → Playing.

## Files

| Path | What it holds |
|---|---|
| `Game1.cs` | Game loop, game states, the `--bot` dev harness, image loading |
| `Program.cs` | Entry point |
| `Core/Tuning.cs` | Shared tuning numbers and the `IPathGrid` interface |
| `Core/InputMap.cs` | Keyboard, mouse and controller mapped to actions |
| `Core/SpatialGrid.cs` | Spatial hash for enemy separation and hits |
| `Gameplay/FlowField.cs` | **Agent-built system:** shared flow-field pathing toward the player |
| `Gameplay/Drones.cs`, `Hunters.cs`, `Glitchers.cs`, `Tanks.cs` | Enemy types |
| `Gameplay/Horde.cs`, `Spawner.cs` | Enemy updates and spawn pacing |
| `Gameplay/Player.cs`, `FirstPersonCamera.cs` | Player movement and the first-person camera |
| `Gameplay/Arsenal.cs`, `Weapon.cs`, `Projectiles.cs`, `FireZones.cs` | Weapons, explosives, projectiles, fire |
| `Gameplay/Feedback.cs` | Particles, screen shake, hit stop |
| `World/` | Chunked terrain and the ruined city generator |
| `Render/` | Renderer, procedural meshes (`Models.cs`) and textures (`Textures.cs`) |
| `UI/Hud.cs`, `UI/PixelFont.cs` | HUD, title, pause and result screens; bitmap font |
| `Audio/Sfx.cs` | Synthesized sound effects |
| `Assets/ui/` | The 5 AI-made image crops used in the game (copied next to the exe) |
| `Assets_generated/` | Every AI image, kept and rejected. Never delete from here |
| `Tests/` | xUnit tests (`FlowFieldTests.cs`) |
| `docs/` | Report, image and vibe logs |

## Rules for the agent

1. **One step at a time.** Do the step that was asked, report it, then wait for approval. Ask before adding scope or assets.
2. **Numbers in `Core/Tuning.cs`.** Any number a test or the slice rules depend on lives there, not inline.
3. **Multiply by `dt`.** All movement and timers are frame-rate independent.
4. **Models and textures are built in code.** No imported 3D models. Images come only from `Assets/ui/` (AI-made, logged in the image log).
5. **Look:** low-poly shapes with procedural textures and per-pixel lighting, dusk palette. No shadows, normal maps or custom shaders unless the owner asks.
6. **Cross-platform:** MonoGame DesktopGL only. No Windows-only APIs. It must also build on macOS.
7. **Horde size wins over graphics.** Keep 60 FPS with ~300 enemies. Avoid allocations in the frame loop (check `gc0` in the bot output).
8. **Keep the dev harness working:** `dotnet run -- --bot --shots <dir> --secs N` (plus `--show`, `--weapon`, `--still`, `--tanks`, `--clean`, `--viewer`). Use it to prove each change with screenshots and frame times.
9. **Tests must be able to fail.** A new system gets a test that drives the real code. Show it going red when one number in `Tuning` is broken.
10. **Build and test before reporting:** `dotnet build`, then `cd Tests && dotnet test`.
11. **Git:** one commit per coding prompt, so the history matches the vibe coding log. Don't commit unless the owner says so.
12. **No new NuGet packages** in the game without asking.
13. **2-player is never split-screen.**
