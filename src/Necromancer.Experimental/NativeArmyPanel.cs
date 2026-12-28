// Native Canvas/UI construction informed by Native UGUI example patterns,
// copyright (c) 2026 KalilaViolette. No Native UGUI binary is bundled.
using UnityEngine;
using UnityEngine.UI;

namespace Necromancer.Experimental;

internal sealed partial class NativeArmyPanel : IDisposable
{
    internal static string CreationStage = "not started";
    private readonly GameObject _root;
    private readonly GameObject _window;
    private readonly Text _status;
    private readonly Text _count;
    private readonly Text _feedbackLabel;
    private readonly Text _pageText;
    private readonly Text _autoLabel;
    private Text _supportLabel = null!;
    private readonly Image _autoBackground;
    private bool? _displayedAutoState;
    private const int RowsPerPage = 6; // Visible page size, never a minion limit.
    private readonly Text[] _rowLabels = new Text[RowsPerPage];
    private readonly PanelButton[] _rowButtons = new PanelButton[RowsPerPage];
    private readonly GameObject[] _tabs = new GameObject[4];
    private readonly Image[] _tabButtons = new Image[4];
    private readonly List<PanelButton> _buttons = new();
    private sealed record PanelButton(RectTransform Rect, GameObject gameObject, bool Modal = false)
    {
        internal Action Handler = () => { };
        internal Text Label = null!;
    }
    private readonly Action<ArmyController.Command> _command;
    private readonly Font _font;
    private int _page;
    private float _nextRefresh;
    private bool _visible;
    private bool _disposed;
    private readonly PanelInputGate _inputGate = new();
    private readonly Canvas.WillRenderCanvases _renderMarkers;

    internal NativeArmyPanel(Action install, Action<ArmyController.Command> command)
    {
        _command = command;
        CreationStage = "create canvas object";
        _root = new GameObject("Necromancer_ArmyCanvas_v04");
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        _canvas = canvas;
        _markerLayer = Rect("WorldNames", _root.transform, 0, 0, 1920, 1080);
        CreationStage = "canvas scaler";
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        _root.AddComponent<GraphicRaycaster>();
        // The target build strips EventSystem.current/StandaloneInputModule.
        // Button hit testing is handled below without adding those unsupported components.
        CreationStage = "font";
        _font = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", 20);
        CreationStage = "launcher button";
        var launcher = Rect("Launcher", _root.transform, 16, 24, 174, 34);
        Button(launcher, "死灵军团  [F7]", Toggle);
        var panel = Rect("ArmyWindow", _root.transform, 16, 68, 620, 650);
        CreationStage = "panel labels";
        _window = panel.gameObject;
        panel.gameObject.AddComponent<Image>().color = new Color(0.035f, 0.055f, 0.075f, 0.97f);
        Label(Rect("Title", panel, 16, 10, 536, 32), "死灵军团 · 0.5.6", 23);
        Button(Rect("Close", panel, 568, 10, 36, 32), "×", Toggle);
        var labels = new[] { "军团管理", "辅助强化", "亡灵编队", "设置 / 法书" };
        var pages = new RectTransform[4];
        for (int i = 0; i < pages.Length; i++)
        {
            var tab = i;
            var button = Button(Rect("Tab" + i, panel, 16 + i * 148, 52, 144, 34), labels[i], () => SelectTab(tab));
            _tabButtons[i] = button.gameObject.GetComponent<Image>();
            pages[i] = Rect("TabPage" + i, panel, 0, 98, 620, 490);
            _tabs[i] = pages[i].gameObject;
        }
        var management = pages[0];
        _count = Label(Rect("Count", management, 16, 0, 588, 26), "已追踪：0  ·  无 Mod 数量上限", 17);
        Label(Rect("Help", management, 16, 30, 588, 24), "选择成员后下达指令 · 绿色名牌为己方亡灵", 16);
        for (int i = 0; i < _rowLabels.Length; i++)
        {
            int y = 60 + i * 30;
            _rowButtons[i] = Button(Rect("Select" + i, management, 16, y, 588, 28), "", () => { });
            _rowLabels[i] = Label(Rect("Row" + i, _rowButtons[i].Rect, 6, 0, 576, 28), "", 15);
            _rowButtons[i].gameObject.SetActive(false);
        }
        Button(Rect("Previous", management, 16, 246, 100, 28), "上一页", () => { _page = Math.Max(0, _page - 1); _nextRefresh = 0; });
        _pageText = Label(Rect("Page", management, 132, 246, 356, 28), "1 / 1", 16);
        Button(Rect("Next", management, 504, 246, 100, 28), "下一页", () => { _page++; _nextRefresh = 0; });
        BuildManagement(management);
        BuildSupport(pages[1]);
        BuildSquads(pages[2]);
        var settings = pages[3];
        Label(Rect("SettingsTitle", settings, 16, 0, 588, 32), "法书与军团存档", 22);
        _status = Label(Rect("Status", settings, 16, 44, 588, 96), "等待离线国度", 18);
        Button(Rect("Skills", settings, 16, 158, 588, 40), "领取复活 / 治疗法书", install);
        Label(Rect("SettingsHelp", settings, 16, 216, 588, 174), "领取后在背包装备法书，继续使用原生符文施法。\n\n收起、名字和队长等军团记录按角色与国度保存。\n处死会永久移除成员，收起则保留。\n\nF8 可开关自动复活，下方绿色表示开启。", 18);
        _feedbackLabel = Label(Rect("Footer", panel, 16, 568, 588, 34), "F7 面板 · F8 自动复活 · F9 集合点", 14);
        var autoRect = Rect("AutoToggle", panel, 16, 604, 588, 30);
        Button(autoRect, "", () => { AutoResurrection.Toggle(); RefreshAutoState(); });
        _autoBackground = autoRect.gameObject.GetComponent<Image>();
        _autoLabel = Label(Rect("AutoState", autoRect, 8, 0, 572, 30), "", 16);
        RefreshAutoState();
        SelectTab(0);
        _window.SetActive(false);
        _renderMarkers = (Action)RenderMarkers;
        Canvas.willRenderCanvases += _renderMarkers;
        CreationStage = "complete";
    }

