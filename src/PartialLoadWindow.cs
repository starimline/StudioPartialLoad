using System;
using System.Collections.Generic;
using Studio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StudioPartialLoad
{
    /// <summary>
    /// v0.9.7 纯代码 UGUI（独立 Canvas，极简灰底扁平风）前端面板（by Starimline）：
    /// - 彻底脱离 IMGUI 管线（零 OnGUI、零 GUI.matrix/skin 污染、零 1px 点采样硬线框抖动）；
    /// - 零 Input.ResetInputAxes() 强拦截，完全交由原生 UGUI EventSystem + GraphicRaycaster 处理遮挡，
    ///   窗外按住鼠标拖动视角滑过插件窗口不中断，窗内操作正常阻断底层镜头；
    /// - 标题栏与窗口空白背景均可平滑拖拽，按钮/滚动区/缩放柄不抢拖拽；sortingOrder = 1001；
    /// - 风格 B 极简灰底扁平配色（近 Material Editor 中性炭灰底色、去边框线纯色块层次）；
    /// - 支持 CN / EN 双语、人物卡 19 项 4 分组 + 5 预设、服装卡 6 项 + 9 部位 + MoreAccessories 20+ 槽位、
    ///   内置右对齐黄色 [发饰] 标签、单行 × 移除、移除选中(N)、清空全部、轻量单槽撤销及 3D 模型轮廓高亮。
    /// </summary>
    internal static class PartialLoadWindow
    {
        private const int CanvasSortingOrder = 1001;
        private const float MinWinWidth = 460f;
        private const float MaxWinWidth = 1400f;
        private const float MinPanelHeight = 160f;
        private const float MaxPanelHeight = 560f;
        private const float PresetWinWidth = 276f;
        private const float PresetDockGap = 10f;
        private const float PresetListHeight = 200f;

        private static readonly Color ColInputBg = new Color(28f / 255f, 28f / 255f, 31f / 255f, 1f);
        private static readonly Color ColInputBgOff = new Color(28f / 255f, 28f / 255f, 31f / 255f, 0.45f);
        private static readonly Color ColInputBorder = new Color(92f / 255f, 96f / 255f, 108f / 255f, 1f);
        private static readonly Color ColPresetActive = new Color(66f / 255f, 118f / 255f, 166f / 255f, 1f);
        private static readonly Color ColPresetActiveHover = new Color(78f / 255f, 136f / 255f, 190f / 255f, 1f);

        // ===== 风格 B：极简灰底扁平配色（方案 B：开启 100% 全不透明 + 关闭单层统一半透明去饱和） =====
        // 开启态：全部底色 100% 不透明（alpha = 1.0f），绝不透出背后角色与坐标轴
        private static readonly Color ColWinBg = new Color(45f / 255f, 45f / 255f, 48f / 255f, 1f);
        private static readonly Color ColTitleBg = new Color(58f / 255f, 58f / 255f, 62f / 255f, 1f);
        private static readonly Color ColSubBg = new Color(36f / 255f, 36f / 255f, 39f / 255f, 1f);

        // 关闭态：标题栏与底板同为单层 0.85f 半透明，去内层背景叠色；其余控件适度提亮保可读，仅顶部开关清晰高亮
        private static readonly Color ColWinBgOff = new Color(38f / 255f, 38f / 255f, 41f / 255f, 0.85f);
        private static readonly Color ColTitleBgOff = new Color(48f / 255f, 48f / 255f, 52f / 255f, 0.85f);
        private static readonly Color ColOffBtn = new Color(76f / 255f, 76f / 255f, 82f / 255f, 0.30f);
        private static readonly Color ColOffBtnHover = new Color(92f / 255f, 92f / 255f, 98f / 255f, 0.38f);
        private static readonly Color ColOffPillOn = new Color(104f / 255f, 108f / 255f, 116f / 255f, 0.42f);
        private static readonly Color ColOffRemove = new Color(98f / 255f, 72f / 255f, 74f / 255f, 0.34f);

        private static readonly Color ColEnableOn = new Color(47f / 255f, 138f / 255f, 87f / 255f, 1f);
        private static readonly Color ColEnableOnHover = new Color(56f / 255f, 159f / 255f, 101f / 255f, 1f);
        private static readonly Color ColEnableOff = new Color(52f / 255f, 54f / 255f, 60f / 255f, 0.94f);
        private static readonly Color ColEnableOffHover = new Color(68f / 255f, 72f / 255f, 80f / 255f, 0.98f);
        private static readonly Color ColEnableOffBorder = new Color(178f / 255f, 188f / 255f, 204f / 255f, 0.95f);

        private static readonly Color ColTabOn = new Color(71f / 255f, 123f / 255f, 184f / 255f, 1f);
        private static readonly Color ColTabOnHover = new Color(82f / 255f, 138f / 255f, 202f / 255f, 1f);
        private static readonly Color ColTabOff = new Color(72f / 255f, 72f / 255f, 77f / 255f, 1f);
        private static readonly Color ColTabOffHover = new Color(86f / 255f, 86f / 255f, 92f / 255f, 1f);

        private static readonly Color ColSmall = new Color(80f / 255f, 80f / 255f, 86f / 255f, 1f);
        private static readonly Color ColSmallHover = new Color(96f / 255f, 96f / 255f, 104f / 255f, 1f);

        private static readonly Color ColWarn = new Color(150f / 255f, 104f / 255f, 36f / 255f, 1f);
        private static readonly Color ColWarnHover = new Color(173f / 255f, 121f / 255f, 43f / 255f, 1f);

        private static readonly Color ColRemove = new Color(108f / 255f, 48f / 255f, 52f / 255f, 1f);
        private static readonly Color ColRemoveHover = new Color(138f / 255f, 58f / 255f, 63f / 255f, 1f);
        private static readonly Color ColRemoveDisabled = new Color(70f / 255f, 52f / 255f, 54f / 255f, 1f);
        private static readonly Color ColDanger = new Color(168f / 255f, 46f / 255f, 52f / 255f, 1f);
        private static readonly Color ColDangerHover = new Color(194f / 255f, 56f / 255f, 62f / 255f, 1f);

        private static readonly Color ColPillOn = new Color(61f / 255f, 115f / 255f, 158f / 255f, 1f);
        private static readonly Color ColPillOnHover = new Color(72f / 255f, 133f / 255f, 181f / 255f, 1f);
        private static readonly Color ColPillOff = new Color(69f / 255f, 69f / 255f, 74f / 255f, 1f);
        private static readonly Color ColPillOffHover = new Color(82f / 255f, 82f / 255f, 88f / 255f, 1f);

        private static readonly Color ColTextWhite = new Color(0.96f, 0.96f, 0.97f, 1f);
        private static readonly Color ColTextMuted = new Color(0.67f, 0.67f, 0.70f, 1f);
        private static readonly Color ColTextHeader = new Color(0.73f, 0.73f, 0.77f, 1f);
        private static readonly Color ColTextStatus = new Color(0.80f, 0.80f, 0.84f, 1f);
        private static readonly Color ColTextTip = new Color(0.66f, 0.88f, 0.98f, 1f);
        private static readonly Color ColTextRemove = new Color(0.98f, 0.89f, 0.89f, 1f);
        private static readonly Color ColTextOffStrong = new Color(0.88f, 0.88f, 0.92f, 0.90f);
        private static readonly Color ColTextOffMuted = new Color(0.82f, 0.82f, 0.86f, 0.84f);
        private static readonly Color ColTextOffDim = new Color(0.74f, 0.74f, 0.78f, 0.76f);
        private static readonly Color ColTextTipOff = new Color(0.72f, 0.90f, 0.98f, 0.86f);
        private static readonly Color ColBadgeOn = new Color(244f / 255f, 211f / 255f, 106f / 255f, 1f);
        private static readonly Color ColBadgeOff = new Color(152f / 255f, 138f / 255f, 88f / 255f, 1f);
        private static readonly Color ColBadgeDisabled = new Color(214f / 255f, 198f / 255f, 138f / 255f, 0.78f);
        private static readonly Color ColScrollTrack = new Color(30f / 255f, 30f / 255f, 33f / 255f, 1f);
        private static readonly Color ColScrollThumb = new Color(102f / 255f, 102f / 255f, 110f / 255f, 1f);
        private static readonly Color ColScrollTrackOff = new Color(30f / 255f, 30f / 255f, 33f / 255f, 0.28f);
        private static readonly Color ColScrollThumbOff = new Color(110f / 255f, 110f / 255f, 118f / 255f, 0.38f);

        // ===== 状态字段 =====
        private static bool _open;
        private static bool _boundsInit;
        private static bool _detailed;
        private static float _winX = 300f;
        private static float _winY = 180f;
        private static float _winWidth = 640f;
        private static float _panelHeight = 260f;
        private static float _clearConfirmUntil;
        private static string _activeHoverTip = "";
        private static string _lastLang = "";
        private static string _lastStatusKey = "";

        // 槽位数据缓存
        private static int _slotCacheCharId;
        private static int _slotCacheCoordType = -1;
        private static int _slotCacheCount;
        private static float _slotCacheNextRefresh;
        private static string _slotCacheLang = "";
        private static string[] _slotCacheNames;
        private static bool[] _slotCacheIsHair;
        private static bool[] _slotCacheIsEmpty;

        // 悬停 3D 轮廓高亮追踪
        private static int _hoveredTargetKind = ContourHighlighter.TargetNone;
        private static int _hoveredTargetIndex = -1;

        // ===== UGUI 对象引用 =====
        private static GameObject _canvasGo;
        private static RectTransform _winRect;
        private static Font _font;

        // XUnity.AutoTranslator UGUI 豁免反射缓存（防止 EnableUGUI=True 改写本面板文字/字号）
        private static bool _xuatResolved;
        private static object _xuatDefault;
        private static System.Reflection.MethodInfo _xuatIgnoreMethod;

        private static Image _titleBg;
        private static Image _bodyBg;
        private static Text _titleText;
        private static BtnRef _btnEnable;
        private static GameObject _enableBorderGo;
        private static BtnRef _btnTabChara;
        private static BtnRef _btnTabCoord;
        private static BtnRef _btnPresetsToggle;
        private static BtnRef _btnUndo;
        private static BtnRef _btnClose;

        // 右侧独立预设管理浮窗（方案 C）
        private sealed class PresetRowRef
        {
            public GameObject RowGo;
            public BtnRef MainBtn;
            public Text CountLabel;
            public BtnRef OverwriteBtn;
            public BtnRef DeleteBtn;
            public int RowIndex;
        }

        private static bool _presetOpen;
        private static bool _presetDetached;
        private static float _presetWinX;
        private static float _presetWinY;
        private static string _presetDeleteConfirmPath;
        private static float _presetDeleteConfirmUntil;
        private static int _presetCacheTab = -1;
        private static List<PresetManager.PresetEntry> _presetEntries = new List<PresetManager.PresetEntry>();

        private static GameObject _presetWinGo;
        private static RectTransform _presetWinRect;
        private static Image _presetTitleBg;
        private static Image _presetBodyBg;
        private static Text _presetTitleText;
        private static BtnRef _btnPresetClose;
        private static Image _presetInputBg;
        private static GameObject _presetInputBorderGo;
        private static InputField _presetNameInput;
        private static Text _presetInputText;
        private static Text _presetInputPlaceholder;
        private static BtnRef _btnPresetSave;
        private static BtnRef _btnPresetRefresh;
        private static BtnRef _btnPresetOpenDir;
        private static Image _presetListBoxBg;
        private static Image _presetScrollTrackBg;
        private static Image _presetScrollThumbBg;
        private static RectTransform _presetContentRect;
        private static Text _presetEmptyText;
        private static readonly List<PresetRowRef> _presetRows = new List<PresetRowRef>();

        // 人物卡页签控件
        private static GameObject _charaPanelGo;
        private static CanvasGroup _charaCanvasGroup;
        private static BtnRef _btnPresetFace;
        private static BtnRef _btnPresetBody;
        private static BtnRef _btnPresetSkinMat;
        private static BtnRef _btnPresetHair;
        private static BtnRef _btnPresetOutfit;
        private static BtnRef _btnCharAllNone;
        private static BtnRef _btnCharInvert;
        private static Text _hdrBaseText, _hdrClothesText, _hdrSkinText, _hdrBoneMatText;
        private static readonly BtnRef[] _charPills = new BtnRef[19];

        // 服装卡页签控件
        private static GameObject _coordPanelGo;
        private static CanvasGroup _coordCanvasGroup;
        private static BtnRef _btnCoordKeepHair;
        private static BtnRef _btnCoordAppendPreset;
        private static BtnRef _btnModeToggle;
        private static BtnRef _btnDetailToggle;
        private static BtnRef _btnCoordAllNone;
        private static BtnRef _btnCoordInvert;
        private static readonly BtnRef[] _coordPills = new BtnRef[6];

        // 服装卡细分双栏控件
        private static GameObject _detailRowGo;
        private static LayoutElement _detailRowLayout;
        private static Image _partsBoxBg;
        private static Image _slotsBoxBg;
        private static Image _scrollTrackBg;
        private static Image _scrollThumbBg;
        private static Text _lblPartsText;
        private static BtnRef _btnPartsAllNone;
        private static BtnRef _btnPartsInvert;
        private static readonly BtnRef[] _partPills = new BtnRef[9];

        private static Text _lblSlotsText;
        private static BtnRef _btnSlotsAllKeep;
        private static BtnRef _btnSlotsInvert;
        private static BtnRef _btnRemoveSelected;
        private static BtnRef _btnClearAll;
        private static RectTransform _slotContentRect;
        private static readonly List<SlotRowRef> _slotRows = new List<SlotRowRef>();

        // 底栏
        private static Text _footerText;
        private static Text _gripText;

        // 预存中英文文案表
        private static readonly string[,] CharLabels =
        {
            { "基础脸型", "Base Face", "脸型、五官、妆容与原版眼睛滑条（不含皮肤贴图与材质）", "Base face shape, makeup & vanilla eye sliders" },
            { "基础体型", "Base Body", "躯干、四肢、胸部滑条、Pushup 胸型、乳摇物理与 Uncensor 体模（不含身高头大与基础肤色）", "Torso, limbs, bust, Pushup, breast physics & uncensor (keeps height/head/skin base)" },
            { "身高头大", "Height+Head", "Body General 中的身高（Body Height）、头大（Head Size）与骨架类型（Skeleton Type）", "Body Height, Head Size & Skeleton Type from Body General" },
            { "基础肤色", "Base Skin", "Body General 中的肤质、肤质强度、主/副肤色、皮肤光泽与皮肤细节线条", "Skin Type, Strength, Skin Main/Sub Color, Gloss & Detail Lines" },
            { "基础头发", "Base Hair", "前后侧呆毛本体发型、发色与头发材质", "Base hair parts, colors & hair materials" },
            { "角色信息", "Info", "姓名、性格、声线等资料（自动锁定原性别防跨性别崩溃）", "Name, personality & voice (preserves sex)" },

            { "服装本体", "Clothes", "全套衣服本体与服装材质（不含饰品）", "Clothing pieces & clothing materials (no accessories)" },
            { "服装贴图", "Cloth Ov", "KCOX 服装自定义贴图与印花", "KCOX custom clothing overlays" },
            { "服装饰品", "Cloth Acc", "非头发/头部饰品及对应材质（支持 MoreAccessories 20+ 槽）", "Non-hair accessories & materials (20+ slots)" },
            { "头发饰品", "Hair Acc", "头发/头部挂点饰品（含 Mod 发饰、材质与 HAC 配色）", "Hair/head accessories, materials & HAC" },

            { "脸部贴图", "Face Ov", "KSOX 脸部/眉毛皮肤贴图（FaceOver/Under/Eyebrow）", "KSOX face & eyebrow skin overlays" },
            { "身体贴图", "Body Ov", "KSOX 身体皮肤贴图、纹身与晒痕（BodyOver/Under）", "KSOX body skin overlays & tattoos" },
            { "眼睛贴图", "Eye Ov", "KSOX 瞳孔与眼线覆盖贴图（EyeOver/Under/Eyeline）", "KSOX iris & eyeline overlays" },

            { "脸部骨骼", "Face Bone", "ABMX 头部、脸型、五官相关骨骼缩放/位移", "ABMX head & facial bone modifiers" },
            { "身体骨骼", "Body Bone", "ABMX / StateSync 躯干、四肢、胸部、脚掌等身体骨骼（不含裙摆/服饰骨）", "ABMX / StateSync body bones (excludes skirt/cloth bones)" },
            { "服装骨骼", "Cloth Bone", "ABMX / StateSync 裙摆骨（cf_d_sk*）、丝带与服饰/饰品骨骼", "ABMX / StateSync skirt (cf_d_sk*), ribbon & accessory bones" },
            { "脸皮材质", "Face Mat", "MaterialEditor 脸皮 Shader/参数；未勾选基础脸型时自动保留原头 UV 贴图，跨头模安全迁移", "MaterialEditor face shaders (preserves target head UV textures when Base Face is OFF)" },
            { "眼睛材质", "Eye Mat", "MaterialEditor 瞳孔、眼白、睫毛与眼线 Shader/贴图", "MaterialEditor iris, sclera & eyelash shaders" },
            { "身体材质", "Body Mat", "MaterialEditor 身体皮肤与指甲 Shader/参数（如 KKUTS）", "MaterialEditor body skin shaders (e.g. KKUTS)" }
        };

        private static readonly string[,] CoordLabels =
        {
            { "服装本体", "Clothes", "覆盖当前套装的衣服本体与服装材质（展开“细分”可按 9 部位细选）", "Load clothes & materials (use Detail for 9 parts)" },
            { "服装贴图", "Cloth Ov", "KCOX 服装自定义贴图与印花", "KCOX custom clothing overlays" },
            { "服装饰品", "Cloth Acc", "读取服装卡中的非头发/头部饰品并自动同步 MaterialEditor 槽位", "Load non-hair accessories & sync MaterialEditor slots" },
            { "头发饰品", "Hair Acc", "取消勾选即可自动保留角色现有发饰并跳过服装卡自带发饰", "Uncheck to auto-protect current hair accessories" },
            { "身体骨骼", "Body Bone", "服装卡自带的身体骨骼（ABMX / StateSync 中的腿/腰/胸/脚掌/脚趾等）；取消可保护原身材与防脚骨叠加", "Coordinate body bones (ABMX / StateSync leg/waist/bust/foot); uncheck to protect body & heels" },
            { "服装骨骼", "Cloth Bone", "服装卡自带的裙摆骨（cf_d_sk*）、丝带与服饰/饰品骨骼（ABMX / StateSync）", "Coordinate skirt (cf_d_sk*), ribbon & accessory bones (ABMX / StateSync)" }
        };

        private static readonly string[] PartLabelsCn = { "上衣", "下装", "内衣", "内裤", "手套", "连裤袜", "袜子", "室内鞋", "室外鞋" };
        private static readonly string[] PartLabelsEn = { "Tops", "Bottoms", "Bra", "Shorts", "Gloves", "Pantyhose", "Socks", "Indoor", "Outdoor" };

        private sealed class BtnRef
        {
            public GameObject Go;
            public Button Button;
            public Image Bg;
            public Text Label;
            public HoverRelay Hover;
        }

        private sealed class SlotRowRef
        {
            public GameObject RowGo;
            public BtnRef MainBtn;
            public Text HairBadge;
            public BtnRef RemoveBtn;
            public GameObject RemoveSpacer;
            public int SlotIndex;
        }

        // ===== 原生 UGUI 交互组件（仅由 EventSystem 驱动，零 Input.ResetInputAxes） =====
        private sealed class HoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public string TipCn;
            public string TipEn;
            public int HighlightKind = ContourHighlighter.TargetNone;
            public int HighlightIndex = -1;
            public Func<bool> CanHighlight;

            public void OnPointerEnter(PointerEventData eventData)
            {
                _activeHoverTip = IsEN() ? (TipEn ?? "") : (TipCn ?? "");
                if (HighlightKind != ContourHighlighter.TargetNone)
                {
                    if (CanHighlight == null || CanHighlight())
                    {
                        _hoveredTargetKind = HighlightKind;
                        _hoveredTargetIndex = HighlightIndex;
                        UpdateContourHoverNow();
                    }
                }
                RefreshFooterNow();
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                _activeHoverTip = "";
                if (HighlightKind != ContourHighlighter.TargetNone && _hoveredTargetKind == HighlightKind && _hoveredTargetIndex == HighlightIndex)
                {
                    _hoveredTargetKind = ContourHighlighter.TargetNone;
                    _hoveredTargetIndex = -1;
                    ContourHighlighter.Clear();
                }
                RefreshFooterNow();
            }
        }

        private sealed class DragSurfaceHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            private Vector2 _startPointer;
            private Vector2 _startPos;
            private bool _active;

            public void OnBeginDrag(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left || _winRect == null) return;
                GameObject pressGo = eventData.pointerPress;
                if (pressGo != null && (pressGo.GetComponent<Button>() != null || pressGo.GetComponent<Scrollbar>() != null))
                    return;
                _active = true;
                _startPointer = eventData.position;
                _startPos = new Vector2(_winX, _winY);
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (!_active || _winRect == null) return;
                Vector2 delta = eventData.position - _startPointer;
                // UGUI screen position Y 向上为正，本插件窗口坐标 Y 向下为正
                _winX = Mathf.Round(_startPos.x + delta.x);
                _winY = Mathf.Round(_startPos.y - delta.y);
                ApplyWindowRect();
            }

            public void OnEndDrag(PointerEventData eventData)
            {
                if (!_active) return;
                _active = false;
                SaveBoundsToConfig();
            }
        }

        private sealed class ResizeHandleHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            private Vector2 _startPointer;
            private float _startW;
            private float _startPanelH;
            private bool _active;

            public void OnBeginDrag(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left || _winRect == null) return;
                _active = true;
                _startPointer = eventData.position;
                _startW = _winWidth;
                _startPanelH = _panelHeight;
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (!_active || _winRect == null) return;
                Vector2 delta = eventData.position - _startPointer;
                _winWidth = Mathf.Round(Mathf.Clamp(_startW + delta.x, MinWinWidth, MaxWinWidth));
                if (_detailed && Plugin.Tab.Value == 1)
                {
                    // 向下拖拽时 eventData.position.y 减小，因此用 -delta.y 增加面板高度
                    _panelHeight = Mathf.Round(Mathf.Clamp(_startPanelH - delta.y, MinPanelHeight, MaxPanelHeight));
                }
                ApplyWindowRect();
            }

            public void OnEndDrag(PointerEventData eventData)
            {
                if (!_active) return;
                _active = false;
                SaveBoundsToConfig();
            }
        }

        private sealed class PresetDragSurfaceHandler : MonoBehaviour, IBeginDragHandler, IDragHandler
        {
            private Vector2 _startPointer;
            private Vector2 _startPos;
            private bool _active;

            public void OnBeginDrag(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left || _presetWinRect == null) return;
                GameObject pressGo = eventData.pointerPress;
                if (pressGo != null && (pressGo.GetComponent<Button>() != null
                    || pressGo.GetComponent<Scrollbar>() != null
                    || pressGo.GetComponent<InputField>() != null
                    || pressGo.GetComponentInParent<InputField>() != null))
                    return;
                _active = true;
                _presetDetached = true;
                _startPointer = eventData.position;
                _startPos = new Vector2(_presetWinX, _presetWinY);
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (!_active || _presetWinRect == null) return;
                Vector2 delta = eventData.position - _startPointer;
                _presetWinX = Mathf.Round(_startPos.x + delta.x);
                _presetWinY = Mathf.Round(_startPos.y - delta.y);
                ApplyPresetWindowRect();
            }
        }

        // ===== 外部公开入口 =====
        internal static bool IsTypingPresetName()
        {
            return _open && _presetOpen && _presetNameInput != null && _presetNameInput.isFocused;
        }

        internal static void ToggleOpen()
        {
            _open = !_open;
            if (_open)
            {
                EnsureBuilt();
                if (_canvasGo != null) _canvasGo.SetActive(true);
                InvalidateSlotCache();
                if (_presetOpen) ReloadPresetCache();
                RefreshAllUI(true);
            }
            else
            {
                _activeHoverTip = "";
                _hoveredTargetKind = ContourHighlighter.TargetNone;
                _hoveredTargetIndex = -1;
                _presetDeleteConfirmPath = null;
                _presetDeleteConfirmUntil = 0f;
                ContourHighlighter.Clear();
                if (_canvasGo != null) _canvasGo.SetActive(false);
            }
        }

        internal static void InvalidateSlotCache()
        {
            _slotCacheNextRefresh = 0f;
            _slotCacheNames = null;
            _slotCacheIsHair = null;
            _slotCacheIsEmpty = null;
        }

        internal static void NotifyExternalStateChanged()
        {
            if (!_open || _canvasGo == null) return;
            _lastStatusKey = "";
            RefreshAllUI(false);
        }

        internal static void Shutdown()
        {
            _open = false;
            _presetOpen = false;
            _presetDetached = false;
            _activeHoverTip = "";
            _hoveredTargetKind = ContourHighlighter.TargetNone;
            _hoveredTargetIndex = -1;
            _presetDeleteConfirmPath = null;
            _presetDeleteConfirmUntil = 0f;
            ContourHighlighter.Clear();
            if (_canvasGo != null)
            {
                UnityEngine.Object.Destroy(_canvasGo);
                _canvasGo = null;
                _winRect = null;
                _presetWinGo = null;
                _presetWinRect = null;
                _presetNameInput = null;
                _slotRows.Clear();
                _presetRows.Clear();
                _presetEntries.Clear();
            }
        }

        internal static void Tick()
        {
            if (!_open)
            {
                if (_canvasGo != null && _canvasGo.activeSelf)
                    _canvasGo.SetActive(false);
                return;
            }

            EnsureBuilt();
            if (_canvasGo == null) return;
            if (!_canvasGo.activeSelf) _canvasGo.SetActive(true);

            // 检查是否允许高亮（关闭总开关/切页/收起细分时及时清除）
            bool canHighlight = Plugin.Tab.Value == 1 && _detailed
                && Plugin.Enabled.Value
                && Plugin.ShowContourHighlight != null && Plugin.ShowContourHighlight.Value;
            if (!canHighlight && _hoveredTargetKind != ContourHighlighter.TargetNone)
            {
                _hoveredTargetKind = ContourHighlighter.TargetNone;
                _hoveredTargetIndex = -1;
                ContourHighlighter.Clear();
            }
            else if (!canHighlight)
            {
                ContourHighlighter.Clear();
            }

            // 语言切换同步
            string lang = IsEN() ? "EN" : "CN";
            if (_lastLang != lang)
            {
                _lastLang = lang;
                InvalidateSlotCache();
                RefreshAllUI(true);
                return;
            }

            // 撤销按钮动态显隐
            if (_btnUndo != null && _btnUndo.Go != null)
            {
                bool hasUndo = Loader.HasUndo;
                if (_btnUndo.Go.activeSelf != hasUndo)
                    _btnUndo.Go.SetActive(hasUndo);
            }

            // 清空全部 3 秒二次确认超时自动还原
            if (_clearConfirmUntil > 0f && Time.realtimeSinceStartup >= _clearConfirmUntil)
            {
                _clearConfirmUntil = 0f;
                RefreshClearAllButtonVisual();
            }

            // 预设删除 3 秒二次确认超时自动还原
            if (_presetDeleteConfirmUntil > 0f && Time.realtimeSinceStartup >= _presetDeleteConfirmUntil)
            {
                _presetDeleteConfirmUntil = 0f;
                _presetDeleteConfirmPath = null;
                RefreshPresetPanelVisual();
            }

            // 服装卡细分模式按 0.6s 节流同步角色饰品槽位变化
            if (Plugin.Tab.Value == 1 && _detailed)
            {
                ChaControl active = ReflectionUtil.ActiveChaControl();
                ChaFileAccessory.PartsInfo[] parts = ReflectionUtil.GetCurrentParts(active);
                int count = parts != null ? parts.Length : 20;
                if (count < 20) count = 20;
                if (EnsureSlotCache(active, parts, count))
                {
                    RefreshSlotRowsVisual(active, count);
                }
            }

            RefreshFooterNow();
        }

        // ===== 基础辅助 =====
        private static bool IsEN()
        {
            return Plugin.UiLanguage != null && string.Equals(Plugin.UiLanguage.Value, "EN", StringComparison.OrdinalIgnoreCase);
        }

        private static string T(bool en, string cn, string enStr)
        {
            return en ? enStr : cn;
        }

        private static Font GetUiFont()
        {
            if (_font != null) return _font;
            if (Plugin.UIFont != null)
            {
                _font = Plugin.UIFont;
                return _font;
            }
            try { _font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
            catch { }
            return _font;
        }

        private static void InitBoundsIfNeeded()
        {
            if (_boundsInit) return;
            _winWidth = Mathf.Round(Mathf.Clamp(Plugin.WindowW.Value, MinWinWidth, MaxWinWidth));
            _panelHeight = Mathf.Round(Mathf.Clamp(Plugin.PanelH.Value, MinPanelHeight, MaxPanelHeight));
            _winX = Mathf.Round(Plugin.WindowX.Value);
            _winY = Mathf.Round(Plugin.WindowY.Value);
            _detailed = Plugin.Detailed.Value;
            _boundsInit = true;
        }

        private static void ApplyWindowRect()
        {
            if (_winRect == null) return;
            float w = Mathf.Round(Mathf.Clamp(_winWidth, MinWinWidth, MaxWinWidth));
            float minX = Mathf.Round(-w + 120f);
            float maxX = Mathf.Round(Mathf.Max(0f, Screen.width - 120f));
            float maxY = Mathf.Round(Mathf.Max(0f, Screen.height - 32f));
            _winX = Mathf.Round(Mathf.Clamp(_winX, minX, maxX));
            _winY = Mathf.Round(Mathf.Clamp(_winY, 0f, maxY));
            _winWidth = w;

            _winRect.sizeDelta = new Vector2(w, _winRect.sizeDelta.y);
            _winRect.anchoredPosition = new Vector2(_winX, -_winY);

            if (_detailRowLayout != null)
            {
                float ph = Mathf.Round(Mathf.Clamp(_panelHeight, MinPanelHeight, MaxPanelHeight));
                _detailRowLayout.preferredHeight = ph;
                _detailRowLayout.minHeight = ph;
            }
            ApplyPresetWindowRect();
        }

        private static void ApplyPresetWindowRect()
        {
            if (_presetWinRect == null) return;
            if (!_presetDetached)
            {
                float rightX = _winX + _winWidth + PresetDockGap;
                if (rightX + PresetWinWidth <= Screen.width - 6f)
                    _presetWinX = rightX;
                else
                    _presetWinX = _winX - PresetWinWidth - PresetDockGap;
                _presetWinY = _winY;
            }

            float minX = Mathf.Round(-PresetWinWidth + 80f);
            float maxX = Mathf.Round(Mathf.Max(0f, Screen.width - 80f));
            float maxY = Mathf.Round(Mathf.Max(0f, Screen.height - 32f));
            _presetWinX = Mathf.Round(Mathf.Clamp(_presetWinX, minX, maxX));
            _presetWinY = Mathf.Round(Mathf.Clamp(_presetWinY, 0f, maxY));

            _presetWinRect.sizeDelta = new Vector2(PresetWinWidth, _presetWinRect.sizeDelta.y);
            _presetWinRect.anchoredPosition = new Vector2(_presetWinX, -_presetWinY);
        }

        private static void SaveBoundsToConfig()
        {
            Plugin.WindowX.Value = Mathf.RoundToInt(_winX);
            Plugin.WindowY.Value = Mathf.RoundToInt(_winY);
            Plugin.WindowW.Value = Mathf.RoundToInt(_winWidth);
            Plugin.PanelH.Value = Mathf.RoundToInt(_panelHeight);
        }

        private static void UpdateContourHoverNow()
        {
            bool canHighlight = _open && Plugin.Tab.Value == 1 && _detailed
                && Plugin.Enabled.Value
                && Plugin.ShowContourHighlight != null && Plugin.ShowContourHighlight.Value;
            if (!canHighlight || _hoveredTargetKind == ContourHighlighter.TargetNone)
            {
                ContourHighlighter.Clear();
                return;
            }
            ChaControl active = ReflectionUtil.ActiveChaControl();
            ContourHighlighter.UpdateHover(active, _hoveredTargetKind, _hoveredTargetIndex);
        }

        // ===== 纯代码构建 UGUI 树 =====
        private static void EnsureBuilt()
        {
            if (_canvasGo != null) return;
            InitBoundsIfNeeded();

            _canvasGo = new GameObject("StudioPartialLoadCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvasGo.layer = 5;
            UnityEngine.Object.DontDestroyOnLoad(_canvasGo);

            Canvas canvas = _canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasSortingOrder;
            canvas.pixelPerfect = true;

            CanvasScaler scaler = _canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;
            scaler.referencePixelsPerUnit = 100f;

            GraphicRaycaster raycaster = _canvasGo.GetComponent<GraphicRaycaster>();
            raycaster.ignoreReversedGraphics = true;
            raycaster.blockingObjects = GraphicRaycaster.BlockingObjects.None;

            // 主窗口容器（锚点与枢轴均为左上角；不含背景 Image，由 TitleBar 与 Body 互不重叠各自承接底色，杜绝标题栏双层叠色）
            GameObject winGo = CreateRectObj("WindowPanel", _canvasGo.transform);
            _winRect = winGo.GetComponent<RectTransform>();
            _winRect.anchorMin = new Vector2(0f, 1f);
            _winRect.anchorMax = new Vector2(0f, 1f);
            _winRect.pivot = new Vector2(0f, 1f);
            _winRect.sizeDelta = new Vector2(_winWidth, 200f);

            VerticalLayoutGroup winVlg = winGo.AddComponent<VerticalLayoutGroup>();
            winVlg.padding = new RectOffset(0, 0, 0, 0);
            winVlg.spacing = 0f;
            winVlg.childAlignment = TextAnchor.UpperLeft;
            winVlg.childControlWidth = true;
            winVlg.childControlHeight = true;
            winVlg.childForceExpandWidth = true;
            winVlg.childForceExpandHeight = false;

            ContentSizeFitter winFitter = winGo.AddComponent<ContentSizeFitter>();
            winFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            winFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // 1) 顶部标题栏（可拖拽，单层底色）
            GameObject titleBar = CreateRectObj("TitleBar", winGo.transform);
            _titleBg = titleBar.AddComponent<Image>();
            _titleBg.color = ColTitleBg;
            _titleBg.raycastTarget = true;
            titleBar.AddComponent<DragSurfaceHandler>();
            AddFixedLayout(titleBar, -1f, 26f, 1f);

            _titleText = CreateText("TitleText", titleBar.transform, "", 13, ColTextWhite, TextAnchor.MiddleCenter);
            StretchFull(_titleText.rectTransform, 8f, 8f, 0f, 0f);
            _titleText.raycastTarget = false;

            // 2) 主内容底板容器（唯一主背景 Image，可拖拽；内边距 10,10,8,8，间距 6）
            GameObject bodyGo = CreateRectObj("Body", winGo.transform);
            _bodyBg = bodyGo.AddComponent<Image>();
            _bodyBg.color = ColWinBg;
            _bodyBg.raycastTarget = true;
            bodyGo.AddComponent<DragSurfaceHandler>();

            VerticalLayoutGroup bodyVlg = bodyGo.AddComponent<VerticalLayoutGroup>();
            bodyVlg.padding = new RectOffset(10, 10, 8, 8);
            bodyVlg.spacing = 6f;
            bodyVlg.childAlignment = TextAnchor.UpperLeft;
            bodyVlg.childControlWidth = true;
            bodyVlg.childControlHeight = true;
            bodyVlg.childForceExpandWidth = true;
            bodyVlg.childForceExpandHeight = false;

            BuildTopToolbar(bodyGo.transform);
            BuildCharacterPanel(bodyGo.transform);
            BuildCoordinatePanel(bodyGo.transform);
            BuildFooterBar(bodyGo.transform);
            BuildPresetFloatingWindow(_canvasGo.transform);

            ApplyWindowRect();
            _lastLang = IsEN() ? "EN" : "CN";
            RefreshAllUI(true);
            _canvasGo.SetActive(_open);
        }

        private static void BuildTopToolbar(Transform parent)
        {
            GameObject row = CreateHRow("TopToolbar", parent, 4f, 26f);

            _btnEnable = CreateButton("BtnEnable", row.transform, "", 12, TextAnchor.MiddleCenter,
                ColEnableOn, ColEnableOnHover, ColTextWhite, 86f, 26f, 0f,
                "总开关：开启后读取/拖入卡片按勾选过滤；关闭则完全按游戏原版读取",
                "Master switch: filter loads when ON; pure native load when OFF",
                delegate
                {
                    Plugin.Enabled.Value = !Plugin.Enabled.Value;
                    if (!Plugin.Enabled.Value) ContourHighlighter.Clear();
                    RefreshAllUI(false);
                });
            _enableBorderGo = CreateButtonBorderFrame(_btnEnable.Go.transform, ColEnableOffBorder);
            _enableBorderGo.SetActive(false);

            AddSpacer(row.transform, 2f);

            _btnTabChara = CreateButton("BtnTabChara", row.transform, "", 13, TextAnchor.MiddleCenter,
                ColTabOn, ColTabOnHover, ColTextWhite, 76f, 26f, 0f,
                "切换到人物卡 19 项细分读取配置",
                "Switch to Character card 19-option partial load",
                delegate
                {
                    if (Plugin.Tab.Value != 0)
                    {
                        Plugin.Tab.Value = 0;
                        ContourHighlighter.Clear();
                        RefreshAllUI(false);
                    }
                });

            _btnTabCoord = CreateButton("BtnTabCoord", row.transform, "", 13, TextAnchor.MiddleCenter,
                ColTabOff, ColTabOffHover, ColTextMuted, 76f, 26f, 0f,
                "切换到服装卡 6 项读取、9 部位与饰品槽位配置",
                "Switch to Coordinate card 6-option & slot load",
                delegate
                {
                    if (Plugin.Tab.Value != 1)
                    {
                        Plugin.Tab.Value = 1;
                        if (_detailed) InvalidateSlotCache();
                        RefreshAllUI(false);
                    }
                });

            AddFlexSpacer(row.transform);

            _btnPresetsToggle = CreateButton("BtnPresets", row.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 74f, 26f, 0f,
                "打开或收起右侧自定义预设管理窗口（保存/读取/覆盖/删除 .ini 预设）",
                "Toggle custom preset manager window (save/load/overwrite/delete .ini presets)",
                delegate
                {
                    _presetOpen = !_presetOpen;
                    if (_presetOpen)
                    {
                        _presetDetached = false;
                        ReloadPresetCache();
                    }
                    else
                    {
                        _presetDeleteConfirmPath = null;
                        _presetDeleteConfirmUntil = 0f;
                    }
                    RefreshAllUI(false);
                });

            _btnUndo = CreateButton("BtnUndo", row.transform, "", 12, TextAnchor.MiddleCenter,
                ColWarn, ColWarnHover, ColTextWhite, 68f, 26f, 0f,
                "撤销最近一次卡片读取或饰品移除（恢复操作前状态）",
                "Undo the last card load or accessory removal",
                delegate
                {
                    Loader.PerformUndo();
                    InvalidateSlotCache();
                    RefreshAllUI(true);
                });

            _btnClose = CreateButton("BtnClose", row.transform, "×", 14, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 28f, 26f, 0f,
                "隐藏窗口（按快捷键可重新呼出）",
                "Hide window (press hotkey to reopen)",
                delegate { ToggleOpen(); });
        }

        private static void BuildCharacterPanel(Transform parent)
        {
            _charaPanelGo = CreateRectObj("CharaPanel", parent);
            // 不添加独立背景 Image，统一由 Body 主底板承担背景，杜绝双层叠色
            _charaCanvasGroup = _charaPanelGo.AddComponent<CanvasGroup>();

            VerticalLayoutGroup vlg = _charaPanelGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(0, 0, 2, 2);
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // 预设栏
            GameObject presetRow = CreateHRow("CharPresetRow", _charaPanelGo.transform, 4f, 24f);
            _btnPresetFace = CreateButton("PresetFace", presetRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 58f, 24f, 0f,
                "预设：基础脸型 + 脸/眼贴图 + 脸骨 + 脸皮/眼睛材质，不碰身体与服装",
                "Preset: Base face, face/eye overlays, face bones & face/eye materials",
                delegate { ApplyCharPreset(true, false, false, false, false, false, false, false, false, false, true, false, true, true, false, false, true, true, false); });

            _btnPresetBody = CreateButton("PresetBody", presetRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 68f, 24f, 0f,
                "预设：基础体型 + 身体贴图 + 身体骨 + 脸皮/身体材质（不改原身高头大与基础肤色）",
                "Preset: Base body, body overlay, body bones & face/body materials (keeps height/head/skin base)",
                delegate { ApplyCharPreset(false, true, false, false, false, false, false, false, false, false, false, true, false, false, true, false, true, false, true); });

            _btnPresetSkinMat = CreateButton("PresetSkinMat", presetRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 90f, 24f, 0f,
                "预设：基础肤色 + 脸/身体贴图(KSOX) + 脸皮/身体材质(ME，跨头模安全仅迁移着色器质感)",
                "Preset: Base skin, face/body overlays & headmod-safe face/body ME materials",
                delegate { ApplyCharPreset(false, false, false, true, false, false, false, false, false, false, true, true, false, false, false, false, true, false, true); });

            _btnPresetHair = CreateButton("PresetHair", presetRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 56f, 24f, 0f,
                "预设：基础头发 + 头发/头部饰品（含发饰材质与 HAC 配色）",
                "Preset: Base hair + hair/head accessories & materials",
                delegate { ApplyCharPreset(false, false, false, false, true, false, false, false, false, true, false, false, false, false, false, false, false, false, false); });

            _btnPresetOutfit = CreateButton("PresetOutfit", presetRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 56f, 24f, 0f,
                "预设：服装本体 + 服装贴图 + 服装饰品 + 服装骨骼，100% 保留现有发饰",
                "Preset: Clothes, overlays, cloth acc & skirt/cloth bones; keeps hair acc",
                delegate { ApplyCharPreset(false, false, false, false, false, false, true, true, true, false, false, false, false, false, false, true, false, false, false); });

            AddFlexSpacer(presetRow.transform);

            _btnCharAllNone = CreateButton("CharAllNone", presetRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 54f, 24f, 0f,
                "一键全选/取消全部 19 项人物卡选项（全选时零开销直通）",
                "Toggle all 19 character options (zero-overhead passthrough when all selected)",
                delegate { SetAllCharacter(!Plugin.AllCharacterSelected()); RefreshAllUI(false); });

            _btnCharInvert = CreateButton("CharInvert", presetRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 46f, 24f, 0f,
                "反转当前全部 19 项人物卡选项的勾选状态",
                "Invert all 19 character options",
                delegate { InvertAllCharacter(); RefreshAllUI(false); });

            // 分组 1：基础形态 (3x2)
            _hdrBaseText = CreateGroupHeader("HdrBase", _charaPanelGo.transform);
            BuildCharPillRow(_charaPanelGo.transform, 0, 3);
            BuildCharPillRow(_charaPanelGo.transform, 3, 3);

            // 分组 2：服装与饰品 (4)
            _hdrClothesText = CreateGroupHeader("HdrClothes", _charaPanelGo.transform);
            BuildCharPillRow(_charaPanelGo.transform, 6, 4);

            // 分组 3：皮肤与眼贴图 (3)
            _hdrSkinText = CreateGroupHeader("HdrSkin", _charaPanelGo.transform);
            BuildCharPillRow(_charaPanelGo.transform, 10, 3);

            // 分组 4：骨骼与材质 (3x2)
            _hdrBoneMatText = CreateGroupHeader("HdrBoneMat", _charaPanelGo.transform);
            BuildCharPillRow(_charaPanelGo.transform, 13, 3);
            BuildCharPillRow(_charaPanelGo.transform, 16, 3);
        }

        private static void BuildCharPillRow(Transform parent, int startIdx, int count)
        {
            GameObject row = CreateHRow("CharRow_" + startIdx, parent, 4f, 25f);
            for (int i = 0; i < count; i++)
            {
                int idx = startIdx + i;
                BtnRef b = CreateButton("CharPill_" + idx, row.transform, "", 12, TextAnchor.MiddleLeft,
                    ColPillOn, ColPillOnHover, ColTextWhite, -1f, 25f, 1f,
                    CharLabels[idx, 2], CharLabels[idx, 3],
                    delegate { ToggleCharOption(idx); RefreshAllUI(false); });
                SetLabelPadding(b.Label, 8f, 6f);
                _charPills[idx] = b;
            }
        }

        private static void BuildCoordinatePanel(Transform parent)
        {
            _coordPanelGo = CreateRectObj("CoordPanel", parent);
            // 不添加独立背景 Image，统一由 Body 主底板承担背景，杜绝双层叠色
            _coordCanvasGroup = _coordPanelGo.AddComponent<CanvasGroup>();

            VerticalLayoutGroup vlg = _coordPanelGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(0, 0, 2, 2);
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // 服装卡顶部预设与控制栏
            GameObject topRow = CreateHRow("CoordTopRow", _coordPanelGo.transform, 4f, 24f);
            _btnCoordKeepHair = CreateButton("BtnKeepHair", topRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 78f, 24f, 0f,
                "预设：读取服装本体、贴图、服装饰品与服装骨骼，自动保留当前头发饰品与身体骨骼",
                "Preset: Load clothes, overlays, cloth acc & cloth bones; keep hair acc & body bones",
                delegate
                {
                    Plugin.KClothes = true; Plugin.KClothesOverlays = true;
                    Plugin.KClothesAcc = true; Plugin.KHairAcc = false;
                    Plugin.KBodyBone = false; Plugin.KClothesBone = true;
                    Loader.AppendMode = false;
                    Loader.KeepAllSlotsFlag = false;
                    Loader.KeepSlots.Clear();
                    RefreshAllUI(false);
                });

            _btnCoordAppendPreset = CreateButton("BtnAppendPreset", topRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 78f, 24f, 0f,
                "预设：保留现有服装和全部已有饰品，仅把新卡服装饰品追加到空槽",
                "Preset: Keep current outfit & all accessories; append card cloth acc to free slots",
                delegate
                {
                    Plugin.KClothes = false; Plugin.KClothesOverlays = false;
                    Plugin.KClothesAcc = true; Plugin.KHairAcc = false;
                    Plugin.KBodyBone = false; Plugin.KClothesBone = false;
                    Loader.AppendMode = true;
                    Loader.KeepAllSlotsFlag = false;
                    Loader.KeepSlots.Clear();
                    RefreshAllUI(false);
                });

            AddFlexSpacer(topRow.transform);

            _btnModeToggle = CreateButton("BtnModeToggle", topRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 86f, 24f, 0f,
                "切换饰品合并模式：覆盖（保留未勾选类别，撞槽自动顺延） / 追加空槽（保留全部已有饰品）",
                "Toggle accessory mode: Replace / Append to free slots",
                delegate
                {
                    Loader.AppendMode = !Loader.AppendMode;
                    RefreshAllUI(false);
                });

            _btnDetailToggle = CreateButton("BtnDetailToggle", topRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 64f, 24f, 0f,
                "展开或收起 9 服装部位与逐个饰品槽位控制面板",
                "Expand or collapse 9 clothing parts & per-slot accessory selector",
                delegate
                {
                    _detailed = !_detailed;
                    Plugin.Detailed.Value = _detailed;
                    if (_detailed) InvalidateSlotCache();
                    else
                    {
                        _hoveredTargetKind = ContourHighlighter.TargetNone;
                        _hoveredTargetIndex = -1;
                        ContourHighlighter.Clear();
                    }
                    RefreshAllUI(true);
                });

            _btnCoordAllNone = CreateButton("BtnCoordAllNone", topRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 54f, 24f, 0f,
                "一键全选/取消服装卡 6 项主开关",
                "Toggle all 6 coordinate options",
                delegate { SetAllCoordinate(!Plugin.AllCoordinateMainSelected()); RefreshAllUI(false); });

            _btnCoordInvert = CreateButton("BtnCoordInvert", topRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 46f, 24f, 0f,
                "反转服装卡 6 项主开关状态",
                "Invert all 6 coordinate options",
                delegate { InvertCoordinateMain(); RefreshAllUI(false); });

            // 6 项主开关（2x3）
            BuildCoordPillRow(_coordPanelGo.transform, 0, 3);
            BuildCoordPillRow(_coordPanelGo.transform, 3, 3);

            // 细分双栏面板
            BuildDetailPanel(_coordPanelGo.transform);
        }

        private static void BuildCoordPillRow(Transform parent, int startIdx, int count)
        {
            GameObject row = CreateHRow("CoordRow_" + startIdx, parent, 4f, 25f);
            for (int i = 0; i < count; i++)
            {
                int idx = startIdx + i;
                BtnRef b = CreateButton("CoordPill_" + idx, row.transform, "", 12, TextAnchor.MiddleLeft,
                    ColPillOn, ColPillOnHover, ColTextWhite, -1f, 25f, 1f,
                    CoordLabels[idx, 2], CoordLabels[idx, 3],
                    delegate { ToggleCoordOption(idx); RefreshAllUI(false); });
                SetLabelPadding(b.Label, 8f, 6f);
                _coordPills[idx] = b;
            }
        }

        private static void BuildDetailPanel(Transform parent)
        {
            _detailRowGo = CreateRectObj("DetailRow", parent);
            HorizontalLayoutGroup hlg = _detailRowGo.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(0, 0, 4, 0);
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.UpperLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            _detailRowLayout = _detailRowGo.AddComponent<LayoutElement>();
            _detailRowLayout.minHeight = _panelHeight;
            _detailRowLayout.preferredHeight = _panelHeight;

            // ===== 左栏：9 服装部位 =====
            GameObject leftBox = CreateRectObj("PartsBox", _detailRowGo.transform);
            _partsBoxBg = leftBox.AddComponent<Image>();
            _partsBoxBg.color = ColSubBg;
            _partsBoxBg.raycastTarget = false;
            LayoutElement leftLe = leftBox.AddComponent<LayoutElement>();
            leftLe.minWidth = 178f;
            leftLe.preferredWidth = 178f;
            leftLe.flexibleWidth = 0f;

            VerticalLayoutGroup leftVlg = leftBox.AddComponent<VerticalLayoutGroup>();
            leftVlg.padding = new RectOffset(6, 6, 6, 6);
            leftVlg.spacing = 3f;
            leftVlg.childAlignment = TextAnchor.UpperLeft;
            leftVlg.childControlWidth = true;
            leftVlg.childControlHeight = true;
            leftVlg.childForceExpandWidth = true;
            leftVlg.childForceExpandHeight = false;

            GameObject partsHdr = CreateHRow("PartsHeader", leftBox.transform, 3f, 21f);
            _lblPartsText = CreateText("LblParts", partsHdr.transform, "", 12, ColTextWhite, TextAnchor.MiddleLeft);
            _lblPartsText.raycastTarget = false;
            AddFixedLayout(_lblPartsText.gameObject, 58f, 21f, 0f);
            AddFlexSpacer(partsHdr.transform);

            _btnPartsAllNone = CreateButton("BtnPartsAllNone", partsHdr.transform, "", 11, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 42f, 21f, 0f,
                "全选/取消全部 9 个服装部位", "Toggle all 9 clothing parts",
                delegate
                {
                    bool all = true;
                    for (int i = 0; i < 9; i++) if (!GetKind(i)) { all = false; break; }
                    for (int i = 0; i < 9; i++) SetKind(i, !all);
                    RefreshAllUI(false);
                });

            _btnPartsInvert = CreateButton("BtnPartsInvert", partsHdr.transform, "", 11, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 40f, 21f, 0f,
                "反转 9 个服装部位勾选", "Invert 9 clothing parts",
                delegate
                {
                    for (int i = 0; i < 9; i++) SetKind(i, !GetKind(i));
                    RefreshAllUI(false);
                });

            for (int i = 0; i < 9; i++)
            {
                int partIdx = i;
                BtnRef pb = CreateButton("PartPill_" + partIdx, leftBox.transform, "", 12, TextAnchor.MiddleLeft,
                    ColPillOn, ColPillOnHover, ColTextWhite, -1f, 22f, 1f,
                    "✓ 覆盖此服装部位（悬停显示模型轮廓高亮） | ○ 保留角色现有此部位（含独立材质）",
                    "✓ Overwrite this part (hover highlights contour) | ○ Keep current part",
                    delegate { SetKind(partIdx, !GetKind(partIdx)); RefreshAllUI(false); });
                SetLabelPadding(pb.Label, 7f, 6f);
                pb.Hover.HighlightKind = ContourHighlighter.TargetClothes;
                pb.Hover.HighlightIndex = partIdx;
                _partPills[partIdx] = pb;
            }

            // ===== 右栏：饰品槽位列表 =====
            GameObject rightBox = CreateRectObj("SlotsBox", _detailRowGo.transform);
            _slotsBoxBg = rightBox.AddComponent<Image>();
            _slotsBoxBg.color = ColSubBg;
            _slotsBoxBg.raycastTarget = false;
            LayoutElement rightLe = rightBox.AddComponent<LayoutElement>();
            rightLe.flexibleWidth = 1f;
            rightLe.minWidth = 220f;

            VerticalLayoutGroup rightVlg = rightBox.AddComponent<VerticalLayoutGroup>();
            rightVlg.padding = new RectOffset(6, 6, 6, 6);
            rightVlg.spacing = 4f;
            rightVlg.childAlignment = TextAnchor.UpperLeft;
            rightVlg.childControlWidth = true;
            rightVlg.childControlHeight = true;
            rightVlg.childForceExpandWidth = true;
            rightVlg.childForceExpandHeight = false;

            // 饰品栏顶部操作条
            GameObject slotsHdr = CreateHRow("SlotsHeader", rightBox.transform, 3f, 21f);
            _lblSlotsText = CreateText("LblSlots", slotsHdr.transform, "", 12, ColTextWhite, TextAnchor.MiddleLeft);
            _lblSlotsText.raycastTarget = false;
            AddFixedLayout(_lblSlotsText.gameObject, 56f, 21f, 0f);
            AddFlexSpacer(slotsHdr.transform);

            _btnSlotsAllKeep = CreateButton("BtnSlotsKeep", slotsHdr.transform, "", 11, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 50f, 21f, 0f,
                "切换全部饰品槽位为保留现有或允许新卡覆盖",
                "Toggle all accessory slots between Keep All and Allow All",
                delegate
                {
                    ChaControl active = ReflectionUtil.ActiveChaControl();
                    ChaFileAccessory.PartsInfo[] parts = ReflectionUtil.GetCurrentParts(active);
                    int count = Math.Max(20, parts != null ? parts.Length : 20);
                    bool allAllowed = IsAllSlotsAllowed(count);
                    SetAllSlots(!allAllowed, count);
                    RefreshAllUI(false);
                });

            _btnSlotsInvert = CreateButton("BtnSlotsInv", slotsHdr.transform, "", 11, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 40f, 21f, 0f,
                "反转所有饰品槽位的保留/覆盖状态", "Invert all accessory slot flags",
                delegate
                {
                    ChaControl active = ReflectionUtil.ActiveChaControl();
                    ChaFileAccessory.PartsInfo[] parts = ReflectionUtil.GetCurrentParts(active);
                    int count = Math.Max(20, parts != null ? parts.Length : 20);
                    InvertSlots(count);
                    RefreshAllUI(false);
                });

            _btnRemoveSelected = CreateButton("BtnRemoveSel", slotsHdr.transform, "", 11, TextAnchor.MiddleCenter,
                ColRemove, ColRemoveHover, ColTextRemove, 84f, 21f, 0f,
                "立即移除当前高亮勾选的非空饰品并清理材质残留（Studio 支持撤销）",
                "Immediately remove highlighted non-empty accessories",
                delegate
                {
                    ChaControl active = ReflectionUtil.ActiveChaControl();
                    ChaFileAccessory.PartsInfo[] parts = ReflectionUtil.GetCurrentParts(active);
                    int count = Math.Max(20, parts != null ? parts.Length : 20);
                    EnsureSlotCache(active, parts, count);
                    HashSet<int> toRemove = new HashSet<int>();
                    for (int i = 0; i < count; i++)
                    {
                        bool isEmpty = _slotCacheIsEmpty == null || i >= _slotCacheIsEmpty.Length || _slotCacheIsEmpty[i];
                        if (isEmpty) continue;
                        bool kept = Loader.KeepAllSlotsFlag || Loader.KeepSlots.Contains(i);
                        if (!kept) toRemove.Add(i);
                    }
                    RemoveAccessorySlots(active, toRemove, false);
                    RefreshAllUI(true);
                });

            _btnClearAll = CreateButton("BtnClearAll", slotsHdr.transform, "", 11, TextAnchor.MiddleCenter,
                ColRemove, ColRemoveHover, ColTextRemove, 64f, 21f, 0f,
                "清空当前套装全部非空饰品（3 秒内二次点击确认；Studio 支持撤销）",
                "Clear ALL non-empty accessories on current outfit (click again within 3s)",
                delegate
                {
                    ChaControl active = ReflectionUtil.ActiveChaControl();
                    bool confirming = Time.realtimeSinceStartup < _clearConfirmUntil;
                    if (confirming)
                    {
                        _clearConfirmUntil = 0f;
                        ClearAllAccessories(active);
                        RefreshAllUI(true);
                    }
                    else
                    {
                        _clearConfirmUntil = Time.realtimeSinceStartup + 3f;
                        Loader.StatusMessage = IsEN()
                            ? "Click 'Confirm?' within 3s to clear ALL accessories on current outfit."
                            : "请在 3 秒内再次点击“确认清空?”以清空当前套装全部饰品。";
                        RefreshClearAllButtonVisual();
                        RefreshFooterNow();
                    }
                });

            // 原生 ScrollRect（RectMask2D + 垂直滚动条）
            BuildSlotScrollView(rightBox.transform);
        }

        private static void BuildSlotScrollView(Transform parent)
        {
            GameObject svGo = CreateRectObj("SlotScrollView", parent);
            LayoutElement svLe = svGo.AddComponent<LayoutElement>();
            svLe.flexibleHeight = 1f;
            svLe.minHeight = 60f;

            // ScrollRect 背景接收滚轮射线（完全透明，不叠底色）
            Image svBg = svGo.AddComponent<Image>();
            svBg.color = new Color(0f, 0f, 0f, 0f);
            svBg.raycastTarget = true;

            ScrollRect scrollRect = svGo.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.inertia = false;
            scrollRect.scrollSensitivity = 28f;

            // Viewport（右侧留 12px 给垂直滚动条）
            GameObject vpGo = CreateRectObj("Viewport", svGo.transform);
            RectTransform vpRect = vpGo.GetComponent<RectTransform>();
            vpRect.anchorMin = Vector2.zero;
            vpRect.anchorMax = Vector2.one;
            vpRect.offsetMin = Vector2.zero;
            vpRect.offsetMax = new Vector2(-12f, 0f);
            vpGo.AddComponent<RectMask2D>();
            Image vpImg = vpGo.AddComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            vpImg.raycastTarget = true;
            scrollRect.viewport = vpRect;

            // Content
            GameObject contentGo = CreateRectObj("Content", vpGo.transform);
            _slotContentRect = contentGo.GetComponent<RectTransform>();
            _slotContentRect.anchorMin = new Vector2(0f, 1f);
            _slotContentRect.anchorMax = new Vector2(1f, 1f);
            _slotContentRect.pivot = new Vector2(0.5f, 1f);
            _slotContentRect.anchoredPosition = Vector2.zero;
            _slotContentRect.sizeDelta = new Vector2(0f, 0f);

            VerticalLayoutGroup contentVlg = contentGo.AddComponent<VerticalLayoutGroup>();
            contentVlg.padding = new RectOffset(0, 2, 0, 2);
            contentVlg.spacing = 3f;
            contentVlg.childAlignment = TextAnchor.UpperLeft;
            contentVlg.childControlWidth = true;
            contentVlg.childControlHeight = true;
            contentVlg.childForceExpandWidth = true;
            contentVlg.childForceExpandHeight = false;

            ContentSizeFitter contentFitter = contentGo.AddComponent<ContentSizeFitter>();
            contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scrollRect.content = _slotContentRect;

            // 垂直滚动条
            GameObject sbGo = CreateRectObj("ScrollbarVertical", svGo.transform);
            RectTransform sbRect = sbGo.GetComponent<RectTransform>();
            sbRect.anchorMin = new Vector2(1f, 0f);
            sbRect.anchorMax = new Vector2(1f, 1f);
            sbRect.pivot = new Vector2(1f, 0.5f);
            sbRect.sizeDelta = new Vector2(9f, 0f);
            sbRect.anchoredPosition = Vector2.zero;

            _scrollTrackBg = sbGo.AddComponent<Image>();
            _scrollTrackBg.color = ColScrollTrack;
            _scrollTrackBg.raycastTarget = true;

            GameObject slideArea = CreateRectObj("SlidingArea", sbGo.transform);
            StretchFull(slideArea.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

            GameObject handleGo = CreateRectObj("Handle", slideArea.transform);
            RectTransform handleRect = handleGo.GetComponent<RectTransform>();
            StretchFull(handleRect, 0f, 0f, 0f, 0f);
            _scrollThumbBg = handleGo.AddComponent<Image>();
            _scrollThumbBg.color = ColScrollThumb;
            _scrollThumbBg.raycastTarget = true;

            Scrollbar sb = sbGo.AddComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.handleRect = handleRect;
            sb.targetGraphic = _scrollThumbBg;
            Navigation noNav = new Navigation();
            noNav.mode = Navigation.Mode.None;
            sb.navigation = noNav;

            scrollRect.verticalScrollbar = sb;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            scrollRect.verticalScrollbarSpacing = 2f;
        }

        private static void BuildFooterBar(Transform parent)
        {
            GameObject row = CreateHRow("FooterBar", parent, 6f, 20f);

            // 状态/悬停文字裁剪框（绝不撑宽窗口）
            GameObject clipGo = CreateRectObj("FooterClip", row.transform);
            clipGo.AddComponent<RectMask2D>();
            LayoutElement clipLe = clipGo.AddComponent<LayoutElement>();
            clipLe.flexibleWidth = 1f;
            clipLe.minWidth = 40f;
            clipLe.preferredHeight = 20f;

            _footerText = CreateText("FooterText", clipGo.transform, "", 12, ColTextStatus, TextAnchor.MiddleLeft);
            _footerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _footerText.verticalOverflow = VerticalWrapMode.Truncate;
            _footerText.raycastTarget = false;
            StretchFull(_footerText.rectTransform, 2f, 2f, 0f, 0f);

            // 右下角缩放手柄
            GameObject gripGo = CreateRectObj("ResizeGrip", row.transform);
            AddFixedLayout(gripGo, 18f, 20f, 0f);
            Image gripHit = gripGo.AddComponent<Image>();
            gripHit.color = new Color(0f, 0f, 0f, 0f);
            gripHit.raycastTarget = true;
            gripGo.AddComponent<ResizeHandleHandler>();
            HoverRelay gripHover = gripGo.AddComponent<HoverRelay>();
            gripHover.TipCn = "按住拖拽可自由调整窗口宽度与细分高度";
            gripHover.TipEn = "Drag to resize window width and detail panel height";

            _gripText = CreateText("GripLabel", gripGo.transform, "◢", 11, ColTextMuted, TextAnchor.MiddleRight);
            _gripText.raycastTarget = false;
            StretchFull(_gripText.rectTransform, 0f, 0f, 0f, 0f);
        }

        // ===== 动态槽位行池管理（支持 20+ MoreAccessories 槽位，零重复重建） =====
        private static void EnsureSlotRowPool(int count)
        {
            while (_slotRows.Count < count)
            {
                int slotIdx = _slotRows.Count;
                GameObject rowGo = CreateHRow("SlotRow_" + slotIdx, _slotContentRect, 4f, 22f);

                // 左侧统一全宽高亮条（所有行右边缘绝对齐平）
                BtnRef mainBtn = CreateButton("SlotBtn_" + slotIdx, rowGo.transform, "", 12, TextAnchor.MiddleLeft,
                    ColPillOn, ColPillOnHover, ColTextWhite, -1f, 22f, 1f,
                    "✓ 允许此槽位被新卡覆盖（悬停显示模型轮廓高亮） | ○ 强制保留当前槽位原饰品不动",
                    "✓ Allow overwrite (hover highlights contour) | ○ Keep current accessory in-place",
                    delegate
                    {
                        bool kept = Loader.KeepAllSlotsFlag || Loader.KeepSlots.Contains(slotIdx);
                        Loader.KeepAllSlotsFlag = false;
                        if (kept) Loader.KeepSlots.Remove(slotIdx);
                        else Loader.KeepSlots.Add(slotIdx);
                        RefreshAllUI(false);
                    });

                // 严禁在滚动视口内嵌套 RectMask2D（Unity 5.6 中内层 RectMask2D 滚出视口时 validRect=false 且 Cull 漏判 m_ForceClip，
                // 会导致子级 [发饰] 关闭 GPU 裁剪并飘出窗外）；改用 Text 原生 Wrap + Truncate 在右侧留白处单行截断
                mainBtn.Label.horizontalOverflow = HorizontalWrapMode.Wrap;
                mainBtn.Label.verticalOverflow = VerticalWrapMode.Truncate;
                SetLabelPadding(mainBtn.Label, 7f, 46f);

                mainBtn.Hover.HighlightKind = ContourHighlighter.TargetAccessory;
                mainBtn.Hover.HighlightIndex = slotIdx;
                mainBtn.Hover.CanHighlight = delegate
                {
                    return _slotCacheIsEmpty != null && slotIdx < _slotCacheIsEmpty.Length && !_slotCacheIsEmpty[slotIdx];
                };

                // 内置右对齐 [发饰] 标签（不可交互，不拦截点击）
                Text hairBadge = CreateText("HairBadge", mainBtn.Go.transform, "", 11, ColBadgeOn, TextAnchor.MiddleRight);
                hairBadge.raycastTarget = false;
                RectTransform hbRect = hairBadge.rectTransform;
                hbRect.anchorMin = new Vector2(1f, 0f);
                hbRect.anchorMax = new Vector2(1f, 1f);
                hbRect.pivot = new Vector2(1f, 0.5f);
                hbRect.sizeDelta = new Vector2(46f, 0f);
                hbRect.anchoredPosition = new Vector2(-6f, 0f);

                // 右侧单行手动移除按钮 ×
                BtnRef rmBtn = CreateButton("SlotRm_" + slotIdx, rowGo.transform, "×", 13, TextAnchor.MiddleCenter,
                    ColRemove, ColRemoveHover, ColTextRemove, 22f, 22f, 0f,
                    "立即移除当前角色此槽位的饰品并清理材质残留（Studio 支持撤销）",
                    "Immediately remove this accessory slot & clean ME/HAC data",
                    delegate
                    {
                        ChaControl active = ReflectionUtil.ActiveChaControl();
                        HashSet<int> one = new HashSet<int>();
                        one.Add(slotIdx);
                        RemoveAccessorySlots(active, one, false);
                        RefreshAllUI(true);
                    });
                rmBtn.Hover.HighlightKind = ContourHighlighter.TargetAccessory;
                rmBtn.Hover.HighlightIndex = slotIdx;
                rmBtn.Hover.CanHighlight = delegate
                {
                    return _slotCacheIsEmpty != null && slotIdx < _slotCacheIsEmpty.Length && !_slotCacheIsEmpty[slotIdx];
                };

                // 空槽位等宽占位（确保非空行与空行高亮条右边缘严格齐平）
                GameObject spacer = CreateRectObj("SlotRmSpacer_" + slotIdx, rowGo.transform);
                AddFixedLayout(spacer, 22f, 22f, 0f);
                spacer.SetActive(false);

                SlotRowRef rowRef = new SlotRowRef();
                rowRef.RowGo = rowGo;
                rowRef.MainBtn = mainBtn;
                rowRef.HairBadge = hairBadge;
                rowRef.RemoveBtn = rmBtn;
                rowRef.RemoveSpacer = spacer;
                rowRef.SlotIndex = slotIdx;
                _slotRows.Add(rowRef);
            }

            for (int i = 0; i < _slotRows.Count; i++)
            {
                bool active = i < count;
                if (_slotRows[i].RowGo.activeSelf != active)
                    _slotRows[i].RowGo.SetActive(active);
            }
        }

        // ===== 状态驱动 UI 刷新（仅在状态变化时刷新，极低开销） =====
        private static void RefreshAllUI(bool forceSlotRebuild)
        {
            if (_canvasGo == null) return;
            bool en = IsEN();
            bool enabled = Plugin.Enabled.Value;
            int tab = Plugin.Tab != null ? Plugin.Tab.Value : 0;

            // 方案 B：开启态 100% 全不透明；关闭态标题栏与主底板单层统一 0.74f 半透明，去内层背景叠色
            if (_titleBg != null) _titleBg.color = enabled ? ColTitleBg : ColTitleBgOff;
            if (_bodyBg != null) _bodyBg.color = enabled ? ColWinBg : ColWinBgOff;
            _titleText.text = T(en, "部分读取 v" + Plugin.Version, "Partial Load v" + Plugin.Version);
            _titleText.color = enabled ? ColTextWhite : ColTextOffStrong;
            if (_gripText != null) _gripText.color = enabled ? ColTextMuted : ColTextOffDim;

            // 顶部总开关：关闭态保留清晰白字与 1px 亮灰边框，方便随时重新开启
            SetBtnVisual(_btnEnable, enabled ? T(en, "● 已开启", "● ON") : T(en, "○ 已关闭", "○ OFF"),
                enabled ? ColEnableOn : ColEnableOff, enabled ? ColEnableOnHover : ColEnableOffHover,
                ColTextWhite);
            if (_enableBorderGo != null) _enableBorderGo.SetActive(!enabled);

            // 顶部其余工具按钮在关闭态同步融入去饱和半透明层次（仍保持可点击切换查看/撤销/隐藏）
            SetBtnVisual(_btnTabChara, T(en, "人物卡", "Chara"),
                enabled ? (tab == 0 ? ColTabOn : ColTabOff) : (tab == 0 ? ColOffPillOn : ColOffBtn),
                enabled ? (tab == 0 ? ColTabOnHover : ColTabOffHover) : ColOffBtnHover,
                enabled ? (tab == 0 ? ColTextWhite : ColTextMuted) : (tab == 0 ? ColTextOffStrong : ColTextOffMuted));

            SetBtnVisual(_btnTabCoord, T(en, "服装卡", "Coord"),
                enabled ? (tab == 1 ? ColTabOn : ColTabOff) : (tab == 1 ? ColOffPillOn : ColOffBtn),
                enabled ? (tab == 1 ? ColTabOnHover : ColTabOffHover) : ColOffBtnHover,
                enabled ? (tab == 1 ? ColTextWhite : ColTextMuted) : (tab == 1 ? ColTextOffStrong : ColTextOffMuted));

            SetBtnVisual(_btnPresetsToggle, T(en, "预设管理", "Presets"),
                enabled ? (_presetOpen ? ColTabOn : ColSmall) : (_presetOpen ? ColOffPillOn : ColOffBtn),
                enabled ? (_presetOpen ? ColTabOnHover : ColSmallHover) : ColOffBtnHover,
                enabled ? ColTextWhite : ColTextOffStrong);

            SetBtnVisual(_btnUndo, T(en, "↩ 撤销", "↩ Undo"),
                enabled ? ColWarn : ColOffBtn,
                enabled ? ColWarnHover : ColOffBtnHover,
                enabled ? ColTextWhite : ColTextOffStrong);
            _btnUndo.Go.SetActive(Loader.HasUndo);

            SetBtnVisual(_btnClose, "×",
                enabled ? ColSmall : ColOffBtn,
                enabled ? ColSmallHover : ColOffBtnHover,
                enabled ? ColTextWhite : ColTextOffStrong);

            // 页签切换
            _charaPanelGo.SetActive(tab == 0);
            _coordPanelGo.SetActive(tab == 1);

            Color smallBg = enabled ? ColSmall : ColOffBtn;
            Color smallHover = enabled ? ColSmallHover : ColOffBtnHover;
            Color smallTxt = enabled ? ColTextWhite : ColTextOffMuted;
            Color hdrTxt = enabled ? ColTextHeader : ColTextOffMuted;

            if (tab == 0)
            {
                _charaCanvasGroup.alpha = 1f;
                _charaCanvasGroup.interactable = enabled;

                SetBtnVisual(_btnPresetFace, T(en, "仅换脸", "Face"), smallBg, smallHover, smallTxt);
                SetBtnVisual(_btnPresetBody, T(en, "仅换身体", "Body"), smallBg, smallHover, smallTxt);
                SetBtnVisual(_btnPresetSkinMat, T(en, "仅换体肤材质", "Skin Mat"), smallBg, smallHover, smallTxt);
                SetBtnVisual(_btnPresetHair, T(en, "仅换发", "Hair+Acc"), smallBg, smallHover, smallTxt);
                SetBtnVisual(_btnPresetOutfit, T(en, "仅换装", "Outfit"), smallBg, smallHover, smallTxt);
                SetBtnVisual(_btnCharAllNone, Plugin.AllCharacterSelected() ? T(en, "全不选", "None") : T(en, "全选", "All"), smallBg, smallHover, smallTxt);
                SetBtnVisual(_btnCharInvert, T(en, "反选", "Inv"), smallBg, smallHover, smallTxt);

                _hdrBaseText.text = T(en, "基础形态", "Base"); _hdrBaseText.color = hdrTxt;
                _hdrClothesText.text = T(en, "服装与饰品", "Clothes & Accessories"); _hdrClothesText.color = hdrTxt;
                _hdrSkinText.text = T(en, "皮肤与眼贴图 (KSOX)", "Skin & Eye Overlays (KSOX)"); _hdrSkinText.color = hdrTxt;
                _hdrBoneMatText.text = T(en, "骨骼 (ABMX) 与材质 (ME)", "Bones (ABMX) & Materials (ME)"); _hdrBoneMatText.color = hdrTxt;

                for (int i = 0; i < 19; i++)
                {
                    bool on = GetCharOption(i);
                    string txt = (on ? "✓ " : "○ ") + (en ? CharLabels[i, 1] : CharLabels[i, 0]);
                    SetBtnVisual(_charPills[i], txt,
                        enabled ? (on ? ColPillOn : ColPillOff) : (on ? ColOffPillOn : ColOffBtn),
                        enabled ? (on ? ColPillOnHover : ColPillOffHover) : ColOffBtnHover,
                        enabled ? (on ? ColTextWhite : ColTextMuted) : (on ? ColTextOffMuted : ColTextOffDim));
                }
            }
            else
            {
                _coordCanvasGroup.alpha = 1f;
                _coordCanvasGroup.interactable = enabled;

                SetBtnVisual(_btnCoordKeepHair, T(en, "换装保发饰", "Keep Hair"), smallBg, smallHover, smallTxt);
                SetBtnVisual(_btnCoordAppendPreset, T(en, "仅追加饰品", "Append Acc"), smallBg, smallHover, smallTxt);

                SetBtnVisual(_btnModeToggle,
                    Loader.AppendMode ? T(en, "饰品:追加空槽", "Acc:Append") : T(en, "饰品:覆盖", "Acc:Replace"),
                    enabled ? (Loader.AppendMode ? ColTabOn : ColSmall) : (Loader.AppendMode ? ColOffPillOn : ColOffBtn),
                    enabled ? (Loader.AppendMode ? ColTabOnHover : ColSmallHover) : ColOffBtnHover,
                    smallTxt);

                SetBtnVisual(_btnDetailToggle,
                    _detailed ? T(en, "细分 ▴", "Detail ▴") : T(en, "细分 ▾", "Detail ▾"),
                    enabled ? (_detailed ? ColTabOn : ColSmall) : (_detailed ? ColOffPillOn : ColOffBtn),
                    enabled ? (_detailed ? ColTabOnHover : ColSmallHover) : ColOffBtnHover,
                    smallTxt);

                SetBtnVisual(_btnCoordAllNone, Plugin.AllCoordinateMainSelected() ? T(en, "全不选", "None") : T(en, "全选", "All"), smallBg, smallHover, smallTxt);
                SetBtnVisual(_btnCoordInvert, T(en, "反选", "Inv"), smallBg, smallHover, smallTxt);

                for (int i = 0; i < 6; i++)
                {
                    bool on = GetCoordOption(i);
                    string txt = (on ? "✓ " : "○ ") + (en ? CoordLabels[i, 1] : CoordLabels[i, 0]);
                    SetBtnVisual(_coordPills[i], txt,
                        enabled ? (on ? ColPillOn : ColPillOff) : (on ? ColOffPillOn : ColOffBtn),
                        enabled ? (on ? ColPillOnHover : ColPillOffHover) : ColOffBtnHover,
                        enabled ? (on ? ColTextWhite : ColTextMuted) : (on ? ColTextOffMuted : ColTextOffDim));
                }

                _detailRowGo.SetActive(_detailed);
                if (_detailed)
                {
                    // 关闭态隐藏内层双栏背景，杜绝与主底板双层叠色
                    if (_partsBoxBg != null) { _partsBoxBg.enabled = enabled; _partsBoxBg.color = ColSubBg; }
                    if (_slotsBoxBg != null) { _slotsBoxBg.enabled = enabled; _slotsBoxBg.color = ColSubBg; }
                    if (_scrollTrackBg != null) _scrollTrackBg.color = enabled ? ColScrollTrack : ColScrollTrackOff;
                    if (_scrollThumbBg != null) _scrollThumbBg.color = enabled ? ColScrollThumb : ColScrollThumbOff;

                    _lblPartsText.text = T(en, "服装部位", "Parts");
                    _lblPartsText.color = enabled ? ColTextWhite : ColTextOffMuted;
                    bool allParts = true;
                    for (int i = 0; i < 9; i++) if (!GetKind(i)) { allParts = false; break; }
                    SetBtnVisual(_btnPartsAllNone, allParts ? T(en, "全不", "None") : T(en, "全选", "All"), smallBg, smallHover, smallTxt);
                    SetBtnVisual(_btnPartsInvert, T(en, "反选", "Inv"), smallBg, smallHover, smallTxt);

                    for (int i = 0; i < 9; i++)
                    {
                        bool on = GetKind(i);
                        string txt = (on ? "✓ " : "○ ") + (en ? PartLabelsEn[i] : PartLabelsCn[i]);
                        SetBtnVisual(_partPills[i], txt,
                            enabled ? (on ? ColPillOn : ColPillOff) : (on ? ColOffPillOn : ColOffBtn),
                            enabled ? (on ? ColPillOnHover : ColPillOffHover) : ColOffBtnHover,
                            enabled ? (on ? ColTextWhite : ColTextMuted) : (on ? ColTextOffMuted : ColTextOffDim));
                    }

                    ChaControl active = ReflectionUtil.ActiveChaControl();
                    ChaFileAccessory.PartsInfo[] parts = ReflectionUtil.GetCurrentParts(active);
                    int count = Math.Max(20, parts != null ? parts.Length : 20);
                    if (forceSlotRebuild) InvalidateSlotCache();
                    EnsureSlotCache(active, parts, count);
                    RefreshSlotRowsVisual(active, count);
                }
            }

            _lastStatusKey = "";
            RefreshPresetPanelVisual();
            ApplyWindowRect();
            RefreshFooterNow();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_winRect);
            if (_presetOpen && _presetWinRect != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_presetWinRect);
        }

        // ===== 右侧独立预设管理浮窗（方案 C：纯代码 UGUI，单层 RectMask2D，智能贴靠 + 可拖拽） =====
        private static void BuildPresetFloatingWindow(Transform canvasParent)
        {
            _presetWinGo = CreateRectObj("PresetWindowPanel", canvasParent);
            _presetWinRect = _presetWinGo.GetComponent<RectTransform>();
            _presetWinRect.anchorMin = new Vector2(0f, 1f);
            _presetWinRect.anchorMax = new Vector2(0f, 1f);
            _presetWinRect.pivot = new Vector2(0f, 1f);
            _presetWinRect.sizeDelta = new Vector2(PresetWinWidth, 280f);

            VerticalLayoutGroup winVlg = _presetWinGo.AddComponent<VerticalLayoutGroup>();
            winVlg.padding = new RectOffset(0, 0, 0, 0);
            winVlg.spacing = 0f;
            winVlg.childAlignment = TextAnchor.UpperLeft;
            winVlg.childControlWidth = true;
            winVlg.childControlHeight = true;
            winVlg.childForceExpandWidth = true;
            winVlg.childForceExpandHeight = false;

            ContentSizeFitter fitter = _presetWinGo.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // 1) 副窗标题栏（可拖拽 + 右侧关闭 ×）
            GameObject titleBar = CreateRectObj("PresetTitleBar", _presetWinGo.transform);
            _presetTitleBg = titleBar.AddComponent<Image>();
            _presetTitleBg.color = ColTitleBg;
            _presetTitleBg.raycastTarget = true;
            titleBar.AddComponent<PresetDragSurfaceHandler>();
            AddFixedLayout(titleBar, -1f, 26f, 1f);

            HorizontalLayoutGroup tHlg = titleBar.AddComponent<HorizontalLayoutGroup>();
            tHlg.padding = new RectOffset(8, 4, 2, 2);
            tHlg.spacing = 4f;
            tHlg.childAlignment = TextAnchor.MiddleLeft;
            tHlg.childControlWidth = true;
            tHlg.childControlHeight = true;
            tHlg.childForceExpandWidth = false;
            tHlg.childForceExpandHeight = false;

            GameObject titleTextGo = CreateRectObj("PresetTitleLabelWrap", titleBar.transform);
            AddFixedLayout(titleTextGo, -1f, 22f, 1f);
            _presetTitleText = CreateText("PresetTitleText", titleTextGo.transform, "", 12, ColTextWhite, TextAnchor.MiddleLeft);
            _presetTitleText.raycastTarget = false;
            StretchFull(_presetTitleText.rectTransform, 0f, 0f, 0f, 0f);

            _btnPresetClose = CreateButton("BtnPresetClose", titleBar.transform, "×", 13, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 22f, 22f, 0f,
                "关闭预设管理浮窗",
                "Close preset manager window",
                delegate
                {
                    _presetOpen = false;
                    _presetDeleteConfirmPath = null;
                    _presetDeleteConfirmUntil = 0f;
                    RefreshAllUI(false);
                });

            // 2) 副窗主底板（单层底色，可拖拽）
            GameObject bodyGo = CreateRectObj("PresetBody", _presetWinGo.transform);
            _presetBodyBg = bodyGo.AddComponent<Image>();
            _presetBodyBg.color = ColWinBg;
            _presetBodyBg.raycastTarget = true;
            bodyGo.AddComponent<PresetDragSurfaceHandler>();

            VerticalLayoutGroup bodyVlg = bodyGo.AddComponent<VerticalLayoutGroup>();
            bodyVlg.padding = new RectOffset(8, 8, 8, 8);
            bodyVlg.spacing = 6f;
            bodyVlg.childAlignment = TextAnchor.UpperLeft;
            bodyVlg.childControlWidth = true;
            bodyVlg.childControlHeight = true;
            bodyVlg.childForceExpandWidth = true;
            bodyVlg.childForceExpandHeight = false;

            // 输入框行
            GameObject inpGo = CreateRectObj("PresetNameInput", bodyGo.transform);
            AddFixedLayout(inpGo, -1f, 25f, 1f);
            _presetInputBg = inpGo.AddComponent<Image>();
            _presetInputBg.color = ColInputBg;
            _presetInputBg.raycastTarget = true;
            _presetInputBorderGo = CreateButtonBorderFrame(inpGo.transform, ColInputBorder);

            _presetNameInput = inpGo.AddComponent<InputField>();
            _presetNameInput.targetGraphic = _presetInputBg;
            _presetNameInput.lineType = InputField.LineType.SingleLine;
            _presetNameInput.characterLimit = 48;
            _presetNameInput.caretColor = ColTextWhite;
            _presetNameInput.selectionColor = new Color(71f / 255f, 123f / 255f, 184f / 255f, 0.45f);
            Navigation noNav = new Navigation();
            noNav.mode = Navigation.Mode.None;
            _presetNameInput.navigation = noNav;

            _presetInputPlaceholder = CreateText("Placeholder", inpGo.transform, "", 11, ColTextMuted, TextAnchor.MiddleLeft);
            _presetInputPlaceholder.horizontalOverflow = HorizontalWrapMode.Wrap;
            _presetInputPlaceholder.verticalOverflow = VerticalWrapMode.Truncate;
            _presetInputPlaceholder.raycastTarget = false;
            StretchFull(_presetInputPlaceholder.rectTransform, 6f, 6f, 0f, 0f);

            _presetInputText = CreateText("Text", inpGo.transform, "", 12, ColTextWhite, TextAnchor.MiddleLeft);
            _presetInputText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _presetInputText.verticalOverflow = VerticalWrapMode.Truncate;
            _presetInputText.raycastTarget = false;
            StretchFull(_presetInputText.rectTransform, 6f, 6f, 0f, 0f);

            _presetNameInput.textComponent = _presetInputText;
            _presetNameInput.placeholder = _presetInputPlaceholder;
            _presetNameInput.onEndEdit.AddListener(delegate
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                    HandleSavePresetClick();
            });

            // 操作按钮行：保存当前 + 刷新 + 打开目录
            GameObject actionRow = CreateHRow("PresetActions", bodyGo.transform, 4f, 24f);
            _btnPresetSave = CreateButton("BtnPresetSave", actionRow.transform, "", 12, TextAnchor.MiddleCenter,
                ColEnableOn, ColEnableOnHover, ColTextWhite, -1f, 24f, 1.2f,
                "将当前面板勾选保存为独立 .ini 预设文件（同名自动覆盖，留空自动命名）",
                "Save current selections to a standalone .ini preset (auto-names if empty)",
                delegate { HandleSavePresetClick(); });

            _btnPresetRefresh = CreateButton("BtnPresetRefresh", actionRow.transform, "", 11, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 44f, 24f, 0f,
                "重新扫描预设文件夹（手动放进他人 .ini 后点此刷新）",
                "Rescan preset folder for newly added .ini files",
                delegate
                {
                    ReloadPresetCache();
                    Loader.StatusMessage = IsEN()
                        ? ("Refreshed presets (" + _presetEntries.Count + ").")
                        : ("已刷新预设列表（共 " + _presetEntries.Count + " 项）。");
                    RefreshAllUI(false);
                });

            _btnPresetOpenDir = CreateButton("BtnPresetOpenDir", actionRow.transform, "", 11, TextAnchor.MiddleCenter,
                ColSmall, ColSmallHover, ColTextWhite, 68f, 24f, 0f,
                "在资源管理器中打开预设文件夹，方便备份或分享 .ini 文件",
                "Open preset folder in Explorer to back up or share .ini files",
                delegate { PresetManager.OpenPresetFolder(Plugin.Tab != null && Plugin.Tab.Value == 1); });

            // 预设列表滚动容器（单层 Viewport RectMask2D，绝不在行内嵌套 RectMask2D）
            GameObject listBox = CreateRectObj("PresetListBox", bodyGo.transform);
            _presetListBoxBg = listBox.AddComponent<Image>();
            _presetListBoxBg.color = ColSubBg;
            _presetListBoxBg.raycastTarget = true;
            AddFixedLayout(listBox, -1f, PresetListHeight, 1f);

            ScrollRect sr = listBox.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.inertia = false;
            sr.scrollSensitivity = 26f;

            GameObject vpGo = CreateRectObj("Viewport", listBox.transform);
            RectTransform vpRect = vpGo.GetComponent<RectTransform>();
            vpRect.anchorMin = Vector2.zero;
            vpRect.anchorMax = Vector2.one;
            vpRect.offsetMin = new Vector2(5f, 5f);
            vpRect.offsetMax = new Vector2(-15f, -5f);
            vpGo.AddComponent<RectMask2D>();
            Image vpImg = vpGo.AddComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            vpImg.raycastTarget = true;
            sr.viewport = vpRect;

            GameObject contentGo = CreateRectObj("Content", vpGo.transform);
            _presetContentRect = contentGo.GetComponent<RectTransform>();
            _presetContentRect.anchorMin = new Vector2(0f, 1f);
            _presetContentRect.anchorMax = new Vector2(1f, 1f);
            _presetContentRect.pivot = new Vector2(0.5f, 1f);
            _presetContentRect.anchoredPosition = Vector2.zero;
            _presetContentRect.sizeDelta = Vector2.zero;

            VerticalLayoutGroup cVlg = contentGo.AddComponent<VerticalLayoutGroup>();
            cVlg.padding = new RectOffset(0, 2, 0, 2);
            cVlg.spacing = 4f;
            cVlg.childAlignment = TextAnchor.UpperLeft;
            cVlg.childControlWidth = true;
            cVlg.childControlHeight = true;
            cVlg.childForceExpandWidth = true;
            cVlg.childForceExpandHeight = false;

            ContentSizeFitter cFitter = contentGo.AddComponent<ContentSizeFitter>();
            cFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            cFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.content = _presetContentRect;

            // 空列表提示文本
            GameObject emptyWrap = CreateRectObj("PresetEmptyWrap", _presetContentRect);
            AddFixedLayout(emptyWrap, -1f, 56f, 1f);
            _presetEmptyText = CreateText("PresetEmptyText", emptyWrap.transform, "", 11, ColTextMuted, TextAnchor.MiddleCenter);
            _presetEmptyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _presetEmptyText.verticalOverflow = VerticalWrapMode.Overflow;
            _presetEmptyText.raycastTarget = false;
            StretchFull(_presetEmptyText.rectTransform, 6f, 6f, 4f, 4f);

            // 垂直滚动条
            GameObject sbGo = CreateRectObj("PresetScrollbar", listBox.transform);
            RectTransform sbRect = sbGo.GetComponent<RectTransform>();
            sbRect.anchorMin = new Vector2(1f, 0f);
            sbRect.anchorMax = new Vector2(1f, 1f);
            sbRect.pivot = new Vector2(1f, 0.5f);
            sbRect.sizeDelta = new Vector2(8f, -10f);
            sbRect.anchoredPosition = new Vector2(-4f, 0f);

            _presetScrollTrackBg = sbGo.AddComponent<Image>();
            _presetScrollTrackBg.color = ColScrollTrack;
            _presetScrollTrackBg.raycastTarget = true;

            GameObject slideArea = CreateRectObj("SlidingArea", sbGo.transform);
            StretchFull(slideArea.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

            GameObject handleGo = CreateRectObj("Handle", slideArea.transform);
            RectTransform handleRect = handleGo.GetComponent<RectTransform>();
            StretchFull(handleRect, 0f, 0f, 0f, 0f);
            _presetScrollThumbBg = handleGo.AddComponent<Image>();
            _presetScrollThumbBg.color = ColScrollThumb;
            _presetScrollThumbBg.raycastTarget = true;

            Scrollbar sb = sbGo.AddComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.handleRect = handleRect;
            sb.targetGraphic = _presetScrollThumbBg;
            sb.navigation = noNav;
            sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            _presetWinGo.SetActive(false);
        }

        private static void ReloadPresetCache()
        {
            int tab = Plugin.Tab != null ? Plugin.Tab.Value : 0;
            _presetCacheTab = tab;
            _presetEntries = PresetManager.ListPresets(tab == 1);
        }

        private static void HandleSavePresetClick()
        {
            bool en = IsEN();
            bool isCoord = Plugin.Tab != null && Plugin.Tab.Value == 1;
            string rawName = _presetNameInput != null ? _presetNameInput.text : "";
            string savedName;
            string err;
            if (PresetManager.SaveCurrentAsPreset(isCoord, rawName, en, out savedName, out err))
            {
                if (_presetNameInput != null) _presetNameInput.text = "";
                _presetDeleteConfirmPath = null;
                _presetDeleteConfirmUntil = 0f;
                ReloadPresetCache();
                Loader.StatusMessage = en
                    ? ("Saved preset: " + savedName)
                    : ("已保存预设: " + savedName);
                RefreshAllUI(false);
            }
            else
            {
                Loader.StatusMessage = en
                    ? ("Save preset failed: " + err)
                    : ("保存预设失败: " + err);
                RefreshFooterNow();
            }
        }

        private static void EnsurePresetRowPool(int count)
        {
            while (_presetRows.Count < count)
            {
                int rowIdx = _presetRows.Count;
                GameObject rowGo = CreateHRow("PresetRow_" + rowIdx, _presetContentRect, 4f, 24f);

                BtnRef mainBtn = CreateButton("PresetItem_" + rowIdx, rowGo.transform, "", 12, TextAnchor.MiddleLeft,
                    ColPillOff, ColPillOffHover, ColTextWhite, -1f, 24f, 1f,
                    "点击一键应用此预设的全部勾选状态",
                    "Click to apply this preset's selections",
                    delegate
                    {
                        if (rowIdx < 0 || rowIdx >= _presetEntries.Count) return;
                        PresetManager.PresetEntry entry = _presetEntries[rowIdx];
                        PresetManager.ApplyPreset(entry);
                        _presetDeleteConfirmPath = null;
                        _presetDeleteConfirmUntil = 0f;
                        Loader.StatusMessage = IsEN()
                            ? ("Applied preset: " + entry.Name + " (" + entry.CountLabel + ")")
                            : ("已应用预设: " + entry.Name + " (" + entry.CountLabel + ")");
                        RefreshAllUI(false);
                    });
                mainBtn.Label.horizontalOverflow = HorizontalWrapMode.Wrap;
                mainBtn.Label.verticalOverflow = VerticalWrapMode.Truncate;
                SetLabelPadding(mainBtn.Label, 6f, 40f);

                Text countLbl = CreateText("PresetCount", mainBtn.Go.transform, "", 10, ColTextMuted, TextAnchor.MiddleRight);
                countLbl.raycastTarget = false;
                RectTransform cntRt = countLbl.rectTransform;
                cntRt.anchorMin = new Vector2(1f, 0f);
                cntRt.anchorMax = new Vector2(1f, 1f);
                cntRt.pivot = new Vector2(1f, 0.5f);
                cntRt.sizeDelta = new Vector2(38f, 0f);
                cntRt.anchoredPosition = new Vector2(-4f, 0f);

                BtnRef owBtn = CreateButton("PresetOverwrite_" + rowIdx, rowGo.transform, "", 11, TextAnchor.MiddleCenter,
                    ColSmall, ColSmallHover, ColTextWhite, 38f, 24f, 0f,
                    "用当前面板勾选覆盖保存此预设",
                    "Overwrite this preset with current selections",
                    delegate
                    {
                        if (rowIdx < 0 || rowIdx >= _presetEntries.Count) return;
                        PresetManager.PresetEntry entry = _presetEntries[rowIdx];
                        string err;
                        if (PresetManager.OverwritePreset(entry, out err))
                        {
                            _presetDeleteConfirmPath = null;
                            _presetDeleteConfirmUntil = 0f;
                            ReloadPresetCache();
                            Loader.StatusMessage = IsEN()
                                ? ("Overwrote preset: " + entry.Name)
                                : ("已覆盖更新预设: " + entry.Name);
                            RefreshAllUI(false);
                        }
                        else
                        {
                            Loader.StatusMessage = IsEN()
                                ? ("Overwrite failed: " + err)
                                : ("覆盖预设失败: " + err);
                            RefreshFooterNow();
                        }
                    });

                BtnRef delBtn = CreateButton("PresetDel_" + rowIdx, rowGo.transform, "×", 12, TextAnchor.MiddleCenter,
                    ColRemove, ColRemoveHover, ColTextRemove, 24f, 24f, 0f,
                    "删除此预设文件（3 秒内二次点击确认）",
                    "Delete this preset file (click again within 3s to confirm)",
                    delegate
                    {
                        if (rowIdx < 0 || rowIdx >= _presetEntries.Count) return;
                        PresetManager.PresetEntry entry = _presetEntries[rowIdx];
                        bool confirming = !string.IsNullOrEmpty(_presetDeleteConfirmPath)
                            && string.Equals(_presetDeleteConfirmPath, entry.FilePath, StringComparison.OrdinalIgnoreCase)
                            && Time.realtimeSinceStartup < _presetDeleteConfirmUntil;
                        if (confirming)
                        {
                            _presetDeleteConfirmPath = null;
                            _presetDeleteConfirmUntil = 0f;
                            string err;
                            if (PresetManager.DeletePreset(entry, out err))
                            {
                                ReloadPresetCache();
                                Loader.StatusMessage = IsEN()
                                    ? ("Deleted preset: " + entry.Name)
                                    : ("已删除预设: " + entry.Name);
                            }
                            else
                            {
                                Loader.StatusMessage = IsEN()
                                    ? ("Delete failed: " + err)
                                    : ("删除预设失败: " + err);
                            }
                            RefreshAllUI(false);
                        }
                        else
                        {
                            _presetDeleteConfirmPath = entry.FilePath;
                            _presetDeleteConfirmUntil = Time.realtimeSinceStartup + 3f;
                            Loader.StatusMessage = IsEN()
                                ? ("Click '?' within 3s to delete preset: " + entry.Name)
                                : ("请在 3 秒内再次点击 “?” 确认删除预设: " + entry.Name);
                            RefreshPresetPanelVisual();
                            RefreshFooterNow();
                        }
                    });

                PresetRowRef r = new PresetRowRef();
                r.RowGo = rowGo;
                r.MainBtn = mainBtn;
                r.CountLabel = countLbl;
                r.OverwriteBtn = owBtn;
                r.DeleteBtn = delBtn;
                r.RowIndex = rowIdx;
                _presetRows.Add(r);
            }

            for (int i = 0; i < _presetRows.Count; i++)
            {
                bool active = i < count;
                if (_presetRows[i].RowGo.activeSelf != active)
                    _presetRows[i].RowGo.SetActive(active);
            }
        }

        private static void RefreshPresetPanelVisual()
        {
            if (_presetWinGo == null) return;
            if (!_presetOpen)
            {
                if (_presetWinGo.activeSelf) _presetWinGo.SetActive(false);
                return;
            }
            if (!_presetWinGo.activeSelf) _presetWinGo.SetActive(true);

            int tab = Plugin.Tab != null ? Plugin.Tab.Value : 0;
            if (_presetCacheTab != tab)
            {
                _presetDeleteConfirmPath = null;
                _presetDeleteConfirmUntil = 0f;
                ReloadPresetCache();
            }

            bool en = IsEN();
            bool enabled = Plugin.Enabled.Value;
            Color smallBg = enabled ? ColSmall : ColOffBtn;
            Color smallHover = enabled ? ColSmallHover : ColOffBtnHover;
            Color smallTxt = enabled ? ColTextWhite : ColTextOffStrong;

            if (_presetTitleBg != null) _presetTitleBg.color = enabled ? ColTitleBg : ColTitleBgOff;
            if (_presetBodyBg != null) _presetBodyBg.color = enabled ? ColWinBg : ColWinBgOff;
            if (_presetTitleText != null)
            {
                _presetTitleText.text = tab == 0
                    ? T(en, "人物卡自定义预设", "Chara Presets")
                    : T(en, "服装卡自定义预设", "Coord Presets");
                _presetTitleText.color = enabled ? ColTextWhite : ColTextOffStrong;
            }
            SetBtnVisual(_btnPresetClose, "×", smallBg, smallHover, smallTxt);

            if (_presetInputBg != null) _presetInputBg.color = enabled ? ColInputBg : ColInputBgOff;
            if (_presetInputBorderGo != null) _presetInputBorderGo.SetActive(enabled);
            if (_presetInputText != null) _presetInputText.color = enabled ? ColTextWhite : ColTextOffStrong;
            if (_presetInputPlaceholder != null)
            {
                _presetInputPlaceholder.text = T(en, "输入预设名称...", "Preset name...");
                _presetInputPlaceholder.color = enabled ? ColTextMuted : ColTextOffDim;
            }

            SetBtnVisual(_btnPresetSave, T(en, "+ 保存当前", "+ Save"),
                enabled ? ColEnableOn : ColOffPillOn,
                enabled ? ColEnableOnHover : ColOffBtnHover,
                enabled ? ColTextWhite : ColTextOffStrong);
            SetBtnVisual(_btnPresetRefresh, T(en, "刷新", "Sync"), smallBg, smallHover, smallTxt);
            SetBtnVisual(_btnPresetOpenDir, T(en, "打开目录", "Folder"), smallBg, smallHover, smallTxt);

            if (_presetListBoxBg != null) { _presetListBoxBg.enabled = enabled; _presetListBoxBg.color = ColSubBg; }
            if (_presetScrollTrackBg != null) _presetScrollTrackBg.color = enabled ? ColScrollTrack : ColScrollTrackOff;
            if (_presetScrollThumbBg != null) _presetScrollThumbBg.color = enabled ? ColScrollThumb : ColScrollThumbOff;

            int count = _presetEntries != null ? _presetEntries.Count : 0;
            if (_presetEmptyText != null && _presetEmptyText.transform.parent != null)
            {
                _presetEmptyText.transform.parent.gameObject.SetActive(count == 0);
                _presetEmptyText.text = T(en,
                    "暂无自定义预设\n调整勾选后输入名称点击保存",
                    "No custom presets yet\nPick options and click Save");
                _presetEmptyText.color = enabled ? ColTextMuted : ColTextOffDim;
            }

            EnsurePresetRowPool(count);
            for (int i = 0; i < count; i++)
            {
                PresetManager.PresetEntry entry = _presetEntries[i];
                PresetRowRef row = _presetRows[i];
                bool matched = PresetManager.MatchesCurrent(entry);
                string txt = (matched ? "✓ " : "  ") + entry.Name;

                SetBtnVisual(row.MainBtn, txt,
                    enabled ? (matched ? ColPresetActive : ColPillOff) : (matched ? ColOffPillOn : ColOffBtn),
                    enabled ? (matched ? ColPresetActiveHover : ColPillOffHover) : ColOffBtnHover,
                    enabled ? (matched ? ColTextWhite : ColTextWhite) : (matched ? ColTextOffStrong : ColTextOffMuted));

                row.CountLabel.text = entry.CountLabel;
                row.CountLabel.color = enabled ? (matched ? ColTextTip : ColTextMuted) : ColTextOffDim;

                SetBtnVisual(row.OverwriteBtn, T(en, "覆盖", "Save"), smallBg, smallHover, smallTxt);

                bool confirming = !string.IsNullOrEmpty(_presetDeleteConfirmPath)
                    && string.Equals(_presetDeleteConfirmPath, entry.FilePath, StringComparison.OrdinalIgnoreCase)
                    && Time.realtimeSinceStartup < _presetDeleteConfirmUntil;
                SetBtnVisual(row.DeleteBtn, confirming ? "?" : "×",
                    enabled ? (confirming ? ColDanger : ColRemove) : ColOffRemove,
                    enabled ? (confirming ? ColDangerHover : ColRemoveHover) : ColOffRemove,
                    enabled ? (confirming ? ColTextWhite : ColTextRemove) : ColTextOffDim);
            }
        }

        private static void RefreshSlotRowsVisual(ChaControl active, int count)
        {
            bool en = IsEN();
            bool enabled = Plugin.Enabled.Value;
            Color smallBg = enabled ? ColSmall : ColOffBtn;
            Color smallHover = enabled ? ColSmallHover : ColOffBtnHover;
            Color smallTxt = enabled ? ColTextWhite : ColTextOffMuted;

            _lblSlotsText.text = T(en, "饰品槽位", "Slots");
            _lblSlotsText.color = enabled ? ColTextWhite : ColTextOffMuted;
            bool allAllowed = IsAllSlotsAllowed(count);
            SetBtnVisual(_btnSlotsAllKeep, allAllowed ? T(en, "全保留", "Keep") : T(en, "全允许", "Allow"), smallBg, smallHover, smallTxt);
            SetBtnVisual(_btnSlotsInvert, T(en, "反选", "Inv"), smallBg, smallHover, smallTxt);

            int selectedNonEmpty = 0;
            for (int i = 0; i < count; i++)
            {
                bool isEmpty = _slotCacheIsEmpty == null || i >= _slotCacheIsEmpty.Length || _slotCacheIsEmpty[i];
                if (isEmpty) continue;
                bool kept = Loader.KeepAllSlotsFlag || Loader.KeepSlots.Contains(i);
                if (!kept) selectedNonEmpty++;
            }

            bool canRemove = enabled && selectedNonEmpty > 0 && active != null;
            _btnRemoveSelected.Button.interactable = canRemove;
            SetBtnVisual(_btnRemoveSelected, T(en, "移除选中(" + selectedNonEmpty + ")", "Del(" + selectedNonEmpty + ")"),
                enabled ? (canRemove ? ColRemove : ColRemoveDisabled) : ColOffRemove,
                enabled ? (canRemove ? ColRemoveHover : ColRemoveDisabled) : ColOffRemove,
                enabled ? (canRemove ? ColTextRemove : ColTextMuted) : ColTextOffDim);

            RefreshClearAllButtonVisual();

            EnsureSlotRowPool(count);
            string badgeText = T(en, "[发饰]", "[Hair]");

            for (int i = 0; i < count; i++)
            {
                SlotRowRef row = _slotRows[i];
                bool isHair = _slotCacheIsHair != null && i < _slotCacheIsHair.Length && _slotCacheIsHair[i];
                bool isEmpty = _slotCacheIsEmpty == null || i >= _slotCacheIsEmpty.Length || _slotCacheIsEmpty[i];
                bool kept = Loader.KeepAllSlotsFlag || Loader.KeepSlots.Contains(i);
                bool loadThis = !kept;

                string name = (_slotCacheNames != null && i < _slotCacheNames.Length) ? _slotCacheNames[i] : "";
                string txt = (loadThis ? "✓ " : "○ ") + name;

                SetBtnVisual(row.MainBtn, txt,
                    enabled ? (loadThis ? ColPillOn : ColPillOff) : (loadThis ? ColOffPillOn : ColOffBtn),
                    enabled ? (loadThis ? ColPillOnHover : ColPillOffHover) : ColOffBtnHover,
                    enabled ? (loadThis ? ColTextWhite : ColTextMuted) : (loadThis ? ColTextOffMuted : ColTextOffDim));

                if (isHair)
                {
                    row.HairBadge.text = badgeText;
                    row.HairBadge.color = enabled ? (loadThis ? ColBadgeOn : ColBadgeOff) : ColBadgeDisabled;
                    SetLabelPadding(row.MainBtn.Label, 7f, 46f);
                }
                else
                {
                    row.HairBadge.text = "";
                    SetLabelPadding(row.MainBtn.Label, 7f, 8f);
                }

                SetBtnVisual(row.RemoveBtn, "×",
                    enabled ? ColRemove : ColOffRemove,
                    enabled ? ColRemoveHover : ColOffRemove,
                    enabled ? ColTextRemove : ColTextOffDim);
                row.RemoveBtn.Go.SetActive(!isEmpty);
                row.RemoveSpacer.SetActive(isEmpty);
            }
        }

        private static void RefreshClearAllButtonVisual()
        {
            if (_btnClearAll == null) return;
            bool en = IsEN();
            bool enabled = Plugin.Enabled.Value;
            bool confirming = enabled && Time.realtimeSinceStartup < _clearConfirmUntil;
            SetBtnVisual(_btnClearAll,
                confirming ? T(en, "确认清空?", "Confirm?") : T(en, "清空全部", "Clear All"),
                enabled ? (confirming ? ColDanger : ColRemove) : ColOffRemove,
                enabled ? (confirming ? ColDangerHover : ColRemoveHover) : ColOffRemove,
                enabled ? (confirming ? ColTextWhite : ColTextRemove) : ColTextOffDim);
        }

        private static void RefreshFooterNow()
        {
            if (_footerText == null) return;
            bool en = IsEN();
            bool enabled = Plugin.Enabled.Value;
            bool showTip = Plugin.ShowHoverTooltips != null && Plugin.ShowHoverTooltips.Value && !string.IsNullOrEmpty(_activeHoverTip);
            if (showTip)
            {
                string tipStr = T(en, "说明 · ", "Tip · ") + _activeHoverTip;
                string key = (enabled ? "T1|" : "T0|") + tipStr;
                if (_lastStatusKey != key)
                {
                    _lastStatusKey = key;
                    _footerText.color = enabled ? ColTextTip : ColTextTipOff;
                    _footerText.text = tipStr;
                }
                return;
            }

            bool inMaker = ReflectionUtil.InMakerNow();
            ChaControl active = ReflectionUtil.ActiveChaControl();
            string charName = (active != null && active.chaFile != null && active.chaFile.parameter != null)
                ? active.chaFile.parameter.fullname : T(en, "未选中角色", "No Character");
            string rawMsg = Loader.StatusMessage ?? "";
            string modeTag = inMaker ? "[Maker]" : (ReflectionUtil.InStudioNow() ? "[Studio]" : "[Game]");
            string full = modeTag + " " + charName + (rawMsg.Length == 0 ? "" : "  ·  " + rawMsg);
            string skey = (enabled ? "S1|" : "S0|") + full;
            if (_lastStatusKey != skey)
            {
                _lastStatusKey = skey;
                _footerText.color = enabled ? ColTextStatus : ColTextOffMuted;
                _footerText.text = full;
            }
        }

        // ===== UGUI 控件工厂 =====
        private static GameObject CreateRectObj(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void StretchFull(RectTransform rt, float left, float right, float top, float bottom)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        private static void SetLabelPadding(Text label, float left, float right)
        {
            if (label == null) return;
            StretchFull(label.rectTransform, left, right, 0f, 0f);
        }

        private static void AddFixedLayout(GameObject go, float width, float height, float flexW)
        {
            LayoutElement le = go.AddComponent<LayoutElement>();
            if (width > 0f) { le.minWidth = width; le.preferredWidth = width; }
            if (height > 0f) { le.minHeight = height; le.preferredHeight = height; }
            if (flexW > 0f) le.flexibleWidth = flexW;
        }

        private static void AddSpacer(Transform parent, float width)
        {
            GameObject sp = CreateRectObj("Spacer", parent);
            AddFixedLayout(sp, width, 1f, 0f);
        }

        private static void AddFlexSpacer(Transform parent)
        {
            GameObject sp = CreateRectObj("FlexSpacer", parent);
            LayoutElement le = sp.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 0f;
            le.preferredHeight = 1f;
        }

        private static GameObject CreateHRow(string name, Transform parent, float spacing, float height)
        {
            GameObject row = CreateRectObj(name, parent);
            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(0, 0, 0, 0);
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            LayoutElement le = row.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            return row;
        }

        private static Text CreateGroupHeader(string name, Transform parent)
        {
            GameObject go = CreateRectObj(name, parent);
            AddFixedLayout(go, -1f, 18f, 1f);
            Text t = CreateText("Label", go.transform, "", 12, ColTextHeader, TextAnchor.LowerLeft);
            t.raycastTarget = false;
            StretchFull(t.rectTransform, 2f, 2f, 2f, 0f);
            return t;
        }

        private static void TryIgnoreAutoTranslator(Text t)
        {
            if (t == null) return;
            try
            {
                if (!_xuatResolved)
                {
                    _xuatResolved = true;
                    Type atType = ReflectionUtil.FindLoadedType("XUnity.AutoTranslator.Plugin.Core.AutoTranslator");
                    if (atType != null)
                    {
                        System.Reflection.PropertyInfo defProp = atType.GetProperty("Default",
                            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                        if (defProp != null) _xuatDefault = defProp.GetValue(null, null);
                    }
                    if (_xuatDefault != null)
                    {
                        _xuatIgnoreMethod = _xuatDefault.GetType().GetMethod("IgnoreTextComponent",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    }
                }
                if (_xuatDefault != null && _xuatIgnoreMethod != null)
                    _xuatIgnoreMethod.Invoke(_xuatDefault, new object[] { t });
            }
            catch { }
        }

        private static Text CreateText(string name, Transform parent, string text, int fontSize, Color color, TextAnchor align)
        {
            GameObject go = CreateRectObj(name, parent);
            Text t = go.AddComponent<Text>();
            t.font = GetUiFont();
            t.fontSize = fontSize;
            t.fontStyle = FontStyle.Normal;
            t.color = color;
            t.alignment = align;
            t.text = text;
            t.supportRichText = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            TryIgnoreAutoTranslator(t);
            return t;
        }

        private static BtnRef CreateButton(
            string name, Transform parent, string text, int fontSize, TextAnchor align,
            Color normalBg, Color hoverBg, Color textColor,
            float width, float height, float flexW,
            string tipCn, string tipEn, UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = CreateRectObj(name, parent);
            AddFixedLayout(go, width, height, flexW);

            Image bg = go.AddComponent<Image>();
            bg.color = normalBg;
            bg.raycastTarget = true;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.ColorTint;
            Navigation noNav = new Navigation();
            noNav.mode = Navigation.Mode.None;
            btn.navigation = noNav;

            ApplyButtonColorBlock(btn, normalBg, hoverBg);
            if (onClick != null) btn.onClick.AddListener(onClick);

            Text label = CreateText("Text", go.transform, text, fontSize, textColor, align);
            label.raycastTarget = false;
            StretchFull(label.rectTransform, 4f, 4f, 0f, 0f);

            HoverRelay hover = go.AddComponent<HoverRelay>();
            hover.TipCn = tipCn;
            hover.TipEn = tipEn;

            BtnRef r = new BtnRef();
            r.Go = go;
            r.Button = btn;
            r.Bg = bg;
            r.Label = label;
            r.Hover = hover;
            return r;
        }

        private static GameObject CreateButtonBorderFrame(Transform parent, Color color)
        {
            GameObject frame = CreateRectObj("BorderFrame", parent);
            StretchFull(frame.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
            CreateBorderEdge("Top", frame.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -1f), Vector2.zero, color);
            CreateBorderEdge("Bottom", frame.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f), color);
            CreateBorderEdge("Left", frame.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(1f, -1f), color);
            CreateBorderEdge("Right", frame.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(0f, -1f), color);
            return frame;
        }

        private static void CreateBorderEdge(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            GameObject go = CreateRectObj(name, parent);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            Image img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        private static void ApplyButtonColorBlock(Button btn, Color normalBg, Color hoverBg)
        {
            // TargetGraphic 本身承接精确底色与透明度；disabledColor 设为纯白防止 Selectable 二次乘算叠暗
            ColorBlock cb = btn.colors;
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.04f;
            cb.normalColor = Color.white;
            float boost = (normalBg.r + normalBg.g + normalBg.b) > 0.01f
                ? Mathf.Clamp((hoverBg.r + hoverBg.g + hoverBg.b) / (normalBg.r + normalBg.g + normalBg.b), 1.08f, 1.28f)
                : 1.15f;
            cb.highlightedColor = new Color(boost, boost, boost, 1f);
            cb.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
            cb.disabledColor = Color.white;
            btn.colors = cb;
        }

        private static void SetBtnVisual(BtnRef b, string text, Color normalBg, Color hoverBg, Color textColor)
        {
            if (b == null) return;
            b.Label.text = text;
            b.Label.color = textColor;
            b.Bg.color = normalBg;
            ApplyButtonColorBlock(b.Button, normalBg, hoverBg);
        }

        // ===== 槽位缓存与选项逻辑 =====
        private static bool EnsureSlotCache(ChaControl active, ChaFileAccessory.PartsInfo[] parts, int count)
        {
            int charId = active != null ? active.GetInstanceID() : 0;
            int coordType = (active != null && active.fileStatus != null) ? active.fileStatus.coordinateType : -1;
            string lang = IsEN() ? "EN" : "CN";
            float now = Time.realtimeSinceStartup;
            if (_slotCacheNames != null
                && _slotCacheCharId == charId
                && _slotCacheCoordType == coordType
                && _slotCacheCount == count
                && _slotCacheLang == lang
                && now < _slotCacheNextRefresh)
            {
                return false;
            }

            _slotCacheCharId = charId;
            _slotCacheCoordType = coordType;
            _slotCacheCount = count;
            _slotCacheLang = lang;
            _slotCacheNextRefresh = now + 0.6f;
            _slotCacheNames = new string[count];
            _slotCacheIsHair = new bool[count];
            _slotCacheIsEmpty = new bool[count];

            for (int i = 0; i < count; i++)
            {
                ChaFileAccessory.PartsInfo p = (parts != null && i < parts.Length) ? parts[i] : null;
                bool isEmpty = AccessoryMerger.IsEmptyAccessory(p);
                string name = ReflectionUtil.GetAccessoryDisplayName(active, p);
                _slotCacheNames[i] = (i < 9 ? "0" : "") + (i + 1) + ": " + name;
                _slotCacheIsHair[i] = !isEmpty && AccessoryMerger.IsHairOrHead(p);
                _slotCacheIsEmpty[i] = isEmpty;
            }
            return true;
        }

        private static bool IsAllSlotsAllowed(int count)
        {
            if (Loader.KeepAllSlotsFlag) return false;
            for (int i = 0; i < count; i++)
                if (Loader.KeepSlots.Contains(i)) return false;
            return true;
        }

        private static bool GetCharOption(int idx)
        {
            switch (idx)
            {
                case 0: return Plugin.CFace; case 1: return Plugin.CBody; case 2: return Plugin.CBodyHeightHead;
                case 3: return Plugin.CBodySkinBase; case 4: return Plugin.CHair; case 5: return Plugin.CInfo;
                case 6: return Plugin.CClothes; case 7: return Plugin.CClothesOverlays; case 8: return Plugin.CClothesAcc; case 9: return Plugin.CHairAcc;
                case 10: return Plugin.CFaceOverlay; case 11: return Plugin.CBodyOverlay; case 12: return Plugin.CEyeOverlay;
                case 13: return Plugin.CFaceBone; case 14: return Plugin.CBodyBone; case 15: return Plugin.CClothesBone;
                case 16: return Plugin.CFaceMat; case 17: return Plugin.CEyeMat; case 18: return Plugin.CBodyMat;
            }
            return true;
        }

        private static void ToggleCharOption(int idx)
        {
            switch (idx)
            {
                case 0: Plugin.CFace = !Plugin.CFace; break;
                case 1: Plugin.CBody = !Plugin.CBody; break;
                case 2: Plugin.CBodyHeightHead = !Plugin.CBodyHeightHead; break;
                case 3: Plugin.CBodySkinBase = !Plugin.CBodySkinBase; break;
                case 4: Plugin.CHair = !Plugin.CHair; break;
                case 5: Plugin.CInfo = !Plugin.CInfo; break;
                case 6: Plugin.CClothes = !Plugin.CClothes; break;
                case 7: Plugin.CClothesOverlays = !Plugin.CClothesOverlays; break;
                case 8: Plugin.CClothesAcc = !Plugin.CClothesAcc; break;
                case 9: Plugin.CHairAcc = !Plugin.CHairAcc; break;
                case 10: Plugin.CFaceOverlay = !Plugin.CFaceOverlay; break;
                case 11: Plugin.CBodyOverlay = !Plugin.CBodyOverlay; break;
                case 12: Plugin.CEyeOverlay = !Plugin.CEyeOverlay; break;
                case 13: Plugin.CFaceBone = !Plugin.CFaceBone; break;
                case 14: Plugin.CBodyBone = !Plugin.CBodyBone; break;
                case 15: Plugin.CClothesBone = !Plugin.CClothesBone; break;
                case 16: Plugin.CFaceMat = !Plugin.CFaceMat; break;
                case 17: Plugin.CEyeMat = !Plugin.CEyeMat; break;
                case 18: Plugin.CBodyMat = !Plugin.CBodyMat; break;
            }
        }

        private static bool GetCoordOption(int idx)
        {
            switch (idx)
            {
                case 0: return Plugin.KClothes; case 1: return Plugin.KClothesOverlays;
                case 2: return Plugin.KClothesAcc; case 3: return Plugin.KHairAcc;
                case 4: return Plugin.KBodyBone; case 5: return Plugin.KClothesBone;
            }
            return true;
        }

        private static void ToggleCoordOption(int idx)
        {
            switch (idx)
            {
                case 0: Plugin.KClothes = !Plugin.KClothes; break;
                case 1: Plugin.KClothesOverlays = !Plugin.KClothesOverlays; break;
                case 2: Plugin.KClothesAcc = !Plugin.KClothesAcc; break;
                case 3: Plugin.KHairAcc = !Plugin.KHairAcc; break;
                case 4: Plugin.KBodyBone = !Plugin.KBodyBone; break;
                case 5: Plugin.KClothesBone = !Plugin.KClothesBone; break;
            }
        }

        private static void ApplyCharPreset(
            bool face, bool body, bool heightHead, bool skinBase, bool hair, bool info,
            bool clothes, bool kcox, bool cAcc, bool hAcc,
            bool fOv, bool bOv, bool eOv,
            bool fBone, bool bBone, bool cBone,
            bool fMat, bool eMat, bool bMat)
        {
            Plugin.CFace = face; Plugin.CBody = body; Plugin.CBodyHeightHead = heightHead; Plugin.CBodySkinBase = skinBase;
            Plugin.CHair = hair; Plugin.CInfo = info;
            Plugin.CClothes = clothes; Plugin.CClothesOverlays = kcox; Plugin.CClothesAcc = cAcc; Plugin.CHairAcc = hAcc;
            Plugin.CFaceOverlay = fOv; Plugin.CBodyOverlay = bOv; Plugin.CEyeOverlay = eOv;
            Plugin.CFaceBone = fBone; Plugin.CBodyBone = bBone; Plugin.CClothesBone = cBone;
            Plugin.CFaceMat = fMat; Plugin.CEyeMat = eMat; Plugin.CBodyMat = bMat;
            RefreshAllUI(false);
        }

        private static bool GetKind(int i)
        {
            switch (i)
            {
                case 0: return Plugin.Kind0; case 1: return Plugin.Kind1; case 2: return Plugin.Kind2;
                case 3: return Plugin.Kind3; case 4: return Plugin.Kind4; case 5: return Plugin.Kind5;
                case 6: return Plugin.Kind6; case 7: return Plugin.Kind7; case 8: return Plugin.Kind8;
            }
            return true;
        }

        private static void SetKind(int i, bool v)
        {
            switch (i)
            {
                case 0: Plugin.Kind0 = v; break; case 1: Plugin.Kind1 = v; break; case 2: Plugin.Kind2 = v; break;
                case 3: Plugin.Kind3 = v; break; case 4: Plugin.Kind4 = v; break; case 5: Plugin.Kind5 = v; break;
                case 6: Plugin.Kind6 = v; break; case 7: Plugin.Kind7 = v; break; case 8: Plugin.Kind8 = v; break;
            }
        }

        // ===== 轻量单槽饰品移除与内存级单槽撤销（保留 v0.9.5 零卡顿实现） =====
        private static void RemoveAccessorySlots(ChaControl ctrl, HashSet<int> targetSlots, bool clearAllLabel)
        {
            if (ctrl == null || ctrl.nowCoordinate == null || ctrl.nowCoordinate.accessory == null)
            {
                Loader.StatusMessage = IsEN() ? "No active character selected." : "未选中角色，无法移除饰品。";
                return;
            }
            if (targetSlots == null || targetSlots.Count == 0) return;

            ChaFileAccessory.PartsInfo[] parts = ctrl.nowCoordinate.accessory.parts;
            if (parts == null) return;

            List<int> sortedTargets = new List<int>();
            HashSet<int> actuallyRemoved = new HashSet<int>();
            for (int i = 0; i < parts.Length; i++)
            {
                if (!targetSlots.Contains(i)) continue;
                if (!AccessoryMerger.IsEmptyAccessory(parts[i]))
                {
                    actuallyRemoved.Add(i);
                    sortedTargets.Add(i);
                }
            }
            if (actuallyRemoved.Count == 0)
            {
                Loader.StatusMessage = IsEN() ? "No non-empty accessories to remove." : "没有可移除的非空饰品。";
                return;
            }

            ContourHighlighter.Clear();

            int curCoord = ctrl.fileStatus != null ? ctrl.fileStatus.coordinateType : 0;

            // 1) 构建轻量内存级单槽撤销快照（零写盘、零 SaveCharaFile、零卡顿）
            Loader.AccessoryUndoSnapshot undoSnap = new Loader.AccessoryUndoSnapshot();
            undoSnap.Ctrl = ctrl;
            undoSnap.CoordIdx = curCoord;
            undoSnap.Label = clearAllLabel
                ? "清空全部饰品"
                : ("移除饰品(" + actuallyRemoved.Count + ")");
            undoSnap.SavedParts = new Dictionary<int, ChaFileAccessory.PartsInfo>(actuallyRemoved.Count);
            undoSnap.SavedShowFlags = new Dictionary<int, bool>(actuallyRemoved.Count);
            undoSnap.SavedKeepSlots = new HashSet<int>();

            bool[] showArr = ctrl.fileStatus != null ? ctrl.fileStatus.showAccessory : null;
            for (int k = 0; k < sortedTargets.Count; k++)
            {
                int slot = sortedTargets[k];
                undoSnap.SavedParts[slot] = AccessoryMerger.ClonePartsInfo(parts[slot]);
                bool showVal = (showArr == null || slot >= showArr.Length) ? true : showArr[slot];
                undoSnap.SavedShowFlags[slot] = showVal;
                if (Loader.KeepSlots.Contains(slot)) undoSnap.SavedKeepSlots.Add(slot);
            }

            // 2) 捕获并清理 MaterialEditor / HairAccessoryCustomizer 对应槽位条目
            List<KeyValuePair<System.Reflection.FieldInfo, object>> capturedMe;
            Dictionary<int, object> capturedHac;
            ExtDataMerger.CaptureAndRemoveAccessoryExtData(ctrl, actuallyRemoved, out capturedMe, out capturedHac);
            undoSnap.SavedMeEntries = capturedMe;
            undoSnap.SavedHacEntries = capturedHac;

            Loader.SaveAccessoryUndoSnapshot(undoSnap);

            // 3) 逐槽轻量调用 ChaControl.ChangeAccessory(slot, ao_none=120, 0, "", false) 卸载并销毁对象，严禁整角色 Reload / AssignCoordinate
            const int aoNone = (int)ChaListDefine.CategoryNo.ao_none; // 120
            ChaFileAccessory.PartsInfo[] fileCoordParts = null;
            if (ctrl.chaFile != null && ctrl.chaFile.coordinate != null
                && curCoord >= 0 && curCoord < ctrl.chaFile.coordinate.Length
                && ctrl.chaFile.coordinate[curCoord] != null
                && ctrl.chaFile.coordinate[curCoord].accessory != null)
            {
                fileCoordParts = ctrl.chaFile.coordinate[curCoord].accessory.parts;
            }

            for (int k = 0; k < sortedTargets.Count; k++)
            {
                int slot = sortedTargets[k];
                try
                {
                    ctrl.ChangeAccessory(slot, aoNone, 0, string.Empty, false);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("ChangeAccessory clear slot " + slot + ": " + e.Message);
                }

                // 兜底校验：重新读取最新 nowCoordinate.accessory.parts，确保数据与 objAccessory 均彻底置空
                ChaFileAccessory.PartsInfo[] liveParts = ctrl.nowCoordinate.accessory.parts;
                if (liveParts != null && slot >= 0 && slot < liveParts.Length && liveParts[slot] != null)
                {
                    if (liveParts[slot].type != aoNone)
                    {
                        liveParts[slot].MemberInit();
                        liveParts[slot].type = aoNone;
                    }
                }
                try
                {
                    if (ctrl.objAccessory != null && slot >= 0 && slot < ctrl.objAccessory.Length && ctrl.objAccessory[slot] != null)
                    {
                        UnityEngine.Object.Destroy(ctrl.objAccessory[slot]);
                        ctrl.objAccessory[slot] = null;
                    }
                    if (ctrl.infoAccessory != null && slot >= 0 && slot < ctrl.infoAccessory.Length)
                        ctrl.infoAccessory[slot] = null;
                    if (ctrl.cusAcsCmp != null && slot >= 0 && slot < ctrl.cusAcsCmp.Length)
                        ctrl.cusAcsCmp[slot] = null;
                    if (ctrl.objAcsMove != null && slot >= 0 && slot < ctrl.objAcsMove.GetLength(0))
                    {
                        int d1 = ctrl.objAcsMove.GetLength(1);
                        for (int m = 0; m < d1; m++) ctrl.objAcsMove[slot, m] = null;
                    }
                }
                catch { }

                // 同步镜像置空 chaFile.coordinate[curCoord] 对应槽位（避免切装或保存时旧饰品回魂，且不触发全量序列化）
                if (fileCoordParts != null && slot >= 0 && slot < fileCoordParts.Length && fileCoordParts[slot] != null)
                {
                    fileCoordParts[slot].MemberInit();
                    fileCoordParts[slot].type = aoNone;
                }

                Loader.KeepSlots.Remove(slot);
            }

            // 4) 轻量刷新 MoreAccessories / Maker 原生 UI 与本插件槽位缓存
            MoreAccessoriesCompat.RefreshNativeUI();
            if (ReflectionUtil.InMakerNow())
            {
                ChaCustom.CustomBase cb = Singleton<ChaCustom.CustomBase>.Instance;
                if (cb != null) cb.updateCustomUI = true;
            }
            InvalidateSlotCache();

            if (clearAllLabel)
            {
                Loader.StatusMessage = IsEN()
                    ? "Cleared all " + actuallyRemoved.Count + " accessories."
                    : "已清空全部 " + actuallyRemoved.Count + " 个饰品。";
            }
            else if (actuallyRemoved.Count == 1)
            {
                int oneSlot = sortedTargets[0];
                Loader.StatusMessage = IsEN()
                    ? "Removed accessory slot #" + (oneSlot + 1) + "."
                    : "已移除第 " + (oneSlot + 1) + " 号槽位饰品。";
            }
            else
            {
                Loader.StatusMessage = IsEN()
                    ? "Removed " + actuallyRemoved.Count + " selected accessories."
                    : "已移除 " + actuallyRemoved.Count + " 个选中饰品。";
            }
        }

        private static void ClearAllAccessories(ChaControl ctrl)
        {
            if (ctrl == null || ctrl.nowCoordinate == null || ctrl.nowCoordinate.accessory == null)
            {
                Loader.StatusMessage = IsEN() ? "No active character selected." : "未选中角色，无法清空饰品。";
                return;
            }
            ChaFileAccessory.PartsInfo[] parts = ctrl.nowCoordinate.accessory.parts;
            if (parts == null) return;
            HashSet<int> allNonEmpty = new HashSet<int>();
            for (int i = 0; i < parts.Length; i++)
            {
                if (!AccessoryMerger.IsEmptyAccessory(parts[i])) allNonEmpty.Add(i);
            }
            RemoveAccessorySlots(ctrl, allNonEmpty, true);
        }

        private static void SetAllCharacter(bool val)
        {
            Plugin.CFace = val; Plugin.CBody = val; Plugin.CBodyHeightHead = val; Plugin.CBodySkinBase = val;
            Plugin.CHair = val; Plugin.CInfo = val;
            Plugin.CClothes = val; Plugin.CClothesOverlays = val; Plugin.CClothesAcc = val; Plugin.CHairAcc = val;
            Plugin.CFaceOverlay = val; Plugin.CBodyOverlay = val; Plugin.CEyeOverlay = val;
            Plugin.CFaceBone = val; Plugin.CBodyBone = val; Plugin.CClothesBone = val;
            Plugin.CFaceMat = val; Plugin.CEyeMat = val; Plugin.CBodyMat = val;
        }

        private static void InvertAllCharacter()
        {
            Plugin.CFace = !Plugin.CFace; Plugin.CBody = !Plugin.CBody;
            Plugin.CBodyHeightHead = !Plugin.CBodyHeightHead; Plugin.CBodySkinBase = !Plugin.CBodySkinBase;
            Plugin.CHair = !Plugin.CHair; Plugin.CInfo = !Plugin.CInfo;
            Plugin.CClothes = !Plugin.CClothes; Plugin.CClothesOverlays = !Plugin.CClothesOverlays;
            Plugin.CClothesAcc = !Plugin.CClothesAcc; Plugin.CHairAcc = !Plugin.CHairAcc;
            Plugin.CFaceOverlay = !Plugin.CFaceOverlay; Plugin.CBodyOverlay = !Plugin.CBodyOverlay; Plugin.CEyeOverlay = !Plugin.CEyeOverlay;
            Plugin.CFaceBone = !Plugin.CFaceBone; Plugin.CBodyBone = !Plugin.CBodyBone; Plugin.CClothesBone = !Plugin.CClothesBone;
            Plugin.CFaceMat = !Plugin.CFaceMat; Plugin.CEyeMat = !Plugin.CEyeMat; Plugin.CBodyMat = !Plugin.CBodyMat;
        }

        private static void SetAllCoordinate(bool val)
        {
            Plugin.KClothes = val; Plugin.KClothesOverlays = val;
            Plugin.KClothesAcc = val; Plugin.KHairAcc = val;
            Plugin.KBodyBone = val; Plugin.KClothesBone = val;
        }

        private static void InvertCoordinateMain()
        {
            Plugin.KClothes = !Plugin.KClothes; Plugin.KClothesOverlays = !Plugin.KClothesOverlays;
            Plugin.KClothesAcc = !Plugin.KClothesAcc; Plugin.KHairAcc = !Plugin.KHairAcc;
            Plugin.KBodyBone = !Plugin.KBodyBone; Plugin.KClothesBone = !Plugin.KClothesBone;
        }

        private static void SetAllSlots(bool loadAll, int count)
        {
            Loader.KeepSlots.Clear();
            Loader.KeepAllSlotsFlag = !loadAll;
            if (!loadAll)
            {
                for (int i = 0; i < count; i++) Loader.KeepSlots.Add(i);
            }
        }

        private static void InvertSlots(int count)
        {
            if (Loader.KeepAllSlotsFlag)
            {
                Loader.KeepAllSlotsFlag = false;
                Loader.KeepSlots.Clear();
                return;
            }
            for (int i = 0; i < count; i++)
            {
                if (Loader.KeepSlots.Contains(i)) Loader.KeepSlots.Remove(i);
                else Loader.KeepSlots.Add(i);
            }
        }
    }
}
