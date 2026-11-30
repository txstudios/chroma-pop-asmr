# Chroma Pop ASMR — Game Design Document

## 1. Executive Summary
- **Game Title**: Chroma Pop ASMR
- **Genre & Target Audience**: Hypercasual 2D ASMR Coloring & Drawing Puzzle (Mobile Portrait, iOS & Android, Ages 4+, Stress-Relief & Cozy Gaming Audience)
- **Elevator Pitch**: Trace soothing outlines with a silky felt-tip marker and scrub vibrant pastel pigments inside zero-bleed smart regions with real-time ASMR paper friction, haptic ticks, and glassy completion pops.
- **Core Pillars**:
  1. **Zero-Stress Tactile ASMR**: Continuous velocity-modulated marker/pencil friction audio, subtle micro-haptics, soft cream watercolor paper grain, and a dynamic floating pen tool with drop shadow and inertia tilt.
  2. **Two-Stage Satisfying Flow**: Guided magnetic outline tracing followed by smart region-masked brush scrubbing (or quick-tap fill), with both "Match Target" star bonuses and "Mix & Match" creative freedom.
  3. **One-Handed Portrait Zen**: Thumb-zone color swatches, brush style toggles (Marker, Wax Crayon, Shimmer Glitter), instant undo, and a collectable Gallery + Pen Shop progression loop.

## 2. Core Gameplay Loop
- **Primary Loop (Seconds)**:
  1. **Trace Phase**: Hold anywhere on the canvas to magnetically guide the pen along the dashed silhouette (`>= 92%` snaps to crisp ink outline with pop).
  2. **Color Phase**: Active region pulses gently; pick the suggested swatch (or any creative color!) from the bottom thumb bar and scrub inside the canvas—GPU region masking keeps strokes crisp inside the lines.
  3. **Region Pop**: Reaching `>= 82%` coverage triggers an expanding radial ink ripple, chime pop, sparkle particles, and automatic transition to the next region.
- **Secondary Loop (Minutes)**: Complete a full page -> Framed Artwork Reveal + Confetti + Coin & Star Reward -> Unlock new Pen Skins or Premium Pages in the Gallery.
- **Tertiary Loop (Sessions)**: Collect all 8 handcrafted illustrations across 4 cozy themes (*Cozy Treats*, *Cute Critters*, *Botanical Zen*, *Dreamy Objects*), customize Pen Skins & Brush Styles, and replay in Zen Free-Color mode.

## 3. Systems & Mechanics Specifications
- **GPU Region-Masked Paint Engine**:
  - `1024x1024` sRGB Outline PNG + `1024x1024` Linear Region ID Map (`R = regionId`).
  - `ChromaPop/RegionBrushStamp` URP shader blits smooth circular brush dabs (or radial auto-fill ripples) into a persistent `RenderTexture` strictly clipped where `RegionID == ActiveRegionID`.
  - `ChromaPop/PaperCanvasURP` SRP-Batcher-compatible shader composites Paper Grain + Painted `RenderTexture` (with Marker/Crayon/Glitter texture modulation) + Active Region Pulse Highlight + Crisp Ink Outline in **1 single draw call**.
  - Pre-allocated `byte[]` cell-grid coverage tracker (`64x64` quantized cells per region) guarantees **0 KB GC allocation** per frame during scrubbing.
- **Bootstrap & Persistence (UniTx)**:
  - `AppLoader` + sequential `LoadingStepBase` steps (`UniTxStep`, `BindDependenciesStep`, `InitDependenciesStep`, `RegisterContentStep`, `LoadContentStep`, `LoadProgressStep`).
  - `ContentService` loads GridCraft-authored `PageData.json`, `PenSkinData.json`, `BrushStyleData.json` via Addressables (`content` label).
  - `SerialisationService` atomically persists coins, stars, unlocked pages, pen skins, brush styles, settings, and per-region painted hex colors so gallery thumbnails reflect player creations.
- **HUD & Portrait UI (`UniTx.Widgets` + `SafeAreaFitter`)**:
  - `HomeGalleryWidget`: Category filter tabs, 2-column portrait gallery cards with live completion badges & star ratings, Coin counter, Pen Shop button, Settings button.
  - `ColoringGameplayWidget`: Safe-area top bar (Back, Undo, Auto-Trace/Hint, Progress pill, Replay), floating Artwork Canvas + Reference Mini-Card, Pen Tool follower, bottom Thumb-Zone Swatch Dock & Brush Style selector.
  - `LevelCompleteWidget`: Framed masterpiece reveal, 1–3 Star pop animation, Coin grant, Save/Replay/Next Page actions.
  - `PenShopWidget` & `SettingsWidget`: Unlockable pen skins and audio/haptic preferences.

## 4. Audio & Haptic Landscape (SoundCraft)
- All 7 audio assets authored in SoundCraft as **Stereo 16-bit PCM WAV @ 44.1 kHz** with zero-crossing loop trims:
  - `bgm_lofi_zen.wav` (gentle kalimba/Rhodes ambient loop)
  - `sfx_marker_loop.wav` (speed-modulated felt-tip paper friction)
  - `sfx_pencil_trace.wav` (delicate graphite sketch friction)
  - `sfx_pop_region.wav` (glassy marimba completion pop)
  - `sfx_swatch_click.wav` (tactile wooden click)
  - `sfx_level_complete.wav` (ascending sparkle harp fanfare)
  - `sfx_unlock_pen.wav` (crystal chime)
- **Haptics**: Throttled tactile micro-pulses during brush scrubbing and crisp completion pulse on region/page finish.

## 5. Technical Constraints & Budgets
- **Target Platform**: Mobile Portrait (Android ARM64 / iOS), Unity `6000.3.26f1` URP.
- **Frame Rate Target**: 60 FPS (`<= 16.6 ms` frame budget).
- **Draw Call Budget**: `SetPass <= 30–50`, `Batches <= 100` (SpriteAtlas for UI/Pens, single-pass URP shaders, isolated dynamic sub-canvases, `Raycast Target` disabled on non-interactive UI).
- **GC Allocation Budget**: `0 KB` per frame during active drawing/scrubbing.
