using UnityEngine;
using UnityEngine.UI;

namespace Necromancer.Experimental;

internal sealed partial class NativeArmyPanel
{
    private SquadRecord[] _squads = Array.Empty<SquadRecord>();
    private int _squadIndex, _squadPage;
    private Text _squadTitle = null!, _squadPageLabel = null!, _squadActivateLabel = null!;
    private readonly PanelButton[] _squadMembers = new PanelButton[RowsPerPage];
    private SquadRecord? SelectedSquad => _squads.Length == 0 ? null : _squads[Math.Clamp(_squadIndex, 0, _squads.Length - 1)];

    private void BuildSquads(RectTransform page)
    {
        Button(Rect("PreviousSquad", page, 16, 0, 100, 32), "上一队", () => { _squadIndex--; _nextRefresh = 0; });
        _squadTitle = Label(Rect("SquadTitle", page, 128, 0, 364, 32), "尚无编队", 19);
        Button(Rect("NextSquad", page, 504, 0, 100, 32), "下一队", () => { _squadIndex++; _nextRefresh = 0; });
        Button(Rect("CreateSquad", page, 16, 42, 188, 32), "新建编队", () => _command(new(ArmyController.CommandKind.CreateSquad, "")));
        Button(Rect("RenameSquad", page, 216, 42, 188, 32), "编队改名", () => OpenSquadModal(false));
        Button(Rect("DeleteSquad", page, 416, 42, 188, 32), "删除编队", () => OpenSquadModal(true));
        Label(Rect("SquadHelp", page, 16, 84, 588, 48), "点击成员切换勾选；同一成员可加入多个编队。\n切换阵容会收起队外成员、依次放出队内成员。", 16);
        for (int i = 0; i < RowsPerPage; i++)
            _squadMembers[i] = Button(Rect("SquadMember" + i, page, 16, 140 + i * 36, 588, 32), "", () => { });
        Button(Rect("SquadPagePrevious", page, 16, 362, 100, 28), "上一页", () => { _squadPage--; _nextRefresh = 0; });
        _squadPageLabel = Label(Rect("SquadPage", page, 132, 362, 356, 28), "", 16);
        Button(Rect("SquadPageNext", page, 504, 362, 100, 28), "下一页", () => { _squadPage++; _nextRefresh = 0; });
        var activate = Button(Rect("ActivateSquad", page, 16, 404, 588, 44), "", () => {
            if (SelectedSquad is { Members.Length: > 0 } squad) _command(new(ArmyController.CommandKind.ActivateSquad, squad.Id));
        });
        _squadActivateLabel = Label(Rect("ActivateText", activate.Rect, 8, 0, 572, 44), "", 18);
        _squadActivateLabel.alignment = TextAnchor.MiddleCenter;
        Label(Rect("SquadFooter", page, 16, 456, 588, 28), "保留伤势和命令 · 空编队不能切换 · 删除编队不会删除亡灵", 15);
    }
    private void RefreshSquads(ArmyController.Row[] rows, SquadRecord[] squads)
    {
        if (squads.Length > _squads.Length) _squadIndex = squads.Length - 1;
        _squads = squads;
        _squadIndex = Math.Clamp(_squadIndex, 0, Math.Max(0, squads.Length - 1));
        var squad = SelectedSquad;
        _squadTitle.text = squad == null ? "先点击「新建编队」" : $"{_squadIndex + 1}/{squads.Length}  {ShortName(squad.Name)}（{squad.Members.Length}）";
        var pages = Math.Max(1, (rows.Length + RowsPerPage - 1) / RowsPerPage);
        _squadPage = Math.Clamp(_squadPage, 0, pages - 1);
        _squadPageLabel.text = $"成员 {_squadPage + 1} / {pages}";
        var members = squad?.Members.ToHashSet(StringComparer.Ordinal);
        for (int i = 0; i < _squadMembers.Length; i++)
        {
            var index = _squadPage * RowsPerPage + i;
            var button = _squadMembers[i];
            bool exists = index < rows.Length;
            button.gameObject.SetActive(exists);
            if (!exists) continue;
            var row = rows[index];
            var selected = members?.Contains(row.MemberId) == true;
            // Keep the label directly: the tab can be inactive during refresh.
            button.Label.text = $"{(selected ? "[√]" : "[  ]")} {ShortName(row.Name)}  ·  {row.State}";
            button.gameObject.GetComponent<Image>().color = selected ? new Color(.18f, .4f, .25f, 1) : new Color(.1f, .18f, .2f, 1);
            button.Handler = () => {
                if (squad != null) _command(new(ArmyController.CommandKind.ToggleSquadMember, squad.Id, row.MemberId));
                _nextRefresh = 0;
            };
        }
        _squadActivateLabel.text = squad == null || squad.Members.Length == 0 ? "请先勾选编队成员" : "切换到此编队：收起队外 / 放出队内";
    }
    private void OpenSquadModal(bool delete)
    {
        if (SelectedSquad is not { } squad) return;
        _modalMode = delete ? ModalMode.DeleteSquad : ModalMode.RenameSquad;
        _editMember = squad.Id; _editText = squad.Name;
        _replaceText = true; _wasComposing = false;
        _editTitle.text = delete ? "确认删除这个编队？" : "修改编队名称";
        _editHelp.text = delete ? "仅移除编队配置，不删除成员，不改变出场状态。" : "支持中文输入法、Ctrl+V；Enter 保存 / Esc 取消。";
        _clear.gameObject.SetActive(false);
        _previousIme = UnityEngine.Input.imeCompositionMode;
        if (!delete) UnityEngine.Input.imeCompositionMode = IMECompositionMode.On;
        ArmyController.TextEntryActive = !delete;
        _editValue.text = _editText;
        _editor.SetActive(true);
    }
}
