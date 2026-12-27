namespace Necromancer.Experimental;

internal enum ArmySupport { Fury, Ward, Renewal, March, Phase }

internal static class SupportRules
{
    internal const long One = 65536;
    // Initial balance, independent of army size. Percentage fields use 0..100.
    internal static int Level(int level) => Math.Clamp(level, 1, 1000);
    internal static decimal HealPercent(int level) => Math.Min(35m, 12m + (Level(level) - 1) * .4m);
    internal static long HealFlat(int level) => (20L + 4L * (Level(level) - 1)) * One;
    internal static decimal FuryPercent(int level) => Math.Min(50m, 25m + (Level(level) - 1) * .5m);
    internal static decimal WardPercent(int level) => Math.Min(35m, 20m + (Level(level) - 1) * .25m);
    internal static decimal RenewalPercent(int level) => Math.Min(2.5m, 1.5m + (Level(level) - 1) * .02m);
    internal static int Duration(ArmySupport skill) => skill switch { ArmySupport.Renewal => 10, ArmySupport.Phase => 8, _ => 20 };
    internal static bool GhostRequired(bool recovering, bool phased) => recovering || phased;
    internal static int Cooldown(ArmySupport skill) => skill switch
    { ArmySupport.Fury => 35, ArmySupport.Ward => 40, ArmySupport.Phase => 20, _ => 30 };
    internal static string Name(ArmySupport skill) => skill switch
    { ArmySupport.Fury => "军团狂热", ArmySupport.Ward => "白骨庇护", ArmySupport.Renewal => "灵魂滋养", ArmySupport.Phase => "虚化让道", _ => "亡者行军" };
    internal static long ScaleDamage(long raw, bool fury, bool ward, int furyLevel, int wardLevel)
    {
        if (raw <= 0) return raw;
        decimal amount = raw;
        if (fury) amount *= 1m + FuryPercent(furyLevel) / 100m;
        if (ward) amount *= 1m - WardPercent(wardLevel) / 100m;
        return (long)Math.Min(long.MaxValue, Math.Max(0m, amount));
    }
    internal static long Regenerate(long maximum, long elapsed, int level)
        => maximum <= 0 || elapsed <= 0 ? 0 : (long)Math.Min(long.MaxValue,
            (decimal)maximum * Math.Min(elapsed, One) / One * RenewalPercent(level) / 100m);
}

// Verified simulation time; no wall-clock calls or native object references.
internal sealed class SupportTimers
{
    internal sealed record Cast(long Started, long Ends, long Ready, int Level, HashSet<string> Members);
    private readonly Dictionary<ArmySupport, Cast> _casts = new();
    internal bool TryCast(ArmySupport skill, long now, int level, IEnumerable<string> members)
    {
        if (!Enum.IsDefined(typeof(ArmySupport), skill) || now < 0 || CooldownLeft(skill, now) > 0) return false;
        var recipients = members.Where(id => !string.IsNullOrWhiteSpace(id)).ToHashSet(StringComparer.Ordinal);
        if (recipients.Count == 0) return false;
        _casts[skill] = new(now, checked(now + SupportRules.Duration(skill) * SupportRules.One),
            checked(now + SupportRules.Cooldown(skill) * SupportRules.One), SupportRules.Level(level), recipients);
        return true;
    }
    internal bool Active(ArmySupport skill, string member, long now, out int level)
    {
        level = 1;
        if (!_casts.TryGetValue(skill, out var cast) || now < cast.Started || now >= cast.Ends || !cast.Members.Contains(member)) return false;
        level = cast.Level; return true;
    }
    internal long ActiveElapsed(ArmySupport skill, string member, long now, long elapsed, out int level)
    {
        level = 1;
        if (!_casts.TryGetValue(skill, out var cast) || elapsed <= 0 || !cast.Members.Contains(member)) return 0;
        level = cast.Level;
        return Math.Max(0, Math.Min(now, cast.Ends) - Math.Max(now - elapsed, cast.Started));
    }
    internal long CooldownLeft(ArmySupport skill, long now) => _casts.TryGetValue(skill, out var cast) ? Math.Max(0, cast.Ready - now) : 0;
    internal long DurationLeft(ArmySupport skill, long now) => _casts.TryGetValue(skill, out var cast) ? Math.Max(0, cast.Ends - now) : 0;
    internal void Clear() => _casts.Clear();
}
