# Paper Space Game

A 2D space shooter that you draw yourself. Draw a spaceship, bullets and enemies on white paper with
colored markers, take photos of the paper, and the game turns your drawings into the game.

> **Status:** the game is complete and playable: photo wizard, game rules, sounds, keyboard and touch controls, and
> "play with my last drawings", with 99 passing tests. Only tests with your own photos on a phone are still open. See [ROADMAP.md](ROADMAP.md).

## How it works

1. **Draw** on white paper with markers: a blue spaceship, red bullets and enemies.
2. **Take photos** at the start. The game keeps asking for photos until every needed item is found.
   One photo can hold all drawings, or you can use several photos, so the number of photos varies.
3. **Play.** Your ship flies in all directions and fires your red bullets at your enemies.
   The game is 2D and the background is white, like the paper. Sounds are in `Assets/Resources/Sounds` (shortened, mono, 16 kHz; credits below).
   The last drawings are kept on the device, so next time "Play with my last drawings" skips the photos.

## Color rules

The game looks at the **color range** of each drawing, not at one exact color: every shade of blue
(light blue, sky blue, royal blue, navy, indigo, cyan-blue) counts as blue, every shade of red counts
as red, and so on. Hue is the angle on the color wheel (0-360 degrees).

| Color | Hue range | Role in the game | Shades that count |
|---|---|---|---|
| **Blue** | 165-270 | **Spaceship** | sky blue, light blue, royal blue, navy, indigo, cyan-blue |
| **Red** | 338-18 (wraps around 0) | **Bullet** | red, light red, dark red, maroon, crimson |
| **Green** | 70-165 | **Enemy** | lime, pale green, forest green, dark green |
| Orange | 18-45 | no role | |
| Yellow | 45-70 | no role | |
| Purple | 270-300 | no role | |
| Pink | 300-338 | no role | |
| Black | no color, dark | no role | black pen, pencil |

- Black outlines do not matter: a blue drawing with a black outline is still blue.
- A drawing with two colors goes by the color that covers most of it, if that color is at least 60% of
  its colored ink. Otherwise it gets no role.
- White, grey and very pale tints are not colors. In dim light a darker pixel still counts as colored when its color
  is strong for its brightness (see `HasColor` in [ColorRanges.cs](Assets/SpaceGame/Core/ColorRanges.cs)).
- The ranges live in one file, [ColorRanges.cs](Assets/SpaceGame/Core/ColorRanges.cs). Change the table
  there and here together.

**Enemy color:** green (confirmed). It is one line in [RoleMap.cs](Assets/SpaceGame/Core/RoleMap.cs).

## Open the project

1. Install **Unity 6000.6.7f1** with Unity Hub (add Android and/or iOS build support for phones).
2. Move this folder anywhere you like. Keep it whole. Nothing in it uses absolute paths.
3. In Unity Hub choose **Add > Add project from disk** and select this folder. The first open imports
   everything and takes a few minutes (the `Library` folder is created then).
4. Open `Assets/Scenes/Game.unity` and press Play. The photo wizard opens: take or pick photos of your drawings (or use the
   test-sheet button), press Launch game. Arrows or WASD move, Space or the left mouse button fires, R or Enter restarts. On a phone, drag to steer and hold
   FIRE. The checklists are in [ROADMAP.md](ROADMAP.md).
5. Run the tests: **Window > General > Test Runner > EditMode > Run All**.

## Check without Unity (macOS)

```sh
dotnet run --project Tools/RunTests -c Release     # all 99 tests, native and managed code (needs the .NET 10 SDK)
python3 Tools/check-compile.py                     # compiles every assembly the way Unity does (needs Mono)
python3 Tools/make-meta.py --check                 # every file has its .meta, none is left over
```

Try your own photos (prints the color and role of every drawing, pictures go to `./out`):

```sh
cd Packages/com.university.paper-to-world/Tools~/PhotoBenchmark
dotnet run -c Release -- photo ~/Desktop/my-sheet.jpg
```

## Drawing tips

- White paper, even light, no glare. Soft shadows are fine; avoid very dark shadows across a drawing.
- Use markers or felt-tip pens with clear colors. Fill the shapes; pale pastel colors can be missed.
- Keep drawings apart (about 1 cm gap) and away from the paper edge. Show the whole page in the photo.
- Draw the spaceship and the enemies with their front at the top of the page, and the bullet pointing up.

## Project layout

```
Assets/
  Scenes/Game.unity           white 2D scene: camera, global 2D light, the game component
  Settings/                   URP 2D renderer settings
  SpaceGame/
    Core/                     colors -> roles and the game rules (GameWorld); no Unity types, fully tested
    Unity/                    the Unity screens: photo wizard, camera, sprites, input, HUD (built from code)
    Tests/Editor/             tests for the above and the whole photo-to-role chain
Packages/
  manifest.json               Unity packages
  com.university.paper-to-world/   the photo scanner (own README, tests, native library, tools)
ProjectSettings/              Unity settings (2D URP, new Input System, Android and iOS)
Tools/                        RunTests (tests without Unity), check-compile.py, make-meta.py, stubs/ (for the compile check)
README.md  RULES.md  ROADMAP.md  CLAUDE.md
```

## Documents

- [RULES.md](RULES.md): the game rules, how to draw, and the rules for working on the code.
- [ROADMAP.md](ROADMAP.md): what is done, what comes next, open decisions.
- [Photo scanner README](Packages/com.university.paper-to-world/README.md) and
  [its validation results](Packages/com.university.paper-to-world/VALIDATION.md).
- [CLAUDE.md](CLAUDE.md): short instructions for Claude Code sessions in this folder.

## Interface and combat polish

The photo screen uses a scrollable setup and review area with a launch button fixed at the bottom.
It respects phone safe areas, shows larger drawing cards with role and rotation controls, and uses
side-by-side panels on wide screens. Saved drawings and the development sample remain available.

Combat fires every 0.16 seconds with faster projectiles, muzzle flashes, light recoil, ship banking,
and pooled ink particles on hits. Bullet collision checks cover the full path between updates and
resolve the first enemy along that path. Touch controls use relative one-finger dragging with automatic fire while held. Lifting stops movement
and firing; touching again anchors the next drag without teleporting the ship. The HUD shows a dark
score card and segmented hull health, with a critical warning on the last life.

Play Mode checks: try a sample sheet and your own photo, scroll through several drawings, change a
role, rotate and remove a drawing, then launch. Check portrait and landscape layouts. Hold Space or
click to fire, hit enemies, take damage, and restart. On a phone, drag and fire with one finger and
check the screen cutout and home indicator margins.

## Sound credits

Sounds from freesound.org, shortened and reduced in quality: hit_002 by leviclaassen (ship hit), enemy-destroyed by
plasterbrain, long laser shooting sound by andrey51 (shot), 8-bit game over tune by evretro. Check each license before
you publish the game.
# PaperSpaceGame
