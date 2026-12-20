# PaperToWorld: photo scanner

Finds the paper in a photo, removes the shadows and cuts every drawing out as a transparent image with
its real colors. It is the scanning engine of Paper Space Game and knows nothing about the game.

## Use it

```csharp
// In a MonoBehaviour: scan one photo, then read the drawings.
var session = gameObject.AddComponent<PaperScanSession>();
await session.LoadAsync(new FileImageSource(path), destroyCancellationToken);   // or your own IImageSource
foreach (DetectedDrawing drawing in session.Candidates)
{
    // drawing.Image   ImageFrame: RGBA, origin bottom-left, transparent outside the drawing
    // drawing.Bounds  where it was on the page (pixels)
    // drawing.Outline contour segments
}
```

Without Unity types (any thread): `PhotoScanPipeline.Run(imageFrame, new ScanSettings(new ExtractionSettings()))`.
Taking the photo: `PhotoPicker` opens the phone camera or gallery (Android, iOS) or a file dialog in the Editor.
Its Android and iOS bridges are in `Runtime/Plugins`. On iOS set *Camera Usage Description* before building
(the build checks it).

## How it works

- **Paper light.** The paper's own color is estimated at every pixel with the ink taken out, keeping shadow
  edges and gradients. Ink is anything darker or more colored than the paper right next to it, so shadows
  (soft, hard, deep, blue-tinted) and warm or cool light are not drawings, and drawings inside shadows are found.
- **Page.** Found as a neutral, bright region, with a fallback for white and grey desks; corners are the largest
  quadrilateral on its hull, then each side is refit as a line. The page is straightened from the
  higher-resolution photo. Without a paper edge the whole photo is searched.
- **Fills versus shadows.** Large filled areas are told apart from shadows by their edges (crisp or outlined)
  and by comparing them with the plain paper around them.
- **Cutouts.** Nearby parts are grouped into one object; colors are divided by the paper light so the shadow
  is gone (`RemoveShadows`, on by default). Photos are analyzed at 1024 px (`photoResolution`, 320-2048).

Layers (assemblies): `Core` (frames, results, settings), `Application` (interfaces), `Processing`
(detector, pipeline, filters, native bridge; no Unity types), `Unity` (session, picker, textures), `Editor`.
All image coordinates are bottom-left.

## Native library

C++ makes resizing, perspective sampling, grouping and cutting faster. Every call has a managed fallback with the
same result, so a missing library only costs speed. *Tools > Paper Space Game > Check native library* shows
whether it loads in the Editor.

| Target | Library | Status |
|---|---|---|
| macOS (Apple Silicon, Intel) | shipped universal dylib | native and managed paths tested outside Unity; Unity player not run |
| Android arm64, armv7 | shipped `.so` (API 24, static C++ runtime) | cross-compiled with Unity's NDK; device, camera and picker not run |
| iOS | C++ source compiled by Unity | compiled for arm64 / iOS 15 with the SDK; Unity link and device not run |
| WebGL | C++ source; the scanner avoids worker threads | not run |
| Windows, Linux | managed fallback | optional library via `Tools~/build_native.py` not built |

The library exports `ptw_version`, `ptw_resize`, `ptw_warp`, `ptw_groups` and `ptw_cutout`, which the scanner
uses, and also `ptw_classify`, `ptw_flood`, `ptw_ink_mask`, `ptw_refine` and `ptw_page`, which nothing calls any
more. They stay until all binaries can be rebuilt together (see RULES.md in the project root).
Rebuild: `python3 Tools~/build_native.py --target macos-universal` (Android needs `--ndk`).
`Documentation~/AndroidNativeRuntime-NOTICE.txt` is the license notice for the runtime inside the Android libraries.

## Tests and tools

- `Tests/Editor`: 22 tests (shadows, colored light, perspective, native versus managed). Run them from the project
  root with `dotnet run --project Tools/RunTests -c Release`, or in Unity's Test Runner.
- `Tools~/PhotoBenchmark` (macOS): `eval` renders synthetic photos with known answers and measures the scanner;
  `photo <files>` scans your own photos and prints each drawing's color and role; `check` tests the image filters.
  Results so far are in [VALIDATION.md](VALIDATION.md).

## Limits

Colors inside a large fill that is crossed by a narrow shadow are only approximately corrected. A sharp-edged
shadow that lies completely inside the page can be taken for a drawing. Very faint pencil can be dropped.
A hard shadow across the page edge on a white desk can cut that corner. Real phone photos and Unity Play Mode
are not yet verified.
