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
![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)

A desktop 3D character creator, preset importer, glamour viewer, emote/pose editor, and photo studio for *Final Fantasy XIV* (**Dawntrail 7.x** compatible), built with **C# (.NET 10) + Godot 4.7 (.NET / Forward+) + Lumina**. It reads directly from your local game installation in **strictly read-only mode**.

> **Transparency — AI-Assisted Development**
>
> This application was conceived by the repository author and **developed collaboratively with Artificial Intelligence assistance (Google Antigravity / Gemini)**. Architecture, C# binary decoders, Godot PBR shaders, UI, and the validation test suite were designed and iterated with AI assistance.

> **Legal Notice & Read-Only Mode**
>
> This repository **does not contain or distribute** any proprietary 3D models, textures, animations, or assets belonging to Square Enix. The application only reads `.sqpack` files and character `.dat` presets from a local *Final Fantasy XIV* installation that the user already owns, and never writes to or modifies the game folder. User-created files are stored exclusively in user directories (`%AppData%\XivCharViewer\Poses` for saved poses, `%AppData%\XivCharViewer\Mods` for imported `.pmp` mods, `%AppData%\XivCharViewer\CustomizePlus\templates` for saved Customize+ templates, `%AppData%\XivCharViewer\StudioPresets` for GPose Studio presets, `%AppData%\XivCharViewer\Wardrobe` for saved Looks Wardrobe snapshots, `%AppData%\XivCharViewer\settings.json` for preferences, and `Pictures\XivCharViewer` for quick-saved photos).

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

### Official FFXIV Character Preset Importer & Exporter (`.dat`)
- Automatically detects saved presets (`FFXIV_CHARA_*.dat`) in `Documents\My Games\FINAL FANTASY XIV - A Realm Reborn` (including localized Windows Documents folders and OneDrive paths).
- Supports importing any `.dat` file in one click **and exporting your current character back into an official 212-byte `FFXIV_CHARA_XX.dat` preset** compatible with the FFXIV Character Creator.

