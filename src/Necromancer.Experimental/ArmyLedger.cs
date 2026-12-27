using System.Globalization;

namespace Necromancer.Experimental;

internal enum SoldierOrder { Follow, Hold, Rally }
internal enum AttackMode { Active, Retaliate, Passive }

internal static class ArmyPolicy
{
    internal static (double X, double Z) FollowOffset(int slot)
    {
        if (slot < 0) throw new ArgumentOutOfRangeException(nameof(slot));
        var angle = slot * 2.399963229728653;
        var radius = 3.5 + 1.6 * Math.Sqrt(slot);
        return (Math.Cos(angle) * radius, Math.Sin(angle) * radius);
    }
    internal static (double X, double Z) RallyOffset(int slot)
    {
        if (slot < 0) throw new ArgumentOutOfRangeException(nameof(slot));
        var angle = slot * 2.399963229728653;
        var radius = 1.8 * Math.Sqrt(slot);
        return (Math.Cos(angle) * radius, Math.Sin(angle) * radius);
    }
    internal static string AttackLabel(AttackMode mode) => mode switch
    { AttackMode.Active => "主动进攻", AttackMode.Retaliate => "受击反击", _ => "完全停战" };
}

internal static class SoldierNames
{
    internal const int MaxLength = 32;
    internal static string Prefix(bool captain) => captain ? "[亡灵奴仆队长] " : "[亡灵奴仆] ";
    internal static string LocalizedBaseName(string? simplified, string? traditional, string? resolved)
        => Clean(!string.IsNullOrWhiteSpace(simplified) ? simplified
            : !string.IsNullOrWhiteSpace(traditional) ? traditional : resolved);
    internal static string Clean(string? value, bool trim = true)
    {
        var text = new string((value ?? "").Where(c => !char.IsControl(c)).ToArray());
        if (trim) text = text.Trim();
        var indices = StringInfo.ParseCombiningCharacters(text);
        return indices.Length > MaxLength ? text[..indices[MaxLength]] : text;
    }
    internal static string Backspace(string value)
    {
        var indices = StringInfo.ParseCombiningCharacters(value);
        return indices.Length == 0 ? "" : value[..indices[^1]];
    }
    internal static string Display(MemberRecord member, string? localized = null)
        => string.IsNullOrWhiteSpace(member.CustomName)
            ? $"{Clean(string.IsNullOrWhiteSpace(localized) ? member.BaseName : localized)} {member.Serial}"
            : member.CustomName;
}

// Only stable resource identifiers and managed values are serialized. No Frame,
// EntityRef, native storage indices, Unity objects, or component pointers.
internal sealed record MemberRecord
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public long NpcGuid { get; init; }
    public string BaseName { get; init; } = "亡灵";
    public int Serial { get; init; }
    public string CustomName { get; init; } = "";
    public SoldierOrder Order { get; init; }
    public AttackMode Attack { get; init; }
    public bool Captain { get; init; }
    public bool Stowed { get; init; }
    public long StoredHealthRatio { get; init; } = 65536;
    public long RallyX { get; init; }
    public long RallyY { get; init; }
    public long RallyZ { get; init; }
    public bool Recovering { get; init; }
    public bool HasEquipment { get; init; }
    public long MainWeapon { get; init; }
    public long OffHandItem { get; init; }
    public bool HasShield { get; init; }
    public bool CanBlock { get; init; }
}

internal sealed record ArmyDocument
{
    public int Schema { get; init; } = 1;
    public string CharacterId { get; init; } = "";
    public string RealmId { get; init; } = "";
    public Dictionary<long, int> Counters { get; init; } = new();
    public Dictionary<string, int> NameCounters { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<MemberRecord> Members { get; init; } = new();
    public List<SquadRecord> Squads { get; init; } = new();
}

internal sealed record SquadRecord
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "编队";
    public string[] Members { get; init; } = Array.Empty<string>();
}

