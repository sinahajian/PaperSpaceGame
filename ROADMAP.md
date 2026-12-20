# Roadmap

The work is split into small steps. After every step: delete what became unused, run the checks in
[RULES.md](RULES.md), update this file.

## Done

- [x] **0. New project.** This folder: Unity project settings (2D URP, white scene), the photo scanner
  copied from the old project **without** the paint page, the old demo and canvas, the live camera mode and
  OCR, test runner without Unity, compile check, meta helper, README, RULES, ROADMAP.
- [x] **1. Colors to roles.** `ColorRanges`, `DrawingColorAnalyzer`, `RoleMap`, `DrawingClassifier`.
  Every shade in a hue range is one color; blue ship, red bullet, green enemy by default.
  34 tests, including the whole chain photo -> drawings -> roles under hard shadow, soft shadow,
  warm lamp and dim light. (56 tests at that point.)

- [x] **2. Game rules, no Unity.** `GameWorld` in `SpaceGame.Core`: the ship moves in all directions inside the
  play area (diagonals not faster), fire interval, bullets fly up, enemies come down from the top with a sway and
  get faster and more frequent over `DifficultyRampSeconds`, circle collisions, score, 3 lives with a protected
  period after a hit, game over. `GameSettings` holds every number; `HitShape` turns a drawing into a hit radius;
  a seed makes the enemy pattern repeatable. 18 tests; all 74 pass; still no Unity types.

- [x] **3. Playable slice.** Assembly `SpaceGame.Unity`: `SpaceGameBootstrap` (the one component in `Game.unity`)
  sets up the white 2D camera, scans the built-in `TestSheet` (blue ship, red bullet, two green enemies, soft
  shadow) with the real photo scanner, gives each drawing its role by color (`GameItems`), then runs `GameWorld`.
  `GameView` draws it with your drawings; `PlayerInput` reads keyboard (arrows/WASD, Space, R to restart) and touch
  (relative drag to steer, hold to auto-fire); IMGUI HUD with score, lives and game over. 77 tests pass; compile check passes.
  

- [x] **4. Photo wizard.** `PhotoWizard` is the start screen: Take photo (phone camera) and Gallery buttons, a
  three-slot checklist (spaceship blue, bullet red, enemy green), the scanned photo with boxes colored by role, and a
  card for every drawing with role buttons (Ship, Bullet, Enemy, Skip), Turn and Remove. Photos add up until
  everything is found; Start unlocks then. Game over has "New photos" to come back. Portrait layout for phones,
  two columns on wide windows, big touch buttons. `ItemCollection` and `ImageRotation` hold the logic (tested).
  Portrait is now the phone orientation. The built-in test sheet is only a development button (Editor and development
  builds). 85 tests pass. **Not yet run in Unity or on a phone.**

## Play Mode checklist (start screen)

1. Press Play: title, three cards (Spaceship, Bullet, Enemy) marked "Needed", Take photo and Gallery, a grey Launch game.
2. Test-sheet button (small, Editor only): the three cards fill with your drawings and turn "Ready"; Launch game turns green.
3. Gallery / Take photo: in the Editor a file dialog opens; on a phone the camera or photo picker.
4. "Edit my drawings" opens a second screen: Ship/Bullet/Enemy/Skip change the role, Turn rotates, Remove deletes, "< Back" returns.
5. A second photo adds drawings; the old ones stay.
6. After game over, "Back to drawings" returns here with everything kept.
7. Stop Play and press Play again: "Play with my last drawings" takes the place of Launch game.

## Play Mode checklist (step 3)

1. Open `Game.unity`, press Play. "Scanning the test sheet..." appears, then a blue ship at the bottom.
2. Arrows or WASD move the ship in all directions and it stays on screen; Space fires red bullets upward.
3. Green enemies (two shapes) come down from the top; bullets destroy them and the score rises by 10.
4. An enemy touching the ship costs a life and the ship blinks. At 0 lives GAME OVER appears; R or the button restarts.
5. The background is white and nothing is pink or black (a pink sprite would mean a material problem; tell me).
6. On a phone: dragging steers, the FIRE square fires.

## Done (steps 5 and 6)

- [x] **5. Tuning and polish** (done without real photos; see "Still open"). Colors: dim light no longer turns
  a dark blue or green into black ink (`ColorRanges.HasColor`); a sweep of 12 marker colors under 6 lights, black pen and
  grey paper is tested. Sound: four sounds from your files, shortened and reduced to mono 16 kHz (`Assets/Resources/Sounds`, `GameSounds`). "Play with my
  last drawings" (`GameItemsStore`, `LastDrawings`): the drawings are saved on the device only. Screen is portrait.
- [x] **6. Final tidy.** Deleted: the scan outline picture and per-drawing preview pictures that the game never showed
  (`ScanOutlineTexture`, `PaperScanSession.Outline/DrawingPreviews/Candidates/RemoveShadows/CorrectPerspective`),
  `ImageFilters.BoxBlur`. README and this file rewritten. 95 tests pass.

## Play Mode checklist (step 5)

1. Play a game: a short sound on every shot, a pop when an enemy dies, a thud when the ship is hit, three falling notes at game over.
2. Press Launch game once. Stop Play, press Play again: "Play with my last drawings" is shown and starts the game at once.
3. Take or add a photo: the button goes away once all three slots are filled.

## Still open (needs you)

- Your own photos on a phone: marker colors, shadow and lamp light. Send what looks wrong; the ranges are one table.
- Game numbers (ship speed, enemy speed, spawn rate in `GameSettings`) are untested by hand; change them after playing.
- App icon: set in Player Settings > Icon (pick your own drawing). The name is "Paper Space Game".
- Unity packages `com.unity.ide.rider` and `com.unity.ide.visualstudio` are kept; they only help your code editor.

## Open decisions

| Question | Default used now |
|---|---|
| Enemy color (blue was written for both spaceship and enemy) | **Green, confirmed by you** |
| Vertical shooter with a fixed ship direction? | Yes |
| Phone portrait first, or desktop too? | Phone portrait first; the Editor uses the keyboard |
| Several drawings of one color in the photos | Largest ship and bullet; every enemy becomes a type |
| Webcam snapshot for desktop builds (the old project had live camera code) | Not included; add only if wanted |

## Not in this project (left behind on purpose)

Paint page, the old demo and studio canvas, PNG export of placed objects, live camera scanning, OCR and
its models. They stay available in the git history of the old project.