### Glamour, Weapons, Accessories, Fashion Accessories & Dyes
- Searchable catalog of thousands of equippable items (**Head, Body, Hands, Legs, Feet**), **2,100+ Complete Armor Sets** (equip all matching slots in 1 click, separated by role), **Accessories** (**Earrings, Necklace, Bracelets, Right/Left Rings**), **Weapons & Shields** (Main Hand, Off Hand, dual-wield & paired sub-models), **Fashion Accessories / Ornaments** (wings, parasols, backpacks), and **Dawntrail 7.0+ Facewear / Glasses (730+ items)**, with automatic race/gender restriction filtering (`EquipRaceCategory`).
- **Authentic Weapon Drawing, Sheathing, Skeletons & Glow VFX:** per-race `.atch` sheath placement with smooth FK hand-off draw/sheathe animations, animated weapon skeletons (`weapon.pap` — Grimoires, Bows, AST Globes, Reaper Scythes, Sage Nouliths, Pictomancer Brushes), and drawn `.avfx` relic/primal weapon glow auras that automatically turn off when sheathed.
- **125 official dyes (`Stain`)** with full **2-channel dye support** (`Dye 1` and `Dye 2`).
- Supports legacy (`characterlegacy.shpk`), Dawntrail (`character.shpk` 64-byte ColorSet with native `Roughness` and `Metalness`), and sheer fabric (`characterstockings.shpk`) shaders, honoring `.mtrl` `HideBackfaces` culling (`cull_back` vs `cull_disabled`) so double-shell capes and coats render cleanly without Z-fighting.
- **Automatic anti-clipping, racial variants & `/visor`:** full 64-bit `equipmentparameter.eqp` support (pants/boots, sleeves/gloves, closed full-face helmet face/facewear hiding via `HeadShowHead`, hair crown `atr_kam` + `shp_hib` under hats, Miqo'te/Elezen/Au Ra/Viera ears & horns, racial tail holes `atr_tls`/`atr_tlh`), `.imc` variant masks, and animated/glow headgear **`/visor`** toggle via `gimmickparameter.gmp` & `extra_met.est`.

### Emotes, Combat Skills, VFX, Props & In-Game Idle / `/cpose`
- Pure C# **Havok Tagfile v3 & v5** reader (`.sklb` and `.pap`) merging the body skeleton (`b0001`) with racial facial skeletons (`fXXXX`, ~184 bones) and supporting custom community skeletons.
- Full `hkaSplineCompressedAnimation` decoder supporting **260+ official emotes** (grouped into 6 collapsible categories, searchable by name or **slash command** such as `/vpose`, `/devourtaco`, `/bouquet`) with two-stage `*_start` → `*_loop` intros, **611 weapon-filtered Combat Skills** (separate dropdown category), automatic racial height retargeting, and authentic racial idle tail curves (`resident/idle.pap`).
- **Emote Props & Real `.avfx` / `.atex` VFX:** decodes 53+ TMB `C198` emote props (*Devour Taco*, *Eat Pizza*, *Bouquet*, *Gridanian Gulp*, *Drink Tea*, *Read*, *Tomestone*) with animated hand offsets and per-race `.atch` scaling, plus real `.atex` skill/emote VFX, 3D AVFX `Modl` geometry, and bone-bound luminous orb flares (*Divine Arm*, *Divine Disk*, *Divine Tiara*).
- **In-Game Default Posture & `/cpose`:** toggle between **Creator Rest Pose (A-Pose)** and **In-Game Default Idle** (Weapon Drawn battle idle + `/cpose`, or Weapon Sheathed **Stand / Sit Chair / Sit Ground / Lie Down** + all official `/cpose` variants) with direct pose-to-pose skeleton crossfading and synchronized facial expressions.
- **Studio Furniture Props for Sit & Lie Poses:** 7 built-in procedural PBR props (*Studio Stool*, *Classic Bench*, *Velvet Armchair*, *Photo Cube*, *Studio Daybed*, *Eorzean Bed*, *Floor Cushion*) that auto-show for **Sit (Chair)**, **Sit (Ground)**, and **Lie Down** stances, anchor immediately to the settled end-of-animation pose with zero clipping or sliding during sit/lie transitions, hide automatically during custom emotes, and offer height/depth offsets, 6 fabric colors, and a transparent-capture toggle.
- **Timed additive facial animation:** evaluates timed TMB `C010` facial cues with smooth crossfading, includes **29 selectable facial expressions** (`/smile`, `/wink`, `/angry`, `/sad`, etc.), and automatic eye blinking (`cfxb_blink1`).
- **Pro manual bone pose editor (3D Gizmo, Undo/Redo & Mirroring):** adjust X/Y/Z bone rotations over the base pose or paused emotes via sliders or the **interactive 3D Bone Gizmo** (click joints directly on the viewport and drag color-coded X/Y/Z rotation rings, auto-hidden on capture), with **50-step Undo/Redo (`Ctrl+Z` / `Ctrl+Y`)**, **1-click single-bone & full-pose L⇄R mirroring**, and JSON save/load support.

### Looks Wardrobe (`Wardrobe` Top-Bar Modal)
- Save complete character snapshots (**Appearance + Glamour/Weapons/Facewear + Pose/Furniture + GPose Studio lighting/camera/backdrop**) into `%AppData%\XivCharViewer\Wardrobe` with auto-captured studio thumbnails.
- Browse, search, update, duplicate, or delete saved looks from a visual thumbnail grid, and load either everything at once or only selected layers via **granular Load Scope checkboxes** (*Appearance*, *Equipment*, *Pose*, *Studio*).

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
- ***Aether & Gold* UI theme, 3 Languages & Multi-Input:** clean dark slate & champagne-gold styling with maximized/borderless-fullscreen support, orbital camera presets (**Body** / **Face**), live **English / Português (Brasil) / 日本語** UI switcher, **multi-touch** gestures, and full **Xbox Series controller** navigation with automatic Desktop ⇄ Gamepad HUD switching and vector button prompts.

### Plugins Tab (Optional Glamourer, Penumbra, Brio & Customize+ Integrations)
- **Glamourer Integration (opt-in collapsible card):** auto-detects saved Glamourer `.json` designs on your PC, lets you browse/load/save designs, and **import/export Glamourer Base64 sharing strings** (including Customize, Equipment, 2-channel Dyes, Facewear, and `/visor`).
- **Penumbra Mods Integration (opt-in collapsible card, Read-Only VFS):** reads your local Penumbra `ModDirectory` and imports **`.pmp`** packages into `%AppData%\XivCharViewer\Mods` (with visible install path, quick folder button, and Recycle Bin uninstall) without modifying FFXIV or Penumbra files.
  - Supports Penumbra **FileVersion 3 & 4** (`meta.json`, `default_mod.json`, `group_*.json`), `PageNames`, and all 4 option group types (**`Single`**, **`Multi`**, **`Imc`** toggles, and **`Combining`**).
  - Supports priority stacking (higher-priority mods override lower ones only on conflicting files, with `⚡` conflict indicators), meta manipulations (**`Atr`**, **`Shp`**, **`Eqdp`**, **`Eqp`**, **`Imc`**, **`Est`**, **`Gmp`**), GPU hardware **BC7/BC5** texture decoding (including TexTools contiguous mipmaps), `.mtrl` Sampler CRC32 texture binding, Havok v5 custom skeleton support, and **Changed Items / Hairstyles** with 1-click **Equip / Apply**.
- **Brio Poses Integration (opt-in collapsible card):** auto-detects local Brio / Anamnesis pose libraries, imports **`.pose` (v1–v3)** and legacy **CMTool (`.cmp`)** files in Model Space with **Full / Body Only / Expression Only** scopes and **Rotation / Position / Scale** filters, and exports your current pose as a **Brio v3 `.pose`** file loadable directly inside GPose.
- **Customize+ Integration & Live Bone Editor (opt-in collapsible card):** auto-detects local Customize+ **Profiles** (merging enabled templates) and **Templates (`.json` v4–v7)**, supports **Base64 GZip v7** clipboard import/export, and includes a real-time **Body & Bone Editor** (`Scale XYZ`, `Position XYZ`, `Rotation XYZ`, propagation toggles, `Mirror L⇄R`, and `.json` template saving).

### GPose Pro Studio & Photo Capture (Screenshot & Interactive Crop)
- **Dedicated `Studio` Tab (`Key 5`) with Save/Load Presets (`.json`):**
  - **GPose Look-At (Camera & Mouse Cursor):** smoothly tracks the rendered camera center or live mouse pointer with **Eyes Only** or **Eyes + Head**, plus a top-bar quick toggle and **`F` key** to freeze/unfreeze the current gaze direction.
  - **Cinematic Camera & Depth of Field (DoF / Bokeh):** adjustable **FOV** (`15°–70°`, *Portrait / Standard / Wide* presets), **Camera Roll** (`-45°..+45°`), and **DoF** with real-time **Auto-Focus** or manual focal distance, transition, and bokeh strength.
  - **3 Positionable GPose Lights:** 3 independent *Omni* or *Directional* lights with RGB + temperature swatches, **Place at Camera**, ambient multiplier, optional 3D light markers (hidden on capture), and **6 lighting moods** (*Automatic, Soft Portrait, Dramatic, Neon Rim, Golden Sunset, Cool Moonlight*).
  - **Color Filters, Bloom & Vignette:** **8 color grading presets** (*Natural, Cinematic, Warm/Golden, Cool/Ishgard, Pastel/Elpis, Vivid, Noir B&W, Sepia*), manual Exposure/Brightness/Contrast/Saturation, **Bloom / Glow**, and smooth **Vignette**.
  - **Custom Backdrop Image:** load any local **PNG / JPG / WebP** behind the character with **Cover / Contain** fit, **Gaussian Blur**, **Brightness**, and optional studio floor toggle.
- Clean **HUD-free** 3D capture at **1×** or **2× supersampled** resolution via the Photo button or `F12`.
- **Character-only (transparent background):** automatically runs alpha-channel **Auto-Crop** to trim empty transparent margins tightly around the character with clean safety padding.
- **With background / skybox:** opens an interactive **Preview & Canvas Crop** modal before exporting, featuring:
  - Aspect ratio presets: `Original`, `Free`, `16:9`, `9:16`, `4:5`, `3:4`, and `1:1`.
  - Rule-of-thirds overlay, drag-to-reposition, click-outside-to-recenter, and 4 draggable corner handles.
  - Live final pixel resolution readout with **Quick Save** or **Export PNG...**.

### Community Export Tab (`Export` — Key `6`)
- **Exportable Glamour Card (*Eorzea Collection* style):** generates crisp **Landscape (`1920×1080`)** or **Portrait (`1080×1350`)** PNG cards in 3 themes (*Aether & Gold Dark*, *Parchment Light*, *Midnight Minimal*) combining a 2× character shot with automatic **minimum equip level**, **compatible Jobs**, official 2D game icons, `/visor` tags, **2-channel Dyes**, live preview, and 1-click **Copy List (Discord / Markdown)**.
- **Artist Turnaround Sheet (`2560×1440` PNG):** automatically captures 4 unified-scale views (**Front `0°`**, **Side Profile `±90°`**, **Back `180°`**, and **Face Close-Up**) with optional proportion guide lines, neutral *color-picking* or transparent backgrounds, true-color toggle, and an **Official Character Color Palette strip (`#HEX`)** for commission artists.
- **360° Turntable & Emote Clip Recorder (GIF / PNG / WebM & MP4):** built-in **pure-C# GIF89a + LZW + 255-color Median-Cut encoder** (zero external dependencies) with infinite looping and **transparent background + unified auto-crop**, lossless **PNG Sequences**, and automatic `ffmpeg` **WebM (VP9 alpha) / MP4** export.

---

## Open-Source Libraries & Community Acknowledgments

XivCharViewer relies on the following open-source foundations (which retain their respective MIT licenses):

| Project | Role in XivCharViewer | License | Link |
| --- | --- | --- | --- |
| **Godot Engine 4.7 (.NET)** | 3D Forward+ engine, GDShader rendering, capture viewport & UI | MIT | https://godotengine.org |
| **Lumina & Lumina.Excel** | Read-only `.sqpack`, Excel (`Exd`) sheet, and asset reading | MIT | https://github.com/NotAdam/Lumina |
| **.NET 10 SDK / C#** | Runtime, engine-agnostic core library, and validation tests | MIT | https://github.com/dotnet/runtime |

### FFXIV Open-Source Plugins & Community References
Building clean-room, read-only C# decoders and optional plugin integrations was made possible thanks to the public source code and format research of the FFXIV open-source community:

| Community Project | Referenced Formats & Compatibility | Repository |
| --- | --- | --- |
| **Penumbra & Penumbra.GameData** | `.pmp` v3/v4 structure, VFS priority stacking, option groups (`Single`/`Multi`/`Imc`/`Combining`), `Eqp`/`Eqdp`/`Imc`/`Est`/`Gmp`/`Atr`/`Shp` manipulations | https://github.com/xivdev/Penumbra |
| **Glamourer** | Saved `.json` designs, Base64 v6 sharing strings, internal hairstyle IDs, Facewear & `/visor` | https://github.com/Ottermandias/Glamourer |
| **Brio** | `.pose` (v1–v3) & legacy `.cmp` pose files, Model-Space transforms & Anamnesis bone mapping | https://github.com/Etheirys/Brio |
| **Customize+** | Profiles & Templates (`.json` v4–v7), GZip+Base64 v7 clipboard format, Model-Space scaling & child propagation | https://github.com/Aether-Tools/CustomizePlus |
| **Anamnesis / Ktisis / FFXIVClientStructs / TexTools** | `.mdl`, `.mtrl`, `.tex`, `human.cmp`, `human.pbd`, `.pap`/Havok & `FFXIV_CHARA_*.dat` binary format documentation | https://github.com/aers/FFXIVClientStructs |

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
    └── XivViewer.Core.Tests/        # 166-check validation suite against local game data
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
.\scripts\build-release.ps1 -Version "0.12.0"
```

To run from the editor, open `src/XivViewer.Godot/project.godot` in **Godot 4.7 (.NET)** and press **F5**.

### Controls & Shortcuts
- **Mouse / Keyboard:** Left-drag to orbit, Right/Middle-drag to pan, Wheel to zoom, `1`–`6` tabs, `F` freeze/unfreeze Look-At, `Ctrl+Z` / `Ctrl+Y` pose Undo/Redo, `Tab` toggle panel, `F11` fullscreen, `F12` quick photo, `Esc` close modals.
- **Xbox Series Controller:** `D-Pad` navigate UI, `A` select / confirm, `B` back / close, `LB`/`RB` switch tabs, `RS` orbit camera, `LS` pan camera, `LT`/`RT` zoom, `Y` quick photo, `X` toggle Body/Face framing, `View` toggle HUD, `Menu` toggle fullscreen.
- **Touchscreen:** 1-finger drag to orbit, 2-finger pinch to zoom, 2-finger drag to pan.

---

## License

This project is licensed under the **[GNU General Public License v3.0](LICENSE)** (`GPL-3.0-only`), enabling full compatibility with the FFXIV open-source plugin ecosystem (such as Glamourer, Penumbra, Brio, and Customize+).
