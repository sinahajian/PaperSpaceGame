# Validation

## 2026-12-19: new project

- `dotnet run --project Tools/RunTests -c Release`: **85 tests passed, 0 failed** outside Unity (Unity's
  `nunit.framework.dll`, shipped macOS native library loaded): 22 scanner tests (6 geometry, 16 photo detection,
  including native versus managed equality of cutouts) and 63 game-core tests (game rules, color ranges, color analysis, roles,
  and the whole chain photo -> drawings -> roles under clean light, hard shadow, soft shadow, warm lamp and dim cool
  light, with light and dark shades of each color).
- `python3 Tools/check-compile.py`: all 9 assemblies compile one by one (C# 9, only their declared references,
  Unity 6000.6.7f1 assemblies) for the Editor, Android, iOS and WebGL define sets. `SpaceGame.Core` compiles with no
  Unity reference at all.
- Not verified: Unity Play Mode, the Unity Test Runner, any phone, real photos of colored markers.

# Shadow-robust photo scanning — 2026-12-05

Photos run `PhotoPaperDetector` through `PhotoScanPipeline`. This section is the evidence from the
previous project, where it was added; its "old" columns are that project's live-camera detector, which is
**not** part of this project (see the history of the old project).

- Paper light: per-channel closing of a 3x3 median gives the paper's own color at every
  pixel with ink removed, keeping shadow edges and gradients in place. Ink is darker or
  more colored than that local paper color (noise-adaptive hysteresis), so shadows and
  warm/cool color casts cancel and drawings inside shadows are still found.
- Page: paper = neutral after white balance, down to 15% brightness, extra tolerance for
  blue-tinted shade. A strict-white fallback, grown only across soft transitions, handles
  white/gray desks. Corners = largest quadrilateral on the hull, then each side refit as a line.
- Fills versus shadows: regions split at crisp edges and strokes are compared with the
  plain paper around them (separately beyond an ink outline and across other boundaries).
  Darker areas need crisp or ink-outlined edges; dark areas at the page edge must also be
  strongly colored and on the paper. Small faint specks are dropped.
- Cutout colors are divided by the paper light (optional: "Remove shadows from photo
  colors"). Photos are analyzed at 1024 px (`photoResolution`) and rectified from that frame;
  without a paper edge the whole photo is searched.

Benchmark: `Tools~/PhotoBenchmark` renders 1200x900 photos with known ground truth
(perspective, noise, JPEG 75–85). "Old" is the previous photo flow of the old project. Corner error in px;
color error = mean absolute RGB difference of ink pixels from the true drawing color.

| Scene | Old: page / corners / drawings / recall / color | New: page / corners / drawings / recall / color |
|---|---|---|
| clean | yes / 9.2 / 3 of 3 / 0.955 / 6.0 | yes / 1.4 / 3 of 3 / 0.976 / 1.5 |
| soft phone shadow | yes / 24.1 / 3 / 0.964 / 36.2 | yes / 2.2 / 3 / 0.988 / 14.5 |
| hard blue shadow over 2 corners | **no paper** / – / 0 / 0 / – | yes / 6.0 / 4 (one split) / 0.942 / 11.8 |
| deep side shadow | yes / 311 / 2 / 0.911 / 10.5 | yes / 2.2 / 3 / 0.977 / 5.6 |
| warm light + vignette | **no paper** / – / 0 / 0 / – | yes / 2.2 / 3 / 0.990 / 4.0 |
| hand shadow over drawing | yes / 2.0 / 3 / 0.953 / 41.3 | yes / 2.2 / 3 / 0.987 / 24.7 |
| warm lamp + blue window light | **no paper** / – / 0 / 0 / – | yes / 2.2 / 3 / 0.986 / 8.0 |
| dim room, desk lamp | **no paper** / – / 0 / 0 / – | yes / 2.2 / 3 / 0.972 / 7.3 |
| pen/pencil/marker page, soft shadow | yes / 24.1 / 7 of 7 / 0.794 / 25.9 | yes / 2.2 / 7 of 7 / 0.980 / 7.0 |
| same, hard shadow | yes / 577 / 5 / 0.943 / 13.1 | yes / 2.8 / 7 / 0.991 / 2.3 |
| same, no shadow | yes / 26.1 / 7 / 0.963 / 5.7 | yes / 2.2 / 7 / 0.996 / 1.6 |
| gray table + shadow | yes / 224 / 4 (1 false) / 0.930 / 14.5 | yes / 6.3 / 3 / 0.992 / 4.3 |
| white desk | yes / 224 / 3 / 0.942 / 10.2 | yes / 2.2 / 3 / 0.994 / 3.0 |

New: zero false objects and precision ≥ 0.999 in every scene. A real photo with a
poster next to the paper: old 3 objects, 2 of them poster pieces; new 1, the real pen mark.

Timing: ~250–290 ms per photo at 1024 px on this Mac (.NET 10); phone/IL2CPP not measured.

Limits: shadow colors inside large fills are only approximately corrected when the
shadow is narrower than the fill; a sharp-edged shadow lying entirely inside the page can
be taken for a fill; very faint pencil may be dropped; a hard shadow crossing the page edge
on a white desk can cut that corner. The benchmark is synthetic: Unity Play Mode and real
phone photos with shadows are still unverified (run `photo <files>` on real examples).

---
