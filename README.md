<p align="center">
  <strong>English</strong> &nbsp;|&nbsp;
  <a href="README.pt-BR.md">Português (Brasil)</a> &nbsp;|&nbsp;
  <a href="README.ja.md">日本語</a>
</p>

# XivCharViewer

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![Godot 4.7 .NET](https://img.shields.io/badge/Godot-4.7%20(.NET%20%2F%20Forward%2B)-478CBF?logo=godotengine&logoColor=white)
![Lumina](https://img.shields.io/badge/Lumina-8.x%20(Read--Only)-C8A86B)
![AI Assisted](https://img.shields.io/badge/Built%20with-AI%20(Google%20Antigravity)-58B4FF)
![License: PolyForm Noncommercial 1.0.0](https://img.shields.io/badge/License-PolyForm%20Noncommercial%201.0.0-D97706)

A desktop 3D character creator, preset importer, glamour viewer, emote/pose editor, and photo studio for *Final Fantasy XIV* (**Dawntrail 7.x** compatible), built with **C# (.NET 10) + Godot 4.7 (.NET / Forward+) + Lumina**. It reads directly from your local game installation in **strictly read-only mode**.

> **Transparency — AI-Assisted Development**
>
> This application was conceived by the repository author and **developed collaboratively with Artificial Intelligence assistance (Google Antigravity / Gemini)**. Architecture, C# binary decoders, Godot PBR shaders, UI, and the validation test suite were designed and iterated with AI assistance.

> **Legal Notice & Read-Only Mode**
>
> This repository **does not contain or distribute** any proprietary 3D models, textures, animations, or assets belonging to Square Enix. The application only reads `.sqpack` files and character `.dat` presets from a local *Final Fantasy XIV* installation that the user already owns, and never writes to or modifies the game folder. User-created files are stored exclusively in user directories (`%AppData%\XivCharViewer\Poses` for saved poses and `Pictures\XivCharViewer` for quick-saved photos).

---

## Features

### Character Creator (Dawntrail 7.x)
- **Auto-detect game install:** automatically locates local Steam or Standalone FFXIV installations, with a manual folder picker.
- **All 16 clans × 2 genders:** native Dawntrail model decoder (`0x01000006`, 4-bone and 8-bone skinning) with proportional racial deformation via `human.pbd`.
- **Full body & face customization:**
  - Live **Height**, **Bust**, and **Tail / Ear Length** sliders.
  - **6 Facial Shape Keys:** Jaw, Eye Shape, Iris Size, Eyebrows, Nose, and Mouth.
  - **7 Facial Features** (`atr_fv_a..g` — scars, markings, tattoos) with official in-game icons.
  - **Odd Eyes (Heterochromia)**, **Lip Color** (Light/Dark), **Tattoo/Feature Color**, and **BC4 Face Paint** (30 decals with Flip toggle and Light/Dark palettes).
- **Official visual pickers:** thumbnail grids decoded directly from game data (`CharaMakeType` / `CharaMakeCustomize`) for Face, Hair (with numeric lookup, *Glamourer*-compatible internal hair IDs, and *Modern Aesthetics* filter), and Tail/Ears.
- **Official color palettes:** read directly from `chara/xls/charamake/human.cmp` (192 colors for Skin, Hair, Highlights, Eyes, and Tattoos; 96 Light/Dark colors for Lips and Face Paint).

### Official FFXIV Character Preset Importer (`.dat`)
- Automatically detects saved presets (`FFXIV_CHARA_*.dat`) in `Documents\My Games\FINAL FANTASY XIV - A Realm Reborn` (including localized Windows Documents folders and OneDrive paths).
- Also supports manually opening any `.dat` file to import race, clan, gender, proportions, face, hair, colors, facial features, lips, and face paint in one click.

### Glamour, Equipment & Dyes
- Searchable catalog of thousands of equippable items (**Head, Body, Hands, Legs, Feet**) with automatic race/gender restriction filtering (`EquipRaceCategory`).
- **125 official dyes (`Stain`)** with full **2-channel dye support** (`Dye 1` and `Dye 2`).
- Supports legacy (`characterlegacy.shpk`), Dawntrail (`character.shpk` 64-byte ColorSet with native `Roughness` and `Metalness`), and sheer fabric (`characterstockings.shpk`) shaders.
- **Automatic anti-clipping, racial variants & `/visor`:** full 64-bit `equipmentparameter.eqp` support (pants/boots, sleeves/gloves, hair crown `atr_kam` + `shp_hib` under hats, Miqo'te/Elezen/Au Ra/Viera ears & horns, racial tail holes `atr_tls`/`atr_tlh`), `.imc` variant masks, and animated/glow headgear **`/visor`** toggle via `gimmickparameter.gmp` & `extra_met.est`.

### Emotes, Facial Expressions & Pose Editor
- Pure C# **Havok Tagfile v3** reader (`.sklb` and `.pap`) merging the body skeleton (`b0001`) with racial facial skeletons (`fXXXX`, ~184 bones).
- Full `hkaSplineCompressedAnimation` decoder (`POLAR32`, `THREECOMP40`, `THREECOMP48`, uncompressed) supporting **250+ official emotes** with automatic racial height retargeting.
- **Additive facial animation:** automatically plays emote-linked facial expressions (via TMB `cfxf_*`), includes **29 selectable facial expressions** (`/smile`, `/wink`, `/angry`, `/sad`, etc.), and automatic eye blinking (`cfxb_blink1`).
- **Manual bone pose editor:** adjust X/Y/Z bone rotations over the base pose or paused emotes, with JSON save/load support.

### PBR Rendering, 10 Skyboxes & *Aether & Gold* UI
- **Dedicated Godot Forward+ shaders:**
  - Skin shader with *Pre-Integrated Skin SSS* and seamless neck-seam color calibration.
  - Hair shaders honoring `.mtrl` `HideBackfaces` flags (automatic routing between 1-sided and 2-sided culling) plus baked *Vertex AO*.
  - Smooth alpha-blended (`blend_mix`) eyebrows/eyelashes, plus dedicated eye and facial tattoo shaders.
- **10 seamless procedural skyboxes** with synchronized floor & 3-point lighting + floor grid toggle:
  1. Light Studio
  2. Dark Studio
  3. Aetherial (FFXIV Creator-inspired)
  4. Sunset (Costa del Sol)
  5. Moonlight (Ishgard)
  6. Pastel Sky (Elpis)
  7. Infinite Black (Spotlight)
  8. Warm Studio (Cream)
  9. Chroma Key (Green)
  10. Chroma Key (White)
- ***Aether & Gold* UI theme:** clean dark slate & champagne-gold styling with maximized/borderless-fullscreen support and orbital camera presets (**Body** / **Face**).

### Photo Studio (Screenshot & Interactive Crop)
- Clean **HUD-free** 3D capture at **1×** or **2× supersampled** resolution via the Photo button or `F12`.
- **Character-only (transparent background):** automatically runs alpha-channel **Auto-Crop** to trim empty transparent margins tightly around the character with clean safety padding.
- **With background / skybox:** opens an interactive **Preview & Canvas Crop** modal before exporting, featuring:
  - Aspect ratio presets: `Original`, `Free`, `16:9`, `9:16`, `4:5`, `3:4`, and `1:1`.
  - Rule-of-thirds overlay, drag-to-reposition, click-outside-to-recenter, and 4 draggable corner handles.
  - Live final pixel resolution readout with **Quick Save** or **Export PNG...**.

---

## Open-Source Libraries & Community Acknowledgments

XivCharViewer relies on the following open-source foundations (which retain their respective MIT licenses):

| Project | Role in XivCharViewer | License | Link |
| --- | --- | --- | --- |
| **Godot Engine 4.7 (.NET)** | 3D Forward+ engine, GDShader rendering, capture viewport & UI | MIT | https://godotengine.org |
| **Lumina & Lumina.Excel** | Read-only `.sqpack`, Excel (`Exd`) sheet, and asset reading | MIT | https://github.com/NotAdam/Lumina |
| **.NET 10 SDK / C#** | Runtime, engine-agnostic core library, and validation tests | MIT | https://github.com/dotnet/runtime |

### FFXIV Open-Source Community Credits
Building clean-room read-only C# decoders was made possible thanks to public format research from the FFXIV open-source ecosystem — including **Penumbra**, **Glamourer**, **Anamnesis**, **Ktisis**, **TexTools / xivModdingFramework**, and **FFXIVClientStructs** — whose open documentation of `.mdl`, `.mtrl`, `.tex`, `human.cmp`, `human.pbd`, `equipmentparameter.eqp`, `.pap`/Havok, and `FFXIV_CHARA_*.dat` formats served as invaluable technical references.

---

## Project Architecture

```text
XivCharViewer/
├── .github/workflows/release.yml    # Automated Windows x64 GitHub Release workflow
├── scripts/build-release.ps1        # Local Windows x64 standalone ZIP builder
├── src/
│   ├── XivViewer.Core/              # Pure C# library (Godot-independent)
│   │   ├── Decoders/                # Dawntrail MDL, MTRL, TEX, SKLB, Havok Tagfile/Spline
│   │   ├── Models/                  # Character, equipment, mesh, and skeleton models
│   │   └── Services/                # Lumina GameData, Catalogs, Palettes, .dat Presets, PBD, EQP
│   └── XivViewer.Godot/             # Godot 4.7 (.NET / Forward+) desktop app
│       ├── Assets/                  # Application icons (icon.png / icon.ico)
│       ├── Scenes/                  # Main scene (Main.tscn)
│       ├── Scripts/Rendering/       # 3D assembly, meshes, textures, orbital camera & posing
│       ├── Scripts/UI/              # Aether & Gold theme, drawers, pickers & crop modal
│       └── Shaders/                 # PBR shaders (skin, 1/2-sided hair, brows, eyes, gear, skybox)
└── tests/
    └── XivViewer.Core.Tests/        # 32-check validation suite against local game data
```

---

## Download (Ready-to-Run — Windows x64)

No compilation, Godot, or .NET SDK installation required! Download the latest `.zip` from **[GitHub Releases](https://github.com/otaconlink/XivCharViewer/releases)**:

1. Download `XivCharViewer-vX.Y.Z-win-x64.zip` and extract it to any folder.
2. Run `XivCharViewer.exe`.
3. On first launch, Windows SmartScreen may show a standard unsigned-app warning (*More info → Run anyway*). Official releases are compiled automatically via **GitHub Actions** directly from this source code and include `SHA256SUMS.txt`.

---

## Building from Source

### Requirements
- **.NET 10 SDK**
- **Godot Engine 4.7.2+ (.NET / C#)**
- Local installation of **Final Fantasy XIV**

### Build, Test & Package

```powershell
# 1. Restore NuGet packages and build the solution
dotnet restore XivCharViewer.sln
dotnet build XivCharViewer.sln

# 2. (Optional) Run the Core validation suite
dotnet run --project tests/XivViewer.Core.Tests/XivViewer.Core.Tests.csproj

# 3. (Optional) Build a standalone Windows x64 release ZIP locally
.\scripts\build-release.ps1 -Version "0.5.0"
```

To run from the editor, open `src/XivViewer.Godot/project.godot` in **Godot 4.7 (.NET)** and press **F5**.

### Controls & Shortcuts
- **Left-click + drag:** orbit camera around character
- **Right-click or middle-click + drag:** pan camera
- **Mouse wheel:** zoom
- **`F12`:** quick photo capture
- **`Esc`:** close popups / photo crop modal

---

## License (Non-Commercial)

This project is licensed under the **[PolyForm Noncommercial License 1.0.0](LICENSE)** (`PolyForm-Noncommercial-1.0.0`).

- **Permitted:** personal use, study, modification, and free non-commercial redistribution.
- **Not permitted:** commercial use, selling this software or derivatives, or using it for commercial products/services.

> Required Notice: Copyright (c) 2026 otaconlink (https://github.com/otaconlink/XivCharViewer)