    internal void Toggle()
    {
        if (_targeting) { EndTargeting(); return; }
        if (_modalMode != ModalMode.None) FinishModal(false);
        _visible = !_visible;
        ArmyController.PanelActive = _visible;
        ArmyController.UiInputBlocked = true;
        _window.SetActive(_visible);
        ObserveInputCapture();
    }

    private void ObserveInputCapture()
    {
        ArmyController.UiInputBlocked = _inputGate.Observe(_visible || _targeting || _modalMode != ModalMode.None,
            UnityEngine.Input.GetMouseButton(0) || UnityEngine.Input.GetMouseButton(1) || UnityEngine.Input.GetMouseButton(2), Environment.TickCount64);
    }

    private void SelectTab(int index)
    {
        if (_modalMode != ModalMode.None) FinishModal(false);
        for (int i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].SetActive(i == index);
            _tabButtons[i].color = i == index ? new Color(.18f, .4f, .3f, 1) : new Color(.09f, .16f, .18f, 1);
        }
        _nextRefresh = 0;
    }

    private void RefreshAutoState()
    {
        var enabled = AutoResurrection.Enabled;
        if (_displayedAutoState == enabled) return;
        _displayedAutoState = enabled;
        _autoLabel.text = "自动复活：" + (enabled ? "开启" : "关闭") + "  [F8]（普通 / 精英）";
        _autoLabel.color = enabled ? new Color(0.4f, 1f, 0.55f, 1f) : new Color(0.68f, 0.7f, 0.73f, 1f);
        _autoBackground.color = enabled ? new Color(0.06f, 0.3f, 0.13f, 1f) : new Color(0.17f, 0.18f, 0.2f, 1f);
    }

    internal void Refresh(string status, ArmyController.Row[] rows, string support, SquadRecord[] squads, string feedback)
    {
        RefreshAutoState();
        RefreshMarkerContent(rows);
        ReadNameInput();
        if (Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + 0.5f;
        _feedbackLabel.text = feedback;
        _status.text = status;
        _supportLabel.text = support;
        RefreshSquads(rows, squads);
        _lastRows = rows;
        RefreshSelection(rows);
        _count.text = RosterCounts.Count(rows.Select(r => (r.Present, r.Recovering, r.Stowed, r.Attention))).Summary;
        var pages = Math.Max(1, (rows.Length + RowsPerPage - 1) / RowsPerPage);
        _page = Math.Clamp(_page, 0, pages - 1);
        _pageText.text = $"{_page + 1} / {pages}（每页 {RowsPerPage} 只）";
        for (int i = 0; i < RowsPerPage; i++)
        {
            int index = _page * RowsPerPage + i;
            var exists = index < rows.Length;
            _rowButtons[i].gameObject.SetActive(exists);
            _rowLabels[i].text = exists ? $"{(rows[index].Captain ? "★" : "◆")} {ShortName(rows[index].Name)}  HP {rows[index].Health}  {rows[index].State}" : "";
            _rowLabels[i].color = exists && rows[index].Recovering ? new Color(1, 0.75f, 0.25f, 1) : new Color(0.35f, 1, 0.65f, 1);
            _rowButtons[i].Handler = () => { };
            if (exists)
            {
                var memberId = rows[index].MemberId;
                _rowButtons[i].gameObject.GetComponent<Image>().color = memberId == _selected ? new Color(0.18f, 0.4f, 0.25f, 1) : new Color(0.1f, 0.18f, 0.2f, 1);
                _rowButtons[i].Handler = () => { _selected = memberId; _nextRefresh = 0; };
            }
        }
    }

    private static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
    {
        var go = new GameObject("Necromancer_" + name);
        var rect = go.AddComponent<RectTransform>();
        // The two-argument SetParent overload is a throwing unstripped stub in build 22928553.
        // The one-argument overload is present; restore the intended local transform explicitly.
        rect.SetParent(parent);
        rect.localPosition = Vector3.zero;
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private Text Label(RectTransform rect, string text, int size)
    {
        var label = rect.gameObject.AddComponent<Text>();
        label.font = _font;
        label.fontSize = size;
        label.color = new Color(0.91f, 0.94f, 0.94f, 1);
        label.alignment = TextAnchor.MiddleLeft;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        label.raycastTarget = false;
        label.supportRichText = false;
        label.text = text;
        return label;
    }

    private PanelButton Button(RectTransform rect, string text, Action click, bool modal = false)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = new Color(0.13f, 0.24f, 0.26f, 1);
        var button = new PanelButton(rect, rect.gameObject, modal) { Handler = click };
        _buttons.Add(button);
        var label = Label(Rect("Label", rect, 8, 0, rect.sizeDelta.x - 16, rect.sizeDelta.y), text, 18);
        button.Label = label;
        label.alignment = TextAnchor.MiddleCenter;
        return button;
    }

    internal void ReadPointer()
    {
        try { ReadPointerCore(); }
        finally { ObserveInputCapture(); }
    }

    private void ReadPointerCore()
    {
        if (_modalMode == ModalMode.None && UnityEngine.Input.GetKeyDown(KeyCode.F9)) BeginTargeting();
        if (_targeting) { ReadRallyTarget(); return; }
        if (_visible && _modalMode == ModalMode.None && UnityEngine.Input.GetKeyDown(KeyCode.Escape)) { Toggle(); return; }
        if (!UnityEngine.Input.GetMouseButtonDown(0)) return;
        var point = UnityEngine.Input.mousePosition;
        for (int i = _buttons.Count - 1; i >= 0; i--)
        {
            var button = _buttons[i];
            if ((_modalMode == ModalMode.None || button.Modal) && button.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(button.Rect, new Vector2(point.x, point.y), null))
            {
                button.Handler();
                return;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Canvas.willRenderCanvases -= _renderMarkers;
        if (_targeting) EndTargeting();
        FinishModal(false);
        ArmyController.PanelActive = ArmyController.UiInputBlocked = false;
        UnityEngine.Object.Destroy(_root);
        UnityEngine.Object.Destroy(_font);
    }
}
