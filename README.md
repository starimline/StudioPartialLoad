# Studio Partial Load

适用于《恋活 / Koikatsu》与《恋活 Sunshine / Koikatsu Sunshine》**CharaStudio** 与 **Character Maker** 的高精度卡片部分读取与拖拽插件。  
A fine-grained partial card loader and built-in drag-and-drop plugin for **Koikatsu (KK)** and **Koikatsu Sunshine (KKS)** (`CharaStudio` & `Character Maker`).

[中文](#中文) | [English](#english) | [Releases](https://github.com/starimline/StudioPartialLoad/releases) | [Changelog](CHANGELOG.md)

---

## 中文

### 简介与核心功能

在 Studio 或捏人界面读入/拖入人物卡与服装卡时，按勾选项目精确替换目标部位，避免误改原角色的身材、发饰、骨骼、贴图或材质：

- **KK / KKS 双端支持**：独立适配 Koikatsu 与 Koikatsu Sunshine（含 HF Patch 全套插件），在 KKS 中可直接部分读取 KKS 卡与旧 KK 卡。
- **人物卡 19 项细分读取**：独立拆分基础形态、服装与饰品、皮肤/眼贴图（KSOX）、骨骼（ABMX / StateSync）与材质（MaterialEditor），内置「仅换脸 / 仅换身体 / 仅换体肤材质 / 仅换发 / 仅换装」5 大预设。
- **服装卡 6 项读取与槽位管理**：一键换装保发饰、按 9 个服装部位与 20+ 饰品槽位精细控制，支持「覆盖 / 追加空槽」、悬停 3D 模型轮廓高亮、单槽瞬时移除与撤销。
- **自定义勾选预设**：支持将常用的人物卡（19 项）或服装卡（6 项 + 9 部位 + 覆盖/追加模式）组合保存为独立 `.ini` 配置文件（位于 `BepInEx\config\StudioPartialLoad\Presets\`），通过右侧独立浮窗一键读取、覆盖、删除与跨端分享（KK / KKS 通用）。
- **独立扁平 UI 与双语切换**：中/英双语界面，不干扰视角拖动，关闭总开关时半透明退让并直通游戏原版读取。
- **内置拖拽与多插件兼容**：未安装 [DragAndDrop](https://github.com/IllusionMods/DragAndDrop) 时自动接管拖卡（支持人物/服装/场景/姿势卡，按住 `Shift` 拖入导入场景），已安装时自动静默退让；兼容 `MoreAccessories`、`MoreOutfits`、`ABMX`、`MaterialEditor`（含 v5.0）、`OverlayMods`、`Pushup` 等常见插件。

![中文界面预览](docs/preview_cn.png)

### 面板选项说明

#### 人物卡（19 项）

| 分组 | 选项 | 作用 |
|---|---|---|
| **基础形态** | **基础脸型** | 脸型、五官、妆容与原版眼睛滑条 |
| | **基础体型** | 躯干、四肢、胸部滑条、Pushup、乳摇与 Uncensor 体模 |
| | **身高头大** | 身高、头大与骨架类型 |
| | **基础肤色** | 肤质、肤质强度、主/副肤色、皮肤光泽与细节线条 |
| | **基础头发** | 前后侧呆毛发型、发色与头发材质 |
| | **角色信息** | 姓名、性格与声线（自动保留原性别防崩溃） |
| **服装与饰品** | **服装本体** | 全套衣服本体与服装材质（不含饰品） |
| | **服装贴图** | KCOX 服装自定义贴图与印花 |
| | **服装饰品** | 非头发/头部饰品及对应材质（支持 20+ 槽位） |
| | **头发饰品** | 头发/头部挂点饰品、材质与 HAC 配色 |
| **皮肤与眼贴图** | **脸部贴图** | KSOX 脸部与眉毛皮肤贴图 |
| | **身体贴图** | KSOX 身体皮肤贴图、纹身与晒痕 |
| | **眼睛贴图** | KSOX 瞳孔与眼线贴图 |
| **骨骼与材质** | **脸部骨骼** | ABMX 头部与五官相关骨骼调整 |
| | **身体骨骼** | ABMX / StateSync 躯干、四肢、胸部、脚部等身体骨骼 |
| | **服装骨骼** | ABMX / StateSync 裙摆、丝带与服饰/饰品骨骼 |
| | **脸皮材质** | MaterialEditor 脸皮材质（未勾选基础脸型时自动保留原头 UV 贴图，跨头模安全迁移质感） |
| | **眼睛材质** | MaterialEditor 瞳孔、眼白、睫毛与眼线材质 |
| | **身体材质** | MaterialEditor 身体皮肤与指甲材质 |

#### 服装卡（6 项 + 细分）

| 选项 | 作用 |
|---|---|
| **服装本体** | 替换当前套装衣服与材质（展开「细分」可按 9 部位单选） |
| **服装贴图** | 替换 KCOX 服装贴图 |
| **服装饰品** | 替换或追加非发饰饰品及对应材质 |
| **头发饰品** | 取消勾选即可自动保留当前发饰，跳过服装卡自带发饰 |
| **身体骨骼** | 服装卡附带的身体骨骼；取消勾选可保护原身材与防脚骨叠加 |
| **服装骨骼** | 服装卡附带的裙摆、丝带与服饰/饰品骨骼 |
| **细分面板** | 9 服装部位逐项开关 + 20+ 饰品槽位逐槽保留/覆盖、`×` 单槽移除、批量移除与清空 |

### 安装与使用

1. **环境依赖**：
   - **Koikatsu (KK)**：BepInEx 5.x、[KKAPI](https://github.com/IllusionMods/IllusionModdingAPI)、[KK_BepisPlugins](https://github.com/IllusionMods/BepisPlugins)。
   - **Koikatsu Sunshine (KKS)**：BepInEx 5.x、[KKSAPI](https://github.com/IllusionMods/IllusionModdingAPI)、[KKS_BepisPlugins](https://github.com/IllusionMods/BepisPlugins)（HF Patch 已内置）。
2. 从 [Releases](https://github.com/starimline/StudioPartialLoad/releases) 按游戏版本下载对应压缩包并解压至游戏根目录：
   - KK：`KK_StudioPartialLoad_vX.Y.Z.zip`（含 `BepInEx\plugins\KK_StudioPartialLoad.dll`；若从 `v0.11.0` 及更早版本升级，请先移除旧的 `StudioPartialLoad.dll` 以防同 GUID 冲突）
   - KKS：`KKS_StudioPartialLoad_vX.Y.Z.zip`（含 `BepInEx\plugins\KKS_StudioPartialLoad.dll`）
3. 启动 **CharaStudio** 或 **Character Maker**，按 **`Ctrl + L`** 打开/隐藏面板，点击左上角开启总开关即可生效。
4. 按 **`F1`** 可在 `Studio Partial Load` 中调整总开关、快捷键、界面语言（`CN` / `EN`）、底栏悬停提示与 3D 轮廓高亮。

---

## English

### Overview & Features

Selectively load parts of Character or Coordinate cards in **CharaStudio** and **Character Maker** without overwriting your character's body, hair accessories, bones, overlays, or materials:

- **KK & KKS Dual Support**: Native builds for both Koikatsu and Koikatsu Sunshine (including full HF Patch compatibility), with seamless partial loading of both KKS and legacy KK cards in KKS.
- **19-Option Character Partial Load**: Independently toggle base face/body/height/skin/hair/info, clothes & accessories, KSOX overlays, ABMX / StateSync bones, and MaterialEditor shaders, plus 5 one-click presets (`Face`, `Body`, `Skin Mat`, `Hair+Acc`, `Outfit`).
- **6-Option Coordinate Load & Slot Manager**: Keep hair accessories automatically, pick from 9 clothing parts and 20+ accessory slots, switch between `Replace` and `Append`, hover for 3D model contour highlights, and remove or undo individual accessory slots instantly.
- **Custom Filter Presets**: Save custom Character (19 options) or Coordinate (6 options + 9 parts + Replace/Append mode) selections as standalone `.ini` files (`BepInEx\config\StudioPartialLoad\Presets\`), with a dockable side preset manager for one-click apply, overwrite, delete, and KK/KKS sharing.
- **Clean Flat UI (CN / EN)**: Non-intrusive panel that never interrupts camera drags; turns translucent when toggled OFF and passes loads directly through to the game.
- **Built-In Drag-and-Drop & Plugin Compatibility**: Handles Character, Coordinate, Scene (`Shift` to import), and Pose drops automatically when standalone [DragAndDrop](https://github.com/IllusionMods/DragAndDrop) is not installed, and yields silently when it is. Compatible with `MoreAccessories`, `MoreOutfits`, `ABMX`, `MaterialEditor` (including v5.0), `OverlayMods`, `Pushup`, and more.

![English UI Preview](docs/preview_en.png)

### Option Reference

#### Character Card (19 Options)

| Group | Option | Description |
|---|---|---|
| **Base** | **Base Face** | Facial shape, features, makeup, and vanilla eye sliders |
| | **Base Body** | Torso, limbs, bust sliders, Pushup, breast physics, and Uncensor body |
| | **Height+Head** | Body height, head size, and skeleton type |
| | **Base Skin** | Skin type, detail strength, main/sub colors, gloss, and detail lines |
| | **Base Hair** | Base hair parts, colors, and hair materials |
| | **Info** | Name, personality, and voice (preserves current sex) |
| **Clothes & Acc** | **Clothes** | Clothing pieces and clothing materials (excluding accessories) |
| | **Cloth Ov** | KCOX custom clothing overlays |
| | **Cloth Acc** | Non-hair accessories and materials (supports 20+ slots) |
| | **Hair Acc** | Hair/head accessories, materials, and HAC colors |
| **Overlays (KSOX)** | **Face Ov** | Face and eyebrow skin overlays |
| | **Body Ov** | Body skin overlays, tattoos, and tanlines |
| | **Eye Ov** | Iris and eyeline overlays |
| **Bones & Materials** | **Face Bone** | ABMX head and facial bone modifiers |
| | **Body Bone** | ABMX / StateSync torso, limb, bust, and foot bone modifiers |
| | **Cloth Bone** | ABMX / StateSync skirt, ribbon, and outfit/accessory bones |
| | **Face Mat** | MaterialEditor face shaders (preserves target UV textures when `Base Face` is OFF for headmod safety) |
| | **Eye Mat** | MaterialEditor iris, sclera, eyelash, and eyeline shaders |
| | **Body Mat** | MaterialEditor body skin and nail shaders |

#### Coordinate Card (6 Options + Detail)

| Option | Description |
|---|---|
| **Clothes** | Overwrite clothing pieces and materials (expand `Detail` to toggle individual parts) |
| **Cloth Ov** | Overwrite KCOX clothing overlays |
| **Cloth Acc** | Replace or append non-hair accessories and sync their materials |
| **Hair Acc** | Uncheck to keep existing hair accessories and skip hair accessories from the card |
| **Body Bone** | Coordinate body bone modifiers; uncheck to protect body proportions and heel rigs |
| **Cloth Bone** | Coordinate skirt, ribbon, and accessory bone modifiers |
| **Detail Panel** | Per-part toggle for 9 clothing slots + per-slot keep/overwrite, `×` instant remove, batch remove, and clear all |

### Installation & Usage

1. **Requirements**:
   - **Koikatsu (KK)**: BepInEx 5.x, [KKAPI](https://github.com/IllusionMods/IllusionModdingAPI), and [KK_BepisPlugins](https://github.com/IllusionMods/BepisPlugins).
   - **Koikatsu Sunshine (KKS)**: BepInEx 5.x, [KKSAPI](https://github.com/IllusionMods/IllusionModdingAPI), and [KKS_BepisPlugins](https://github.com/IllusionMods/BepisPlugins) (included in HF Patch).
2. Download the matching package from [Releases](https://github.com/starimline/StudioPartialLoad/releases) and extract it to your game root folder:
   - KK: `KK_StudioPartialLoad_vX.Y.Z.zip` (`BepInEx\plugins\KK_StudioPartialLoad.dll`; when upgrading from `v0.11.0` or earlier, remove the legacy `StudioPartialLoad.dll` to avoid duplicate GUID conflicts)
   - KKS: `KKS_StudioPartialLoad_vX.Y.Z.zip` (`BepInEx\plugins\KKS_StudioPartialLoad.dll`)
3. Start **CharaStudio** or **Character Maker**, press **`Ctrl + L`** to toggle the window, and enable the master switch.
4. Press **`F1`** to configure the hotkey, UI language (`CN` / `EN`), hover tooltips, and 3D contour highlighting.

### Building from Source

Requires Windows `.NET Framework 3.5` (for KK) and/or `.NET Framework 4.x` (for KKS) `csc.exe`:

```powershell
# Build KK (outputs KK_StudioPartialLoad.dll)
powershell -ExecutionPolicy Bypass -File ".\build.ps1" -Target KK -GameRoot "C:\Path\To\Koikatu"

# Build KKS (outputs KKS_StudioPartialLoad.dll)
powershell -ExecutionPolicy Bypass -File ".\build.ps1" -Target KKS -KksRoot "C:\Path\To\KoikatuSunshine"

# Build both KK & KKS
powershell -ExecutionPolicy Bypass -File ".\build.ps1" -Target All -GameRoot "C:\Path\To\Koikatu" -KksRoot "C:\Path\To\KoikatuSunshine"
```

---

## Credits / 致谢与参考

- **[DragAndDrop](https://github.com/IllusionMods/DragAndDrop)** by [Keelhauled](https://github.com/Keelhauled) & IllusionMods — built-in drag-and-drop workflow reference and automatic coexistence / 内置拖拽交互参考与共存设计。
- **[IL_SliderHighlight](https://github.com/ManlyMarco/IL_SliderHighlight)** by [ManlyMarco](https://github.com/ManlyMarco) — 3D hover contour highlight integration / 悬停 3D 模型轮廓高亮集成与着色器复用。
- **[KK_CoordinateLoadOption](https://github.com/jim60105/KK)** by [jim60105](https://github.com/jim60105) — partial coordinate loading inspiration / 服装卡局部读取设计参考。

## License

Licensed under the [GNU General Public License v3.0](LICENSE). Copyright (c) 2026 Starimline.
