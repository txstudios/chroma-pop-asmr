# Chroma Pop ASMR

A production-ready hypercasual 2D ASMR coloring and tracing mobile game built for **portrait mode** with **Unity 6 (`6000.3.26f1`)**, **URP**, **UniTask**, **Addressables**, **DOTween**, and the **UniTx** framework.

## Features
- **Two-Stage ASMR Coloring Loop**:
  1. **Guided Outline Tracing**: Smooth magnetic pen tracing along normalized silhouette contours with continuous speed-modulated pencil/fineliner ASMR audio and micro-haptics.
  2. **Zero-Bleed Region Scrubbing**: GPU-accelerated region-masked brush stamping (`ChromaPop/RegionBrushStamp` + `ChromaPop/PaperCanvasURP`) keeps marker, wax crayon, and animated shimmer glitter strokes strictly inside each region's lines.
  3. **Radial Pop Completion**: Reaching `>= 82%` region coverage triggers an expanding radial ink ripple, glassy pop SFX, particle burst, and haptic thud.
- **8 Handcrafted Coloring Pages** across 4 categories (*Cozy Treats*, *Cute Critters*, *Botanical Zen*, *Dreamy Objects*).
- **Unlockable Pen Studio & Brush Styles**: 5 pen skins (*Classic Marker*, *Pastel Pencil*, *Golden Nib*, *Starlight Wand*, *Neon Stylus*) and 3 brush finishes (*Smooth Marker*, *Wax Crayon*, *Shimmer Glitter*).
- **Mobile Portrait Performance**:
  - SRP Batcher-compatible single-pass URP shaders (`CBUFFER_START(UnityPerMaterial)`).
  - Zero-GC `64x64` quantized region coverage tracker during active scrubbing.
  - `SpriteAtlas`-packed UI icons and panels, `SafeAreaFitter` notch/home-bar adaptation, and atomic batched saves via `UniTx.Serialization`.

## Architecture
- `Assets/Scripts/Bootstrap/`: `AppLoader` + sequential `LoadingStepBase` pipeline (`BindCoreStep`, `UniTxCoreStep`, `BindChromaServicesStep`, `RegisterContentStep`, `LoadContentStep`, `LoadAudioAssetsStep`, `InitBoundServicesStep`).
- `Assets/Scripts/Data/`: `IData` catalog models (`PageData`, `PenSkinData`, `BrushStyleData`) authored in `Assets/Data/ColoringCatalog.xlsx` and exported to `Assets/Content/*.json`.
- `Assets/Scripts/Services/`: `ColoringProgressService`, `AudioCueService` (`UniAudio`), `HapticsService`, `RegionCoverageTracker`, `OutlineTraceTracker`.
- `Assets/Scripts/Gameplay/`: `ColoringCanvasController`, `PenToolFollower`.
- `Assets/Scripts/UI/`: `UniTx.Widgets` stack (`HomeGalleryWidget`, `ColoringGameplayWidget`, `LevelCompleteWidget`, `PenShopWidget`, `SettingsWidget`).
- `Assets/Tests/`: EditMode unit tests (`ChromaPopEditModeTests`) and PlayMode integration tests (`ChromaPopPlayModeTests`).
