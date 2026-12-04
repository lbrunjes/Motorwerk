# Third-party notices

Motorwerk ships the components below. This file is copied next to the engine in every build
and publish, so it travels with the game. **When you add a font, image, sound, package or native
library, add a row here.**

## Shipped with every build

| Component | Version | License | Where it ends up | Source |
| --- | --- | --- | --- | --- |
| Sarasa Gothic SC Regular (font) | 1.0.44 | SIL Open Font License 1.1 | `fonts/SarasaGothicSC-Regular.ttf` | https://github.com/be5invis/Sarasa-Gothic/releases/tag/v1.0.44 |
| SDL3 | 3.4.x (SDL3-CS.Native 3.4.2) | zlib | `SDL3.dll` / `libSDL3.so` | https://github.com/libsdl-org/SDL |
| SDL3_image | 3.x (SDL3-CS.Native.Image 3.5.0) | zlib | `SDL3_image.dll` / `libSDL3_image.so` | https://github.com/libsdl-org/SDL_image |
| SDL3_ttf | 3.x (SDL3-CS.Native.TTF 3.3.0) | zlib | `SDL3_ttf.dll` / `libSDL3_ttf.so` | https://github.com/libsdl-org/SDL_ttf |
| SDL3-CS (C# bindings and native packages) | 3.4.20 | zlib | `SDL3-CS*.dll` | https://github.com/edwardgushchin/SDL3-CS |
| Roslyn (Microsoft.CodeAnalysis.CSharp) | 5.12.0 | MIT | `Microsoft.CodeAnalysis*.dll` | https://github.com/dotnet/roslyn |
| .NET runtime (self-contained publish only) | 10.0 | MIT | runtime files in `out/<rid>/` | https://github.com/dotnet/runtime |

## Libraries bundled inside the native binaries

| Component | License | Shipped in | Source |
| --- | --- | --- | --- |
| FreeType | FreeType License (FTL) | Windows: statically inside `SDL3_ttf.dll`. Linux: uses the system library (not shipped). | https://freetype.org |
| HarfBuzz | MIT ("Old MIT") | Windows: statically inside `SDL3_ttf.dll`. Linux: uses the system library (not shipped). | https://github.com/harfbuzz/harfbuzz |
| libpng | libpng License | Windows: `libpng16-16.dll`. Linux: inside `libSDL3_image.so`. | http://www.libpng.org |
| libwebp | BSD-3-Clause | Windows: `libwebp*.dll` | https://chromium.googlesource.com/webm/libwebp |
| libtiff | libtiff License (BSD-like) | Windows: `tiff.dll` | https://libtiff.gitlab.io/libtiff |
| libavif | BSD-2-Clause | Windows: `libavif-16.dll` | https://github.com/AOMediaCodec/libavif |
| libaom | BSD-2-Clause + AOM Patent License 1.0 | Windows: `aom.dll` | https://aomedia.googlesource.com/aom |
| dav1d | BSD-2-Clause | Windows: `dav1d.dll` | https://code.videolan.org/videolan/dav1d |

## What these licenses ask of us

- **SIL OFL 1.1 (Sarasa Gothic):**
  - Ship the license with the font. It lives in [motorwerk/fonts/SarasaGothic-OFL.txt](motorwerk/fonts/SarasaGothic-OFL.txt) and is copied to `fonts/` in every build.
  - Don't sell the font on its own.
  - A modified version must not use the name "Sarasa" or the Reserved Font Name "Source".
  - Using the font in a game, including a commercial one, is fine.
- **zlib (SDL, SDL3-CS):** keep the license notices in source copies and don't misrepresent who wrote the code. Binaries need no credit, though it is appreciated.
- **MIT / BSD:** include the copyright and license text when redistributing. Keeping this file plus the upstream license links satisfies this for binary distribution. Copy the full texts in here if a distribution channel asks for them.
- **FreeType License (FTL):** the documentation of the distributed product must credit FreeType. This file does that: "Portions of this software are copyright © The FreeType Project (www.freetype.org). All rights reserved."
- **AOM Patent License:** a royalty-free patent grant for AV1, the format behind AVIF images. Nothing to do unless we sue someone over AV1 patents.

## Project-owned assets

| Asset | License |
| --- | --- |
| `demo/assets/hero.png`, `demo/assets/hero.json`, `demo/assets/icon.png`, `demo/assets/pickup.wav` | Made for this project |
| `motorwerk/icon/motorwerk.png`, `motorwerk.ico` (drawn by `scripts/make-icon.py`) | Made for this project |
| `motorwerk/assets/defaults/missing.png`, `.wav`, `.txt`, `.json` (made by `scripts/make-icon.py`) | Made for this project |
