# Studio Partial Load (`KK_StudioPartialLoad`)

**Author**: Starimline  
**Version**: `0.9.10` (Pre-1.0 Release)  
**Plugin GUID**: `com.starimline.partialload`  
**Target Game**: Koikatsu / Koikatu (`Unity 5.6.2f1`, BepInEx 5.x, **not** KKS) — supports both **CharaStudio** and **Character Maker**  
**License**: [GNU GPL v3.0](LICENSE)

---

## Overview / 简介

**Studio Partial Load** is a fine-grained partial card loader, pure-code UGUI panel, and standalone Win32 drag-and-drop plugin for Koikatsu (`CharaStudio` & `Character Maker`).  
**Studio Partial Load** 是一款适用于《恋活 / Koikatsu》CharaStudio 与 Character Maker 的高精度卡片部分读取、纯代码 UGUI 面板与内置拖拽插件：

### 1. 19-Option Deep Character Partial Load / 人物卡 19 项深度解耦
- **Base / 基础形态 (6)**：
  - `Base Face`（基础脸型）、`Base Body`（基础体型，含 `Pushup` / `BreastPhysics` / `UncensorSelector`）、`Height+Head`（身高头大与骨架类型）、`Base Skin`（基础肤色/肤质/光泽/线条）、`Base Hair`（基础头发）、`Info`（角色信息，自动锁定原性别防跨性别崩溃）。
- **Clothes & Accessories / 服装与饰品 (4)**：
  - `Clothes`（服装本体）、`Cloth Ov`（`KCOX` 服装贴图）、`Cloth Acc`（服装饰品）、`Hair Acc`（头发/头部饰品，含 `MoreAccessories` 20+ 槽与 `HairAccessoryCustomizer`），完整支持 `MoreOutfits` 额外套装（7..N）。
- **Skin & Eye Overlays (`KSOX`) / 皮肤与眼贴图 (3)**：
  - 按 `TexType` 精确拆分为 `Face Ov`（脸部/眉毛）、`Body Ov`（身体）、`Eye Ov`（瞳孔/眼线），自动处理 `_TextureID_` 冲突重映射。
- **Bones (`KKABMX` / `BonerStateSync`) & Materials (`MaterialEditor`) / 骨骼与材质 (6)**：
  - 骨骼三通道：`Face Bone`（脸部骨骼）、`Body Bone`（纯净身体骨骼）、`Cloth Bone`（裙摆 `cf_d_sk*` / 丝带 / 服饰骨骼）；
  - 材质三通道：`Face Mat`（脸皮材质，未勾选「基础脸型」时自动保留目标角色全部脸部 UV 贴图，跨头模安全迁移着色器质感）、`Eye Mat`（眼睛材质）、`Body Mat`（身体材质）。
- **5 Contamination-Free Presets / 5 大防串味预设**：
  - `仅换脸` / `仅换体型` / `仅换体肤材质` / `仅换发` / `仅换装`，并附全选/反选快捷按钮（全选时零开销直通原版读取）。

### 2. 6-Option Unified Coordinate Partial Load & Granular Slot Manager / 服装卡 6 项统一读取与槽位管理
- **6 Unified Channels / 6 项统一选项**：`Clothes`（服装本体）、`Cloth Ov`（服装贴图）、`Cloth Acc`（服装饰品）、`Hair Acc`（头发饰品，取消勾选自动保护当前发饰）、`Body Bone`（服装卡身体骨骼，取消可保护原身材与防脚骨叠加）、`Cloth Bone`（服装/裙摆骨骼），读卡前直接快照实时内存 `BoneController` 与 `BonerStateSync`。
- **Detailed Split Panel / 细分双栏面板**：
  - 支持 **9 个服装部位**单独勾选与 **MoreAccessories 20+ 饰品槽位**逐槽控制（内置右对齐黄色 `[发饰]` 标签）；
  - 支持 **`覆盖` / `追加空槽`** 两种饰品模式（自动扩容 `showAccessory` 并重映射 `MaterialEditor` 槽号）；
  - 支持 **3D 模型轮廓高亮**（悬停服装部位或饰品槽位时在角色模型上实时高亮对应网格，截图前自动隐藏）；
  - 支持 **单行 `×` 轻量移除**、`移除选中(N)`、`清空全部`（3 秒二次确认）与**纯内存单槽撤销**（零整卡重载、瞬时生效）。

