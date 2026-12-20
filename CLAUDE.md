# Paper Space Game: instructions for Claude

A 2D space shooter whose sprites come from photos of paper drawings. Blue drawing = spaceship,
red drawing = bullet, enemy = green (confirmed). Any shade in a color's hue range counts.
The game is 2D on a white background. Read [README.md](README.md) first; the rules and the roadmap are below.

@RULES.md
@ROADMAP.md

## Working here

- The user writes simple English. Answer in short, clear sentences, and say what you deleted.
- Unity itself cannot be run from the command line here. Check logic with the three commands in RULES.md
  and give the user a short Play Mode checklist for anything Unity-facing.
- Use absolute paths in shell commands; the shell `cd` does not persist reliably. Quote globs in zsh.
- The harness blocks `rm -rf "$VAR/..."`; write guarded targets such as `rm -rf -- "${DIR:?}/${NAME:?}"`.
- Hand-written `.unity` / `.asset` files must keep valid YAML and reference scripts by the GUID in the
  script's `.meta`. Prefer creating objects from code.
- `Tools/check-compile.py` compiles each assembly alone against only the references in its `.asmdef`, so a
  missing reference or a Unity type inside `SpaceGame.Core` fails. A new assembly that references a Unity
  package without DLLs (for example `Unity.InputSystem`) needs a small stub in `Tools/stubs/<AssemblyName>/`.
