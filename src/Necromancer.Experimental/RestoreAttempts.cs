namespace Necromancer.Experimental;
internal enum RestoreIssue { ResourceLoading, Unsupported, BeforeSpawn, Uncertain }
internal sealed class RestoreAttempts
{
    internal sealed record Entry(RestoreIssue Issue, int Attempts, long RetryAt);
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    internal bool Blocked(string id) => _entries.TryGetValue(id, out var e) && e.Issue is RestoreIssue.Unsupported or RestoreIssue.Uncertain;
    internal bool Ready(string id, long now) => !Blocked(id) && (!_entries.TryGetValue(id, out var e) || now >= e.RetryAt);
    internal bool Fail(string id, RestoreIssue issue, long now)
    {
        _entries.TryGetValue(id, out var old);
        var attempts = Math.Min(1000000, (old?.Attempts ?? 0) + 1);
        long delay = Math.Min(120, 10L << Math.Min(4, attempts - 1)) * 65536;
        _entries[id] = new(issue, attempts, now > long.MaxValue - delay ? long.MaxValue : now + delay);
        return old == null || old.Issue != issue;
    }
    internal string Status(string id, long now)
    {
        if (!_entries.TryGetValue(id, out var e)) return "等待放出";
        if (e.Issue == RestoreIssue.Uncertain) return "生成待核实（记录保留）";
        if (e.Issue == RestoreIssue.Unsupported) return "类型不支持（记录保留）";
        var seconds = Math.Max(0, (e.RetryAt - now + 65535) / 65536);
        return e.Issue == RestoreIssue.ResourceLoading ? $"资源未就绪 · {seconds}s 后重试" : $"放出失败 · {seconds}s 后重试";
    }
    internal void Remove(string id) => _entries.Remove(id);
    internal void Clear() => _entries.Clear();
}
internal readonly record struct RosterCounts(int Present, int Recovering, int Stored, int Waiting, int Attention)
{
    internal int Total => Present + Recovering + Stored + Waiting + Attention;
    internal string Summary => $"共{Total} · 出场{Present} · 恢复{Recovering} · 收起{Stored} · 待放{Waiting} · 异常{Attention}";
    internal static RosterCounts Count(IEnumerable<(bool Present, bool Recovering, bool Stored, bool Attention)> rows)
    {
        int live=0, recovery=0, stored=0, waiting=0, attention=0;
        foreach (var r in rows)
            if(r.Present) { if(r.Recovering) recovery++; else live++; }
            else if(r.Stored) stored++;
            else if(r.Attention) attention++;
            else waiting++;
        return new(live,recovery,stored,waiting,attention);
    }
}

internal static class DeploymentFeedback
{
    // Desired Stowed state is not proof that the native entity actually disappeared.
    internal static string Describe(IReadOnlyDictionary<string, bool> plan,
        IEnumerable<(string Id, bool Present, bool Attention)> rows)
    {
        var live = rows.ToDictionary(r => r.Id);
        int store=0, stored=0, deploy=0, deployed=0, errors=0;
        foreach(var p in plan)
        {
            bool known = live.TryGetValue(p.Key,out var row);
            if(p.Value) { store++; if(known && !row.Present) stored++; }
            else { deploy++; if(known && row.Present) deployed++; else if(known && row.Attention) errors++; }
        }
        var done = stored == store && deployed == deploy;
        var text = done ? $"阵容已到位：出场{deployed} / 收起{stored}"
            : $"收起 {stored}/{store} · 放出 {deployed}/{deploy}";
        return errors == 0 ? text : text + $" · {errors}只需核查，记录保留";
    }
}
