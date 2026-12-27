using UnityEngine;
using UnityEngine.UI;

namespace Necromancer.Experimental;

internal sealed partial class NativeArmyPanel
{
    private readonly Canvas _canvas;
    private readonly RectTransform _markerLayer;
    private readonly Dictionary<string, Text> _markers = new();
    private ArmyController.Row[] _lastRows = Array.Empty<ArmyController.Row>();
    private string _selected = "";
    private Text _selection = null!, _editTitle = null!, _editValue = null!, _editHelp = null!, _stowLabel = null!;
    private GameObject _editor = null!;
    private PanelButton _clear = null!;
    private enum ModalMode { None, Rename, Execute }
    private ModalMode _modalMode;
    private string _editMember = "", _editText = "";
    private bool _replaceText;
    private bool _wasComposing;
    private IMECompositionMode _previousIme;
    private float _nextMarkers;
    private bool _targeting;
    private Text _targetHint = null!, _rallyMarker = null!, _attackLabel = null!, _captainLabel = null!;
    private Vector3? _rallyPoint;

    private static string ShortName(string value)
    {
        var indices = System.Globalization.StringInfo.ParseCombiningCharacters(value);
        return indices.Length > 16 ? value[..indices[16]] + "…" : value;
    }

    private void BuildManagement(RectTransform panel)
    {
        Button(Rect("Rally", panel, 370, 120, 175, 40), "集合点 [F9]", BeginTargeting);
        Button(Rect("FollowAll", panel, 555, 120, 177, 40), "全体跟随", () => _command(new(ArmyController.CommandKind.FollowAll, "")));
        _selection = Label(Rect("Selection", panel, 18, 596, 714, 38), "选择一只亡灵进行管理", 18);
        Button(Rect("Rename", panel, 18, 640, 132, 36), "改名", () => OpenModal(ModalMode.Rename));
        Button(Rect("Follow", panel, 160, 640, 132, 36), "跟随作战", () => Send(ArmyController.CommandKind.Follow));
        Button(Rect("Hold", panel, 302, 640, 132, 36), "原地待命", () => Send(ArmyController.CommandKind.Hold));
        Button(Rect("Rest", panel, 444, 640, 132, 36), "撤退休整", () => Send(ArmyController.CommandKind.Rest));
        Button(Rect("Execute", panel, 586, 640, 146, 36), "处死 / 移除", () => OpenModal(ModalMode.Execute));
        var attack = Button(Rect("AttackMode", panel, 18, 684, 350, 36), "", () => Send(ArmyController.CommandKind.CycleAttack));
        _attackLabel = Label(Rect("AttackText", attack.Rect, 8, 0, 334, 36), "攻击模式：未选择", 17);
        var captain = Button(Rect("Captain", panel, 380, 684, 352, 36), "", () => Send(ArmyController.CommandKind.ToggleCaptain));
        _captainLabel = Label(Rect("CaptainText", captain.Rect, 8, 0, 336, 36), "队长身份：未选择", 17);
        var stow = Button(Rect("Stow", panel, 18, 728, 230, 36), "", () => Send(ArmyController.CommandKind.ToggleStow));
        _stowLabel = Label(Rect("StowText", stow.Rect, 8, 0, 214, 36), "收起 / 放出选中亡灵", 17);
        Button(Rect("StowAll", panel, 260, 728, 230, 36), "全部收起（赶路）", () => _command(new(ArmyController.CommandKind.StowAll, "")));
        Button(Rect("DeployAll", panel, 502, 728, 230, 36), "全部放出", () => _command(new(ArmyController.CommandKind.DeployAll, "")));
        _targetHint = Label(Rect("RallyHint", _root.transform, 480, 40, 1000, 70), "点击可行走地面设置集合点；Esc 取消", 24);
        _targetHint.color = new Color(1, 0.86f, 0.3f, 1);
        _targetHint.gameObject.SetActive(false);
        _rallyMarker = Label(Rect("RallyPoint", _markerLayer, 0, 0, 240, 40), "◆ 集合点", 20);
        _rallyMarker.color = new Color(1, 0.86f, 0.3f, 1);
        _rallyMarker.alignment = TextAnchor.MiddleCenter;
        _rallyMarker.gameObject.SetActive(false);
        var modal = Rect("Editor", panel, 64, 260, 632, 290);
        _editor = modal.gameObject;
        modal.gameObject.AddComponent<Image>().color = new Color(0.035f, 0.055f, 0.07f, 1);
        _editTitle = Label(Rect("EditTitle", modal, 20, 14, 590, 42), "", 22);
        _editValue = Label(Rect("EditValue", modal, 20, 66, 590, 66), "", 22);
        _editHelp = Label(Rect("EditHelp", modal, 20, 138, 590, 66), "", 17);
        Button(Rect("SaveName", modal, 20, 224, 180, 40), "确认", () => FinishModal(true), true);
        _clear = Button(Rect("ClearName", modal, 224, 224, 180, 40), "恢复默认名", () => { _editText = ""; _replaceText = false; }, true);
        Button(Rect("CancelName", modal, 428, 224, 180, 40), "取消", () => FinishModal(false), true);
        _editor.SetActive(false);
    }

