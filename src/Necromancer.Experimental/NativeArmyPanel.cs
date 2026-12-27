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
    private readonly Text _pageText;
    private readonly Text _autoLabel;
    private Text _supportLabel = null!;
    private readonly Image _autoBackground;
    private bool? _displayedAutoState;
    private readonly Text[] _rowLabels = new Text[10]; // Ten visible rows per UI page, never a minion limit.
    private readonly PanelButton[] _rowButtons = new PanelButton[10];
    private readonly List<PanelButton> _buttons = new();
    private sealed record PanelButton(RectTransform Rect, GameObject gameObject, bool Modal = false)
    {
        internal Action Handler = () => { };
    }
    private readonly Action<ArmyController.Command> _command;
    private readonly Font _font;
    private int _page;
    private float _nextRefresh;
    private bool _visible = true;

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
        var launcher = Rect("Launcher", _root.transform, 24, 115, 208, 42);
        Button(launcher, "死灵军团  [F7]", Toggle);
        var panel = Rect("ArmyWindow", _root.transform, 24, 166, 760, 860);
        CreationStage = "panel labels";
        _window = panel.gameObject;
        panel.gameObject.AddComponent<Image>().color = new Color(0.035f, 0.055f, 0.075f, 0.97f);
        Label(Rect("Title", panel, 18, 12, 680, 38), "死灵军团 · 0.5.1 开发版", 26);
        Button(Rect("Close", panel, 700, 12, 40, 36), "×", Toggle);
        _status = Label(Rect("Status", panel, 18, 58, 714, 58), "正在等待离线游戏模拟；主菜单中也应能看到本面板。", 18);
        Button(Rect("Skills", panel, 18, 120, 342, 40), "领取复活 / 治疗法书", install);
        Label(Rect("Help", panel, 18, 168, 714, 48), "点击一行选择亡灵，再使用下方指令。绿色名牌标识己方亡灵。\n长期军团按角色和国度保存；处死会永久移除该成员。", 17);
        _count = Label(Rect("Count", panel, 18, 218, 714, 28), "已追踪：0  ·  无 Mod 数量上限", 18);
        for (int i = 0; i < _rowLabels.Length; i++)
        {
            int y = 250 + i * 30;
            _rowButtons[i] = Button(Rect("Select" + i, panel, 18, y, 714, 28), "", () => { });
            _rowLabels[i] = Label(Rect("Row" + i, _rowButtons[i].Rect, 8, 0, 698, 28), "", 16);
            _rowButtons[i].gameObject.SetActive(false);
        }
        Button(Rect("Previous", panel, 18, 556, 108, 30), "上一页", () => { _page = Math.Max(0, _page - 1); _nextRefresh = 0; });
        _pageText = Label(Rect("Page", panel, 140, 556, 460, 30), "1 / 1", 17);
        Button(Rect("Next", panel, 624, 556, 108, 30), "下一页", () => { _page++; _nextRefresh = 0; });
        BuildManagement(panel);
        BuildSupport(panel);
        Label(Rect("Footer", panel, 18, 774, 714, 24), "F7：面板 | F8：自动复活 | F9：集合点 | F6：调试", 16);
        var autoRect = Rect("AutoToggle", panel, 18, 808, 714, 32);
        Button(autoRect, "", () => { AutoResurrection.Toggle(); RefreshAutoState(); });
        _autoBackground = autoRect.gameObject.GetComponent<Image>();
        _autoLabel = Label(Rect("AutoState", autoRect, 8, 0, 698, 32), "", 17);
        RefreshAutoState();
        CreationStage = "complete";
    }

    internal void Toggle() { if (_targeting) { EndTargeting(); return; } if (_modalMode != ModalMode.None) FinishModal(false); _visible = !_visible; _window.SetActive(_visible); }

    private void RefreshAutoState()
    {
        var enabled = AutoResurrection.Enabled;
        if (_displayedAutoState == enabled) return;
        _displayedAutoState = enabled;
        _autoLabel.text = "自动复活：" + (enabled ? "开启" : "关闭") + "  [F8]（普通 / 精英 / 小动物）";
        _autoLabel.color = enabled ? new Color(0.4f, 1f, 0.55f, 1f) : new Color(0.68f, 0.7f, 0.73f, 1f);
        _autoBackground.color = enabled ? new Color(0.06f, 0.3f, 0.13f, 1f) : new Color(0.17f, 0.18f, 0.2f, 1f);
    }

    internal void Refresh(string status, ArmyController.Row[] rows, string support)
    {
        RefreshAutoState();
        RefreshMarkers(rows);
        ReadNameInput();
        if (Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + 0.5f;
        _status.text = status;
        _supportLabel.text = support;
        _lastRows = rows;
        RefreshSelection(rows);
        _count.text = $"已追踪：{rows.Length}  ·  无 Mod 数量上限";
        var pages = Math.Max(1, (rows.Length + 9) / 10);
        _page = Math.Clamp(_page, 0, pages - 1);
        _pageText.text = $"{_page + 1} / {pages}（每页 10 只）";
        for (int i = 0; i < 10; i++)
        {
            int index = _page * 10 + i;
            var exists = index < rows.Length;
            _rowButtons[i].gameObject.SetActive(exists);
            _rowLabels[i].text = exists ? $"{(rows[index].Captain ? "★队长" : "◆")} {ShortName(rows[index].Name)}  HP {rows[index].Health}  {rows[index].State} · {ArmyPolicy.AttackLabel(rows[index].Attack)}" : "";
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
        label.alignment = TextAnchor.MiddleCenter;
        return button;
    }

    internal void ReadPointer()
    {
        if (_modalMode == ModalMode.None && UnityEngine.Input.GetKeyDown(KeyCode.F9)) BeginTargeting();
        if (_targeting) { ReadRallyTarget(); return; }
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

    public void Dispose() { if (_targeting) EndTargeting(); FinishModal(false); UnityEngine.Object.Destroy(_root); UnityEngine.Object.Destroy(_font); }
}
