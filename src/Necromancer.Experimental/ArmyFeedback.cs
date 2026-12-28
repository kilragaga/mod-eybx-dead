namespace Necromancer.Experimental;
internal sealed partial class ArmyController
{
    private string _feedback = "F7 面板 · F8 自动复活 · F9 集合点";
    private string _operationNotice = "军团就绪";
    private Dictionary<string, bool>? _deploymentPlan;
    private void Notice(string text) { _deploymentPlan = null; _operationNotice = text; }
    private void UpdateFeedback(Row[] rows)
    {
        var save = _store.LastError != null ? "保存失败，记录尚未落盘" : _dirty || _store.IsWriting ? "保存中" : "已保存";
        var counts = RosterCounts.Count(rows.Select(r => (r.Present, r.Recovering, r.Stowed, r.Attention)));
        _persistenceStatus = counts.Summary + "\n" + save;
        var message = _operationNotice;
        if (_deploymentPlan != null)
            message = DeploymentFeedback.Describe(_deploymentPlan, rows.Select(r => (r.MemberId, r.Present, r.Attention)));
        Volatile.Write(ref _feedback, message + " · " + save);
    }
}