    private void RefreshSelection(ArmyController.Row[] rows)
    {
        if (_targeting && !rows.Any(r => r.Present)) EndTargeting();
        var row = rows.FirstOrDefault(r => r.MemberId == _selected);
        if (row == null)
        {
            _selected = "";
            _selection.text = "选择一只亡灵进行管理";
            _attackLabel.text = "攻击模式：未选择";
            _captainLabel.text = "队长身份：未选择";
            _stowLabel.text = "收起 / 放出选中亡灵";
            if (_modalMode != ModalMode.None && !rows.Any(r => r.MemberId == _editMember)) FinishModal(false);
        }
        else
        {
            _selection.text = $"已选：{row.Name}  ·  {row.State}";
            _stowLabel.text = row.Stowed ? "放出这个亡灵" : "收起这个亡灵";
            _attackLabel.text = "攻击：" + ArmyPolicy.AttackLabel(row.Attack) + "（点击切换）";
            _captainLabel.text = row.Captain ? "★ 队长：开启（点击取消）" : "队长：关闭（点击任命）";
            _captainLabel.color = row.Captain ? new Color(1, 0.85f, 0.3f, 1) : new Color(0.7f, 0.73f, 0.75f, 1);
        }
    }
    private void Send(ArmyController.CommandKind kind)
    {
        if (_selected.Length == 0) return;
        _command(new(kind, _selected));
        _nextRefresh = 0;
    }
    private void OpenModal(ModalMode mode)
    {
        var row = _lastRows.FirstOrDefault(r => r.MemberId == _selected);
        if (row == null) return;
        _modalMode = mode;
        _editMember = row.MemberId;
        _editText = row.Name;
        _replaceText = true;
        _wasComposing = false;
        _editTitle.text = mode == ModalMode.Rename ? "修改亡灵名字" : "确认永久移除这个成员？";
        _editHelp.text = mode == ModalMode.Rename
            ? "支持中文输入法、Ctrl+V 粘贴；首次输入替换原名。\nEnter 保存 / Esc 取消；清空后保存恢复默认名，最多 32 字。"
            : "该亡灵将从长期军团中删除，重进游戏也不会恢复。\n仅关闭面板或取消，不会移除成员。";
        _clear.gameObject.SetActive(mode == ModalMode.Rename);
        _previousIme = UnityEngine.Input.imeCompositionMode;
        if (mode == ModalMode.Rename) UnityEngine.Input.imeCompositionMode = IMECompositionMode.On;
        ArmyController.TextEntryActive = mode == ModalMode.Rename;
        _editor.SetActive(true);
        _editValue.text = _editText;
    }
    private void FinishModal(bool confirm)
    {
        if (_modalMode == ModalMode.None) return;
        if (confirm) _command(new(_modalMode == ModalMode.Rename ? ArmyController.CommandKind.Rename : ArmyController.CommandKind.Execute,
            _editMember, _modalMode == ModalMode.Rename ? SoldierNames.Clean(_editText) : ""));
        if (_modalMode == ModalMode.Rename) UnityEngine.Input.imeCompositionMode = _previousIme;
        ArmyController.TextEntryActive = false;
        Interlocked.Exchange(ref ArmyController.InputResumeAt, Environment.TickCount64 + 150);
        _modalMode = ModalMode.None;
        _editor.SetActive(false);
        _nextRefresh = 0;
    }
    private void ReadNameInput()
    {
        if (_modalMode == ModalMode.None) return;
        if (UnityEngine.Input.GetKeyDown(KeyCode.Escape)) { FinishModal(false); return; }
        if (_modalMode != ModalMode.Rename) return;
        var composing = UnityEngine.Input.compositionString;
        bool control = UnityEngine.Input.GetKey(KeyCode.LeftControl) || UnityEngine.Input.GetKey(KeyCode.RightControl);
        if (control && UnityEngine.Input.GetKeyDown(KeyCode.V))
        {
            _editText = SoldierNames.Clean((_replaceText ? "" : _editText) + GUIUtility.systemCopyBuffer, false);
            _replaceText = false;
        }
        else if (control && UnityEngine.Input.GetKeyDown(KeyCode.A)) _replaceText = true;
        else if (!control)
        {
            foreach (var character in UnityEngine.Input.inputString)
            {
                if (character == '\b') { if (composing.Length == 0) { _editText = _replaceText ? "" : SoldierNames.Backspace(_editText); _replaceText = false; } }
                else if (character is '\n' or '\r') { if (composing.Length == 0 && !_wasComposing) { FinishModal(true); return; } }
                else if (!char.IsControl(character)) { if (_replaceText) _editText = ""; _replaceText = false; _editText += character; }
            }
        }
        _wasComposing = composing.Length != 0;
        _editText = SoldierNames.Clean(_editText, false);
        _editValue.text = (_editText.Length == 0 ? "（保存后使用单位名＋序号）" : _editText) + (composing.Length == 0 ? "" : "  [" + composing + "]");
    }

