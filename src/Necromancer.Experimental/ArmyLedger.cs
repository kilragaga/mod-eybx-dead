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
    public List<MemberRecord> Members { get; init; } = new();
}

internal sealed class ArmyLedger
{
    internal readonly Dictionary<string, MemberRecord> Members;
    private readonly Dictionary<long, int> _counters;
    private readonly string _character, _realm;
    internal ArmyLedger(ArmyDocument document)
    {
        if (document.Schema != 1) throw new InvalidDataException("Unsupported army save schema.");
        _character = document.CharacterId;
        _realm = document.RealmId;
        _counters = new(document.Counters ?? throw new InvalidDataException("Missing counters."));
        Members = new(StringComparer.Ordinal);
        foreach (var member in document.Members ?? throw new InvalidDataException("Missing members."))
        {
            if (!Guid.TryParseExact(member.Id, "N", out _) || member.NpcGuid == 0 || member.Serial <= 0
                || member.StoredHealthRatio < 0 || member.StoredHealthRatio > 65536
                || !Enum.IsDefined(typeof(SoldierOrder), member.Order) || !Enum.IsDefined(typeof(AttackMode), member.Attack) || !Members.TryAdd(member.Id, member))
                throw new InvalidDataException("Invalid or duplicate army member.");
            _counters[member.NpcGuid] = Math.Max(_counters.GetValueOrDefault(member.NpcGuid), member.Serial);
        }
    }
    internal MemberRecord Add(MemberRecord template)
    {
        var serial = checked(_counters.GetValueOrDefault(template.NpcGuid) + 1);
        var member = template with { Id = Guid.NewGuid().ToString("N"), Serial = serial };
        Members.Add(member.Id, member);
        _counters[member.NpcGuid] = serial;
        return member;
    }
    internal void Rename(string id, string value)
    {
        if (Members.TryGetValue(id, out var member)) Members[id] = member with { CustomName = SoldierNames.Clean(value) };
    }
    internal ArmyDocument Snapshot() => new() { CharacterId = _character, RealmId = _realm,
        Counters = new(_counters), Members = Members.Values.OrderBy(m => m.NpcGuid).ThenBy(m => m.Serial).ToList() };
}
