# Rules

Three parts: the game rules, how to draw, and how we work on the code.

## 1. Game rules

### Decided

| Topic | Rule |
|---|---|
| Items | A **blue** drawing is the **spaceship**. A **red** drawing is the spaceship's **bullet** (projectile). |
| Colors | Every shade in a color's hue range counts as that color (table in [README.md](README.md)). |
| Start | The player takes photos until every needed item exists. The number of photos depends on that. |
| Ship | Moves in all directions and can fire. |
| Enemy | A **green** drawing is an enemy. |
| Look | 2D game, **white background**. Sprites are the cut-out drawings with their own shape and colors. |

### To confirm (defaults are used until you decide)

| Topic | Default | Note |
|---|---|---|
| Direction | Vertical shooter: enemies come from the top, bullets fly up, the ship does not turn | "Moves in all directions" is read as free movement inside the screen. |
| Same color twice | The largest ship and bullet are used. Every enemy-colored drawing becomes an enemy type. | Gives variety without extra work. |
| Lives, score | 3 lives, +10 per enemy, game over at 0 lives, then restart or scan again | Numbers are tuned in play tests. |
| Controls | Keyboard: arrows or WASD to move, Space to fire. Phone: relative drag anywhere to move, automatic fire while held | Gamepad later, if wanted. |
| Screen | Phone in portrait first; the play area follows the screen size | |

### The start (photo phase)

1. A checklist shows three slots: spaceship, bullet, enemy.
2. The player takes a photo (phone camera or gallery; a file in the Unity Editor).
3. The photo is scanned. Every drawing that gets a role fills its slot, with a thumbnail and a check mark.
   Drawings without a role are listed as "not used" so the player knows why.
4. The player can remove an item, reassign it by hand, or rotate it, and take more photos.
5. When all three slots are filled the **Start** button unlocks.

## 2. How to draw

See the tips in [README.md](README.md). In short: white paper, clear marker colors, filled shapes, drawings
apart from each other and from the edge, whole page in the photo, fronts pointing up.

## 3. Rules for working on the code

1. **Delete what becomes unused, after every change.** Search for leftover references, then delete the
   dead script, asset, its `.meta`, its tests and its lines in the docs. Check with
   `python3 Tools/make-meta.py --check` and the commands below. Say what was deleted when you report.
   Delete only what is verified unused. Never keep code "for later"; git history keeps it.
2. **Game logic has no Unity types.** `SpaceGame.Core` is built with `noEngineReferences`, so it can be
   tested outside Unity. The Unity layer only draws sprites, reads input and shows the HUD.
3. **Tests go with the change.** A change is done when these pass:
   ```sh
   dotnet run --project Tools/RunTests -c Release
   python3 Tools/check-compile.py
   python3 Tools/make-meta.py --check
   ```
   Play Mode and device behavior cannot be run from the command line: list what the player should check.
4. **Colors have one source of truth**: `ColorRanges.cs`. Keep the README table and the tests in step with it.
5. **Build the Unity layer from code.** One scene, no hand-made prefabs, no binary assets that cannot be
   reviewed. Every new file under `Assets/` or `Packages/` gets a `.meta` (`python3 Tools/make-meta.py <path>`).
6. **Domain reload is switched off** in this project (fast Play Mode). Static fields keep their values
   between Play sessions, so reset them in a `[RuntimeInitializeOnLoadMethod]` method or avoid statics.
7. **Photos stay on the device.** No network calls, no uploads, no analytics.
8. **Native code**: do not edit `papertoworld.cpp` without rebuilding every shipped binary
   (macOS dylib, Android arm64 and armv7). The library still exports a few functions the game does not
   call; they stay until all binaries can be rebuilt together.
9. **Git**: do not commit, push or tag unless asked. `Library/`, `Temp/`, `Logs/`, `UserSettings/` and
   generated `.csproj` files are never committed.
10. **Platform**: Unity 6000.6.7f1, C# 9, new Input System only, URP 2D renderer, IMGUI for menus and HUD
    until there is a reason to change.
