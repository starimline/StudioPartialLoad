# Changelog

All notable changes to **Studio Partial Load** (by **Starimline**) are documented in this file.  
Version numbering follows pre-1.0 semantic milestones (`0.1.0` – `0.11.x`) ahead of the `1.0.0` public release.

---

## [0.11.5] - 2026-12-26

### Fixed
- **Character Partial Load Dropping 20+ Slot `MoreAccessories` Items (`AccessoryMerger.cs`)**:
  - Switched `MergeCharacterClothesAndAccessories` from a fixed `Math.Max(20, Math.Max(bLen, sLen))` array to a dynamically growing `List<ChaFileAccessory.PartsInfo>` with trailing empty-slot trimming (`>= 20`), preventing source accessories from being silently dropped when preserved hair accessories fill existing slots (e.g., 29 kept hair + 17 loaded outfit accessories now properly expands to 46 slots instead of truncating at 32).
  - Replaced the separate XML merge path (which expected the legacy `index` attribute instead of `MoreAccessories 2.0`'s `type` attribute) with `MoreAccessoriesCompat.SyncCharacterMoreAccessoriesFromCoords`, regenerating `MoreAccessories v2` `ShowAccessories` (MessagePack `bool[]`) and a compatible `<accessorySet type="k">` XML directly from the authoritative merged `parts` array (zero slot drift, zero duplicate concatenation).

---

## [0.11.4] - 2026-12-26

### Fixed
- **Restored Native Coordinate Loading Chain (`LoadersAndPatches.cs`, `AccessoryMerger.cs`)**:
  - Removed the detached off-screen `ChaFileCoordinate.LoadFile` bypass introduced in `v0.11.2` and restored native `OCIChar.LoadClothesFile` (Studio) / `ChaFileCoordinate.LoadFile` Prefix-Postfix-Finalizer (Maker) execution so third-party coordinate hooks (`KKPE`, `Sideloader/UAR`, `MaterialRouter`, `ChaAlphaMask`, `ClothingBlendShape`, `AdvancedLoader`, `DBDE`, etc.) and `ChaControl.ChangeAccessoryParent` always run properly.
  - Preserved the zero-disk-write single-coordinate in-memory Undo snapshot, synchronous `KKABMX.BoneController.ApplyEffects()` restoration (without `NeedsFullRefresh = true`), unified `KKAPI.CharacterApi.OnCoordinateBeingLoaded` dispatch, `MaterialEditBridge` coordinate scoping with `SetTakenSrcAccSlots`, and `MergeCoordinateHac`.
  - Added `AccessoryMerger.IsHeadParentKey` covering all 14 native `ChaAccessoryDefine.CheckPartsOfHead` keys (`hair`, `a_n_head*`, `a_n_face*`, `a_n_ear*`, `a_n_eye*`, `a_n_megane`, `a_n_nose`, `a_n_mouth`) so glasses/nose/mouth accessories are never leaked when hair/head accessories are unchecked.
  - Trimmed trailing empty slots (`>= 20`) when merging coordinates in Replace mode so `showAccessory` shrinks cleanly when switching from high-slot cards to low-slot cards.

---

## [0.11.2] - 2026-12-26

### Performance
- **Single-Pass Offline Coordinate Loading (`LoadersAndPatches.cs`, `AccessoryMerger.cs`, `ExtDataMerger.cs`, `MaterialEditBridge.cs`)**:
  - Replaced the double-pass coordinate load (`OCIChar.LoadClothesFile` followed by a second `Reload` and controller refresh) with a single detached `ChaFileCoordinate.LoadFile` read, in-memory merge, and a single `Reload` + `KKAPI.CharacterApi.OnCoordinateBeingLoaded` pass (skipping model reload entirely on texture/bone-only swaps).
  - Scoped `MaterialEditBridge` capture/restore strictly to the active `CoordinateIndex` and stripped unselected source accessory slots prior to remapping.
  - Added slot-aware `HairAccessoryCustomizer` (`CoordinateHairAccessories`) merging and unified `KKAPI.CharacterApi.OnCoordinateBeingLoaded` dispatch (fixing missed 1-parameter controllers such as `KK_Pushup`).
- **Lightweight In-Memory Coordinate Undo (`LoadersAndPatches.cs`)**:
  - Replaced full-character `SaveCharaFile` undo snapshots (20–50 MB synchronous compression + `DBDE.RefreshBoneList` side effect) on coordinate loads—both partial and full-load passthrough—with zero-disk-write single-coordinate in-memory snapshots.
  - Added per-stage timing logs (`read / snap / merge / ctrl / reload`) for diagnostics.

### Fixed
- **Coordinate ABMX Overwrite & First-Load Skirt Clipping (`AbmxAndBustMerger.cs`, `LoadersAndPatches.cs`)**:
  - Stopped setting `KKABMX.BoneController.NeedsFullRefresh = true` after restoring preserved body bones (which triggered `OnReload(Studio, false)` from `chaFile.extendedData` and wiped newly loaded coordinate-level `cf_d_sk_*` modifiers); replaced with synchronous `ApplyEffects()` plus restarting `OnDataChangedCo()`.
  - Restored native `OCIChar.LoadClothesFile` lifecycle order in Studio partial coordinate loading and Undo: `OnCoordinateBeingLoaded` + preserved bone application → `AssignCoordinate` + array sync → single `Reload` + platform finalize (`GameCompat.KK/KKS.cs`).

---

## [0.11.1] - 2026-12-25

### Fixed
- **Skirt Back-Lifting / Stale DBDE & DBE Contamination (`DynamicBoneDataMerger.cs`, `LoadersAndPatches.cs`)**:
  - Added full domain-aware merging for `DynamicBoneDistributionEditor` (`org.njaecha.plugins.dbde`, `NormalEdits*` / `AccessoryEdits*`) and `DynamicBoneEditor` (`com.deathweasel.bepinex.dynamicboneeditor`, `AccessoryDynamicBoneData`) across Character and Coordinate loads in both Studio and Maker.
  - Cleared stale live `DBDECharaController.DistributionEdits` / `DistributionEditsNotLoaded` entries (and stopped stale coroutines) immediately before character reloads and coordinate loads (including full-load passthrough and Undo), preventing `DBDEHooks.ChangeClothsBotPostfix -> ClothesChanged` from stamping the previous skirt's dynamic bone parameters (e.g. oversized `Radius` / rigid `Stiffness` on rear skirt bones `cf_j_sk_03/04/05_00`) onto newly loaded skirts.
- **Skirt Physics Stabilizer Refactor (`SkirtPhysicsFixer.cs`)**:
  - Removed `cf_d_sk_*` scale-to-one overwriting so vanilla `ShapeBodyInfoFemale` hip/waist/thigh scaling is never disrupted.
  - Removed redundant full-list `cf_hit_*` collider re-injection (now prunes destroyed `null` references only and syncs `KK_Colliders`).
  - Replaced the fixed 8+1 frame blind delay with lightweight 1-frame event-driven convergence (waiting only when `DBDECharaController.IsLoading == true`).

### Changed
- **Aligned KK / KKS Plugin Filenames**: Standardized the Koikatsu build output to `KK_StudioPartialLoad.dll` to match `KKS_StudioPartialLoad.dll` (when upgrading from `v0.11.0` or earlier on KK, remove the old `StudioPartialLoad.dll` from `BepInEx\plugins\`).

---

## [0.11.0] - 2026-12-14

### Added
- **Custom Filter Presets (`PresetManager.cs`)**:
  - Save and load custom checkbox presets as standalone, human-readable UTF-8 `.ini` files under `BepInEx\config\StudioPartialLoad\Presets\Chara\` (19 character options) and `Coord\` (6 coordinate options + 9 clothing parts + Replace/Append mode), directly shareable across KK and KKS.
  - Supports Unicode preset names with automatic filename sanitization, auto-increment naming when left blank, exact active-preset matching highlight, one-click overwrite, folder rescan (`Sync`), and direct Explorer folder open.
- **Dockable Floating Preset Manager Window (`PartialLoadWindow.cs`)**:
  - Added a `Presets` (`预设管理`) toggle button in the main toolbar that opens a clean, single-layer UGUI side floating window smart-docked to the right (auto-flipping left near the screen edge), freely draggable by its title bar/body, synced with main window hide/OFF-state alpha, with 3-second double-click delete confirmation and `InputField` focus hotkey protection (`Ctrl+L`).

---

## [0.10.0] - 2026-12-13

### Added
- **Koikatsu Sunshine (KKS) Dual-Target Support (`KKS_StudioPartialLoad.dll`)**:
  - Introduced an isolated platform compatibility layer (`src/Compat/GameCompat.KK.cs` and `src/Compat/GameCompat.KKS.cs`) with zero `#if` directives in shared core files so KK builds remain physically isolated from KKS code.
  - Updated `build.ps1` with `-Target KK|KKS|All` and `-KksRoot` / `$env:KKS_DIR` support (`.NET 3.5` for KK, `.NET 4.x / Unity 2019.4` for KKS).
  - Full KKS Studio & Maker compatibility with HF Patch plugins (`KKS_ExtensibleSaveFormat`, `KKSAPI`, `MoreAccessories`, `KKS_MaterialEditor v5.0` including `MaterialVectorPropertyList` and `MaterialCubemapPropertyList`, `KKS_OverlayMods`, `KKSABMX`, `KKS_MoreOutfits`, `KKS_Pushup`, `KKS_Colliders`, `KKS_DynamicBoneDistributionEditor`, `KKS_SliderHighlight`, `DragAndDrop.KoikatsuSunshine`, `KKS_CoordinateLoadOption`).
  - Added KKS 4-outfit default bounds (`Plain/Swim/Pajamas/Bathing`), Maker 8-parameter `LoadFileLimited` + `tglChaLoadExtension` toggle guard, `ChaFileAbout` sync under `Info`, and seamless legacy KK character card fallback (`LoadCharaFileKoikatsu`).

### Fixed
- **Coordinate ABMX `version=2` Deserialization Warning**: Updated `AbmxAndBustMerger.FilterCoordinateExtBones` to reuse `KKABMX.Core.BoneController.ReadCoordModifiers` (supporting both `v2` `Dictionary` and `v3` `List<BoneModifier>`) and write filtered coordinate `ABMData` as `version = 3`.
- **Outdoor Shoes False-Positive Reload Warning**: Updated `ClothesMerger.EnsureClothesVisible` to respect `fileStatus.shoesType` so inactive indoor/outdoor shoe slots no longer trigger spurious `clothes kind 7/8 missing` warnings and redundant reloads.
- **Invalid Drop Message Polish**: Simplified the unsupported drag-and-drop status text to remove hardcoded `KK` wording and redundant suffix.

---

## [0.9.11] - 2026-12-13

### Fixed
- **Accessory Slot `[Hair]` Badge Clipping Overflow**: Removed the nested `RectMask2D` inside each accessory slot button (using native `Text` `Wrap + Truncate` with right padding instead) and kept the `[Hair]` badge permanently active with dynamic text updates, fixing a Unity 5.6 `RectMask2D.PerformClipping` culling bug where off-screen `[Hair]` badges floated above the scroll viewport after Undo restored extra accessory slots.

---

## [0.9.10] - 2026-12-12

### Fixed
- **Face-Only Load Eye/Overlay/Material Refresh**: Removed the `ChaControl.Reload` flag override (`noChangeClothes/noChangeBody`) introduced in `0.9.9`, which caused `KKAPI.Chara.CharacterApi.Hooks.ReloadNoAsyncPostHook` to skip `CharacterApi.ReloadChara` (leaving `KoiSkinOverlayX`, `MaterialEditor`, `KKABMX`, and other character controllers unrefreshed on face-only loads). Restored full native KKAPI reload lifecycle while keeping the two-step `SkirtPhysicsFixer` stabilizer active.

---

## [0.9.9] - 2026-12-12

### Changed & Fixed
- **UGUI Disabled-State Readability**: Kept single-layer non-stacked alpha and `100%` opaque enabled state while raising disabled title/body alpha from `0.74` to `0.85` and lifting all disabled text/badge alphas to `>= 0.76`.
- **`SkirtPhysicsFixer` Two-Step Timing & Vanilla Collider Whitelist**:
  - Eliminated duplicate reload triggers via `ChangeCharaPatch` / `LoadClothesFilePatch` `__state` + `LoadInProgress` guards.
  - Restricted body collider collection strictly to vanilla `cf_hit_*` / `cm_hit_*` colliders (preventing third-party colliders from being bound to skirts).
  - Updated Stage 1 to wait at least 8 frames and poll `DBDECharaController.IsLoading == false` (up to 20 frames), then split execution across two frames (Frame N syncs `KK_Colliders` -> `yield return null` so `LateUpdate()` runs -> Frame N+1 rebuilds only drifted/abnormal skirt `DynamicBone` chains without resetting healthy skirts).
- **Build & Code Slimming**: Removed 278 lines of obsolete IMGUI/legacy dead code and enabled `/filealign:512` in `build.ps1` (`-16 KB` DLL size).

---

## [0.9.7 – 0.9.8] - 2026-12-11 – 2026-12-12

### Added & Changed
- **Pure-Code UGUI Rewrite (`PartialLoadWindow.cs`)**: Completely replaced Unity IMGUI with a dedicated `DontDestroyOnLoad` `Canvas` (`ScreenSpaceOverlay`, `sortingOrder = 1001`, `CanvasScaler`, `GraphicRaycaster`), eliminating `GUI.matrix`/`GUI.skin` cross-plugin interference, 2K 1px line jitter, and `Input.ResetInputAxes()` camera-drag interruptions. Added per-`Text` `XUnity.AutoTranslator` UGUI exemption and flat charcoal styling.
- **Studio Skirt Physics Stabilizer (`SkirtPhysicsFixer.cs`)**: Added zero-per-frame-overhead post-reload skirt `DynamicBone` recovery and `Performancer` wake-up for repeated card swaps in CharaStudio.
- **3D Model Contour Highlighting (`ContourHighlighter.cs`)**: Added real-time mesh outline highlighting when hovering clothing parts or accessory slots in both Maker and Studio (read-only shader resource extraction from `KK_SliderHighlight` in Studio, pooled materials, automatic restore on `ScreenshotManager.OnPreCapture`).
- **Lightweight Per-Slot Accessory Removal & In-Memory Undo**: Replaced full-card `SaveCharaFile` + `Reload` removal with instant per-slot `ChangeAccessory(slot, 120, ...)` cleanup and zero-disk-write in-memory undo snapshots.

---

## [0.9.1 – 0.9.6] - 2026-12-07 – 2026-12-10

### Added & Changed
- **19-Option Character & 6-Option Coordinate Architecture**:
  - Split character body base into `Base Body`, `Height+Head`, and `Base Skin`.
  - Split coordinate bones into `Body Bone` and `Cloth Bone` with live-memory `KKABMX.BoneController` + `ABMXStateSync.OutfitSyncController` snapshots.
- **Headmod-Safe Face Material Migration**: When `Base Face` is unchecked and `Face Mat` is checked, unconditionally preserves target head UV-bound textures and transfers only shader/scalar/color/keyword and UV-independent detail textures to live target skin materials.
- **Non-Destructive Coexistence & Auto-Yielding Drag-and-Drop**: Removed Harmony unpatching of third-party plugins; `DragDropManager` automatically detects external `DragAndDrop` at `Start()` and silently yields without exposing compatibility toggles in `F1`.
- **MoreAccessories High-Slot Guard**: Added `PreExpandForCoordinateCard` even when partial load is disabled to prevent `IndexOutOfRangeException` on 20–100+ slot coordinate cards.
- **Zero-Pollusion Byte-Stream Sex Sniffer**: Replaced `ChaFileControl` instantiation with direct byte-stream scanning for `0xA3 's' 'e' 'x'`.

---

## [0.9.0] - 2026-12-06

### Added
- **Built-In Native Win32 Drag-and-Drop (`DragDropManager.cs`)**: Standalone `WH_GETMESSAGE` + `WM_DROPFILES` drop engine supporting Character, Coordinate, Studio Scene (`Shift` to Import), and Pose cards in Maker & Studio.
- **Zero-Copy Streaming Card Sniffer**: Walks PNG chunks directly to `IEND` to identify cards in `< 1 ms` (even 400 MB+ Studio scenes).
- **Unified Coordinate Tab & True Append Mode**: Automatic hair-accessory protection and genuine `Replace / Append to Free Slots` mode with `MaterialEditor` slot remapping.
- **Optional Hover Tooltips**: Dynamic bottom-bar hover descriptions (`F1 → ShowHoverTooltips`).
- **Author & Package Identity**: Added `Starimline` assembly metadata and plugin GUID `com.starimline.partialload`.

### Changed & Fixed
- **Unified Maker & Studio Loading Pipeline**: Shared single-pass `LoadCharaFile` merge engine across Maker and Studio.
- **Full `KK_MoreOutfits` Multi-Outfit Compatibility**: Expands/trims coordinates `7..N`, propagates hair accessories and `KSOX` overlays across all outfits, and prevents `BreastPhysicsController` `KeyNotFoundException` on extra outfits.

---

## [0.8.0] - 2026-12-05

### Added
- Deep character decoupling across `KKABMX`, `KSOX` (`TexType` split + `_TextureID_` remapping), `Clothes/Accessories`, and `MaterialEditor`, plus 5 smart presets and invert buttons.

### Fixed
- Pushup 1-frame coroutine race, non-UAR `CardWriteEvent` suppression, and compact dark UI layout.

---

## [0.7.0] - 2026-12-05

### Changed
- Modularized source into `src/*.cs` components; added Studio 1-level undo, `MoreAccessories` 20+ slot XML merging, `MaterialEditor` slot remapping, and cross-sex protection on `Info` loads.

---

## [0.5.0] - Early Development

- Added Character Maker hooks (`LoadFileLimited` / `ChaFileCoordinate.LoadFile`), `KKABMX` face/body split, and `MoreAccessories` `showAccessory` capacity guard.

---

## [0.1.0] - Initial Prototype

- Initial Studio partial loading prototype (`OCIChar.ChangeChara` & `OCIChar.LoadClothesFile` hooks) with hair-accessory slot lock.