internal sealed class ArmyLedger
{
    internal readonly Dictionary<string, MemberRecord> Members;
    internal readonly Dictionary<string, SquadRecord> Squads = new(StringComparer.Ordinal);
    private readonly Dictionary<long, int> _counters;
    private readonly Dictionary<string, int> _nameCounters;
    private readonly string _character, _realm;
    internal ArmyLedger(ArmyDocument document)
    {
        if (document.Schema != 1) throw new InvalidDataException("Unsupported army save schema.");
        _character = document.CharacterId;
        _realm = document.RealmId;
        _counters = new(document.Counters ?? throw new InvalidDataException("Missing counters."));
        _nameCounters = new(document.NameCounters ?? throw new InvalidDataException("Missing name counters."), StringComparer.OrdinalIgnoreCase);
        if (_nameCounters.Any(p => string.IsNullOrWhiteSpace(p.Key) || p.Value < 0)) throw new InvalidDataException("Invalid name counters.");
        Members = new(StringComparer.Ordinal);
        foreach (var member in document.Members ?? throw new InvalidDataException("Missing members."))
        {
            if (!Guid.TryParseExact(member.Id, "N", out _) || member.NpcGuid == 0 || member.Serial <= 0
                || member.StoredHealthRatio < 0 || member.StoredHealthRatio > 65536
                || !Enum.IsDefined(typeof(SoldierOrder), member.Order) || !Enum.IsDefined(typeof(AttackMode), member.Attack) || !Members.TryAdd(member.Id, member))
                throw new InvalidDataException("Invalid or duplicate army member.");
            _counters[member.NpcGuid] = Math.Max(_counters.GetValueOrDefault(member.NpcGuid), member.Serial);
            var key = NameKey(member.BaseName);
            _nameCounters[key] = Math.Max(_nameCounters.GetValueOrDefault(key), member.Serial);
        }
        foreach (var squad in document.Squads ?? throw new InvalidDataException("Missing squads."))
        {
            if (!Guid.TryParseExact(squad.Id, "N", out _) || string.IsNullOrWhiteSpace(squad.Name)
                || squad.Members == null || !Squads.TryAdd(squad.Id, squad with {
                    Members = squad.Members.Where(Members.ContainsKey).Distinct(StringComparer.Ordinal).ToArray() }))
                throw new InvalidDataException("Invalid or duplicate squad.");
        }
    }
    internal MemberRecord Add(MemberRecord template)
    {
        var key = NameKey(template.BaseName);
        var serial = checked(Math.Max(_counters.GetValueOrDefault(template.NpcGuid), _nameCounters.GetValueOrDefault(key)) + 1);
        var member = template with { Id = Guid.NewGuid().ToString("N"), Serial = serial };
        Members.Add(member.Id, member);
        _counters[member.NpcGuid] = serial;
        _nameCounters[key] = serial;
        return member;
    }
    private static string NameKey(string name) => SoldierNames.Clean(name) is { Length: > 0 } key ? key : "亡灵奴仆";

    // A Chinese asset may load later than the recruit. Merge equal displayed names
    // and repair only collisions; stable IDs, custom names and unrelated serials stay intact.
    internal bool RefreshDefaultNames(Func<long, string, string> resolve)
    {
        bool changed = false;
        foreach (var member in Members.Values.ToArray())
        {
            var name = NameKey(resolve(member.NpcGuid, member.BaseName));
            if (name != member.BaseName) { Members[member.Id] = member with { BaseName = name }; changed = true; }
        }
        foreach (var group in Members.Values.GroupBy(m => NameKey(m.BaseName), StringComparer.OrdinalIgnoreCase))
        {
            var next = Math.Max(_nameCounters.GetValueOrDefault(group.Key), group.Max(m => m.Serial));
            var used = new HashSet<int>();
            foreach (var member in group.OrderBy(m => m.Serial).ThenBy(m => m.Id, StringComparer.Ordinal))
            {
                if (used.Add(member.Serial)) continue;
                next = checked(next + 1);
                Members[member.Id] = member with { Serial = next };
                used.Add(next);
                _counters[member.NpcGuid] = Math.Max(_counters.GetValueOrDefault(member.NpcGuid), next);
                changed = true;
            }
            if (_nameCounters.GetValueOrDefault(group.Key) != next) { _nameCounters[group.Key] = next; changed = true; }
        }
        return changed;
    }
    internal void Rename(string id, string value)
    {
        if (Members.TryGetValue(id, out var member)) Members[id] = member with { CustomName = SoldierNames.Clean(value) };
    }
    internal SquadRecord CreateSquad()
    {
        var used = Squads.Values.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int serial = 1;
        while (used.Contains("编队 " + serial)) serial++;
        var squad = new SquadRecord { Name = "编队 " + serial };
        Squads.Add(squad.Id, squad);
        return squad;
    }
    internal void ToggleSquadMember(string squadId, string memberId)
    {
        if (!Squads.TryGetValue(squadId, out var squad) || !Members.ContainsKey(memberId)) return;
        var ids = squad.Members.ToHashSet(StringComparer.Ordinal);
        if (!ids.Add(memberId)) ids.Remove(memberId);
        Squads[squadId] = squad with { Members = ids.OrderBy(id => id, StringComparer.Ordinal).ToArray() };
    }
    internal void RenameSquad(string id, string name)
    {
        name = SoldierNames.Clean(name);
        if (name.Length != 0 && Squads.TryGetValue(id, out var squad)) Squads[id] = squad with { Name = name };
    }
    internal Dictionary<string, bool>? SquadStowPlan(string id)
    {
        if (!Squads.TryGetValue(id, out var squad)) return null;
        var active = squad.Members.Where(Members.ContainsKey).ToHashSet(StringComparer.Ordinal);
        return active.Count == 0 ? null : Members.Keys.ToDictionary(member => member, member => !active.Contains(member), StringComparer.Ordinal);
    }
    internal void RemoveMember(string id)
    {
        Members.Remove(id);
        foreach (var squad in Squads.Values.Where(s => s.Members.Contains(id)).ToArray())
            Squads[squad.Id] = squad with { Members = squad.Members.Where(member => member != id).ToArray() };
    }
    internal ArmyDocument Snapshot() => new() { CharacterId = _character, RealmId = _realm,
        Counters = new(_counters), NameCounters = new(_nameCounters, StringComparer.OrdinalIgnoreCase),
        Members = Members.Values.OrderBy(m => m.NpcGuid).ThenBy(m => m.Serial).ToList(),
        Squads = Squads.Values.Select(s => s with { Members = s.Members.ToArray() }).ToList() };
}