    private void RefreshMarkers(ArmyController.Row[] rows)
    {
        if (Time.unscaledTime < _nextMarkers) return;
        _nextMarkers = Time.unscaledTime + 0.1f;
        var camera = Camera.main;
        foreach (var marker in _markers.Values) marker.gameObject.SetActive(false);
        _rallyMarker.gameObject.SetActive(false);
        if (camera == null) return;
        var live = rows.Select(r => r.MemberId).ToHashSet();
        foreach (var stale in _markers.Keys.Where(id => !live.Contains(id)).ToArray())
        { UnityEngine.Object.Destroy(_markers[stale].gameObject); _markers.Remove(stale); }
        var scale = _canvas.scaleFactor;
        if (scale <= 0) return;
        if (_rallyPoint is { } rally)
        {
            var p = camera.WorldToScreenPoint(rally + new Vector3(0, 0.3f, 0));
            if (p.z > 0 && p.x >= 0 && p.x <= Screen.width && p.y >= 0 && p.y <= Screen.height)
            {
                _rallyMarker.rectTransform.anchoredPosition = new Vector2(p.x / scale - 120, -(Screen.height - p.y) / scale);
                _rallyMarker.gameObject.SetActive(true);
            }
        }
        foreach (var row in rows)
        {
            if (!row.Present || row.Distance > 80) continue; // Presentation culling only; never deletes army members.
            var screen = camera.WorldToScreenPoint(row.Position + new Vector3(0, 2.4f, 0));
            if (screen.z <= 0 || screen.x < 0 || screen.x > Screen.width || screen.y < 0 || screen.y > Screen.height) continue;
            if (!_markers.TryGetValue(row.MemberId, out var label))
            {
                var rect = Rect("UndeadName", _markerLayer, 0, 0, 320, 30);
                label = Label(rect, "", 17);
                label.alignment = TextAnchor.MiddleCenter;
                var outline = rect.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0, 0, 0, 0.95f);
                outline.effectDistance = new Vector2(1, -1);
                _markers.Add(row.MemberId, label);
            }
            label.rectTransform.anchoredPosition = new Vector2(screen.x / scale - 160, -(Screen.height - screen.y) / scale);
            label.text = (row.Captain ? "[亡灵队长] " : "[亡灵] ") + row.Name;
            label.color = row.MemberId == _selected ? new Color(1, 0.85f, 0.3f, 1)
                : row.Recovering ? new Color(1, 0.65f, 0.3f, 1) : new Color(0.35f, 1, 0.55f, 1);
            label.gameObject.SetActive(true);
        }
    }

    private void BeginTargeting()
    {
        if (_modalMode != ModalMode.None || !_lastRows.Any(row => row.Present)) return;
        _targeting = true;
        ArmyController.TargetingActive = true;
        _window.SetActive(false);
        _targetHint.text = "点击可行走地面设置集合点；Esc 取消";
        _targetHint.gameObject.SetActive(true);
    }
    private void EndTargeting()
    {
        _targeting = false;
        ArmyController.TargetingActive = false;
        Interlocked.Exchange(ref ArmyController.InputResumeAt, Environment.TickCount64 + 150);
        _targetHint.gameObject.SetActive(false);
        _window.SetActive(_visible);
    }
    private void ReadRallyTarget()
    {
        if (UnityEngine.Input.GetKeyDown(KeyCode.Escape)) { EndTargeting(); return; }
        if (!UnityEngine.Input.GetMouseButtonDown(0)) return;
        var camera = Camera.main;
        if (camera == null) { _targetHint.text = "当前无场景镜头，Esc 取消后进入国度再试"; return; }
        var ray = camera.ScreenPointToRay(UnityEngine.Input.mousePosition);
        var candidates = new List<RaycastHit>();
        foreach (var hit in Physics.RaycastAll(ray, 2000, -1, QueryTriggerInteraction.Ignore))
            if (hit.normal.y >= 0.5f && hit.collider != null
                && hit.collider.GetComponentInParent<Il2CppMoon.Forsaken.EntityView>() == null) candidates.Add(hit);
        if (candidates.Count == 0) { _targetHint.text = "没有选中地面，请点击平坦可行走的位置；Esc 取消"; return; }
        var point = candidates.OrderBy(hit => hit.distance).First().point;
        _rallyPoint = point;
        _command(new(ArmyController.CommandKind.Rally, "", Target: point));
        EndTargeting();
    }
}