### 3. Pure-Code UGUI Panel / 纯代码 UGUI 极简扁平界面
- Completely detached from Unity IMGUI (`0` `OnGUI`, `0` `Input.ResetInputAxes()`): camera orbit drags crossing the panel are never interrupted, while clicks/scrolls inside the panel cleanly block the camera via native `EventSystem` + `GraphicRaycaster`.
- Minimal flat charcoal palette: `100%` opaque when enabled, single-layer `85%` translucent with high-contrast text when disabled (zero double-layered alpha stacking).
- CN / EN bilingual UI, bottom-bar hover tooltips, draggable title & blank background, bottom-right resize handle, and automatic `XUnity.AutoTranslator` UGUI text exemption.

### 4. Non-Destructive Coexistence & Studio Skirt Physics Fixer / 无损共存与裙摆物理自愈
- **Built-In Win32 Drag-and-Drop**: Supports dragging Character, Coordinate, Studio Scene (`Shift` to Import), and Pose cards with `< 1 ms` streaming PNG header sniffing. Automatically yields silently if external `DragAndDrop` is installed (zero Harmony unpatching, zero extra config toggles).
- **Studio Skirt Physics Self-Healing (`SkirtPhysicsFixer`)**: Two-step post-reload stabilizer waiting for `DBDE` and `KK_Colliders.LateUpdate()`, whitelisting vanilla `cf_hit_*` / `cm_hit_*` colliders, and rebuilding only drifted/abnormal skirt `DynamicBone` chains without disturbing healthy skirts.
- **MoreAccessories 20+ Slot Guard**: Pre-expands `showAccessory` even when partial load is toggled OFF to prevent `IndexOutOfRangeException` on high-slot coordinate cards.

---

## Requirements & Installation / 依赖与安装

### Requirements
- **Koikatsu / Koikatu** (`Unity 5.6.2f1`, **not** Koikatsu Sunshine)
- **BepInEx 5.x**
- **KKAPI** (`ModdingAPI`) & **KK_BepisPlugins** (`ExtensibleSaveFormat`)
- Optional / Supported plugins: `MoreAccessories`, `MaterialEditor`, `KKABMX`, `ABMXStateSync`, `OverlayMods (KSOX/KCOX)`, `MoreOutfits`, `Pushup`, `UncensorSelector`, `HairAccessoryCustomizer`, `KK_Colliders`, `DBDE`, `SliderHighlight`, `CoordinateLoadOption`, `DragAndDrop`

### Installation
1. Download `KK_StudioPartialLoad_v0.9.10.zip` from [Releases](https://github.com/starimline/KK_StudioPartialLoad/releases) and extract it into your Koikatsu game root directory (or place `StudioPartialLoad.dll` directly into `BepInEx\plugins\`).
2. Launch **CharaStudio** or **Koikatu (Maker)** and press **`Ctrl + L`** to toggle the panel.

### Configuration (`F1` Plugin Settings)
All settings live under a clean 5-item **`General`** section:
- `Enabled` — Enable/disable partial loading (native passthrough when OFF)
- `ToggleKey` — Hotkey to open/hide the panel (default `Ctrl + L`)
- `Language` — UI language (`CN` / `EN`)
- `ShowHoverTooltips` — Show concise hover descriptions in the footer bar
- `ShowContourHighlight` — Highlight hovered clothing parts or accessory slots on the 3D model

---

## Building from Source / 从源码编译

Requires Windows **`.NET Framework 3.5`** (`csc.exe`) and Koikatsu game assemblies:

```powershell
powershell -ExecutionPolicy Bypass -File ".\build.ps1" -GameRoot "C:\Path\To\Koikatu"
```

You can also set `$env:KOIKATU_DIR = "C:\Path\To\Koikatu"` (or place the repo two levels below the game root) and run `.\build.ps1` directly. Add `-Install` to copy the compiled `StudioPartialLoad.dll` into `BepInEx\plugins\` when the game is closed.

---

## Changelog & License

- See [CHANGELOG.md](CHANGELOG.md) for full version history.
- Licensed under the [GNU General Public License v3.0](LICENSE). Copyright (c) 2026 Starimline.
