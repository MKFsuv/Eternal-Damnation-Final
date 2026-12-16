# ETERNAL DAMNATION (W14 vertical slice)

A first-person horde shooter. You are a horned knight in a ruined industrial city.
Swarm Drones, Hunter-Killers, Glitchers and Mech Tanks come at you without end.
**Survive the machine horde for 2:00 to win.** If your HP reaches 0, you lose. Both end on a result screen with a restart.

## Run it

You need the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0). Nothing else: MonoGame comes from NuGet on the first build.

```
git clone <repo-url>
cd "Eternal Damnation Final"
dotnet run
```

Tested on Windows 11. macOS and Linux should work (MonoGame DesktopGL, no Windows-only APIs) but are **not verified**.

### Controls

| Action | Keyboard + mouse | Controller |
|---|---|---|
| Start / confirm | Space, Enter or left click | A / Start |
| Move / look | WASD / mouse | Left stick / right stick |
| Attack | Left mouse | Right trigger |
| Jump / dash | Space / Shift | A / B |
| Pick weapon | 1–9, mouse wheel | D-pad left/right |
| Explosives bank | Q | Y |
| Pause | Esc or P | Start |
| Quit (paused) | Q | Back |
| Restart (paused or on a result screen) | R | Y |
| Fullscreen / perf overlay | F11 / F3 | |

## Tests (the test that can fail)

```
cd Tests
dotnet test
```

Three tests in `Tests/FlowFieldTests.cs` drive the real `FlowField` over small hand-made maps, with no graphics card:

- `CliffBlocksDrones`: drones can't climb a 4.5 m cliff to reach the player.
- `RampLetsDronesClimb`: a ramp does let them up.
- `DronesWalkAroundAWallToThePlayer`: they path around a wall.

**Showing it fail:** in `Core/Tuning.cs` change `FlowMaxRise` from `1.6f` to `10f` and run `dotnet test` again.
`CliffBlocksDrones` goes red, because drones can now climb the cliff. Set it back to `1.6f` and it passes again.

## Starting point

**My own game.** This slice is built from my own ETERNAL DAMNATION game briefing, not the class game.
<!-- TODO: add the link to the game briefing here -->
Game briefing: *(link to be added)*

## The system built with the coding agent

**Swarm Drone pathing:** `Gameplay/FlowField.cs` plus the drone steering in `Gameplay/Drones.cs`.
One breadth-first flow field toward the player is shared by every enemy, so hundreds of drones path through
ramps, stairs and ledges without slowing the game down.

**Agent type: goal-based.** Each drone acts to reach a goal (the player) by following the path the flow field plans toward it, instead of just reacting to what's in front of it.

## AI-made images (in the game)

All 10 AI images are in `Assets_generated/`, rejected ones included. Five crops from them are used in the game, in `Assets/ui/`:

| File | From | Used for |
|---|---|---|
| `title_logo.png` | Output 06 | Title screen logo |
| `title_scene.png` | Output 06 | Title screen background |
| `death_landscape.png` | Output 10 | "YOU DIED" background |
| `hp_medkit.png` | Output 10 | HP icon in the HUD |
| `pause_landscape.png` | Output 09 | Pause and "YOU SURVIVED" background |

Prompts, iterations and decisions are in the image log.

## Placeholders (declared)

- **3D models:** every character, enemy, weapon and building is built in code from simple shapes (low-poly, procedural). No AI-made or modelled 3D assets.
- **World textures:** generated in code (`Render/Textures.cs`), not AI images.
- **Image style:** the 5 AI images are painted concept art. The 3D world is low-poly, so the menus and the game don't fully match.
- **Title-screen soldier:** the title background (from Output 06) shows an older red-headband soldier, not the current horned knight.
- **Sound:** all effects are synthesized in code (`Audio/Sfx.cs`). The music sketch `docs/music/forge-of-the-machine-hell.strudel.js` is **not** in the game.
- **Menus:** only a title screen, pause, and the two result screens. No options, no save, no high scores.
- **Animation:** procedural bobbing and swinging only, no keyframed animation.
- **Balance:** not tuned. Melee and the fireball are very strong against drones.
- **One level only:** the slice is one endless arena with a 2:00 goal. No extra levels.
- **2-player:** planned in the briefing, not in this slice.

## Dev harness

`dotnet run -- --bot --shots <dir> --secs N` plays the game by itself, saves screenshots and prints frame timings.
`--show title|won|dead|paused` switches to that screen after 2 s, to check menu layout.

## Files

See [AGENTS.md](AGENTS.md) for the file layout and the rules for the coding agent.
