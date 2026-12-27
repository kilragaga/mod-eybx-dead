using Necromancer.Experimental;

internal static class SupportTests
{
    internal static void Run()
    {
        const long one = SupportRules.One;
        int count = 0;
        void Check(bool value, string name) { if (!value) throw new Exception(name); count++; Console.WriteLine("PASS " + name); }
        Check(SupportRules.Duration(ArmySupport.Phase) == 8 && SupportRules.Cooldown(ArmySupport.Phase) == 20, "phase uses eight seconds duration and twenty seconds cooldown");
        var phase = new SupportTimers();
        Check(phase.TryCast(ArmySupport.Phase, 0, 1, new[] { "guard" }) && phase.Active(ArmySupport.Phase, "guard", 8 * one - 1, out _)
            && !phase.Active(ArmySupport.Phase, "outsider", one, out _), "phase affects only the deployed recipients captured at cast time");
        Check(!phase.Active(ArmySupport.Phase, "guard", 8 * one, out _) && !phase.TryCast(ArmySupport.Phase, 8 * one, 1, new[] { "guard" })
            && phase.TryCast(ArmySupport.Phase, 20 * one, 1, new[] { "guard" }), "phase expires without allowing repeated clicks to bypass cooldown");
        Check(SupportRules.GhostRequired(true, false) && SupportRules.GhostRequired(false, true)
            && SupportRules.GhostRequired(true, true) && !SupportRules.GhostRequired(false, false), "phase expiry cannot restore collision while death recovery still requires ghosting");
        Check(SupportRules.HealPercent(1) == 12m && SupportRules.HealFlat(1) == 20 * one,
            "level-one heal provides 12 percent plus 20 health");
        Check(SupportRules.HealPercent(20) > SupportRules.HealPercent(10) && SupportRules.HealFlat(20) > SupportRules.HealFlat(10),
            "leveling increases both percentage and flat healing");
        Check(SupportRules.HealPercent(int.MaxValue) == 35m && SupportRules.HealFlat(int.MaxValue) > 0
            && SupportRules.HealFlat(-100) == 20 * one, "invalid and extreme levels remain finite and safe");
        Check(SupportRules.ScaleDamage(100 * one, true, false, 1, 1) == 125 * one,
            "level-one fury increases a 100-health hit to 125");
        Check(SupportRules.ScaleDamage(100 * one, false, true, 1, 1) == 80 * one,
            "level-one ward reduces a 100-health hit to 80");
        Check(SupportRules.ScaleDamage(100 * one, false, false, 100, 100) == 100 * one
            && SupportRules.ScaleDamage(0, true, true, 10, 10) == 0, "unbuffed and zero damage remain unchanged");
        Check(SupportRules.ScaleDamage(long.MaxValue, true, false, 1000, 1) == long.MaxValue,
            "extreme damage saturates without overflow or negative healing");
        Check(SupportRules.WardPercent(1000) < 100m && SupportRules.FuryPercent(1000) == 50m,
            "level growth cannot turn ward into immunity or unbounded fury");
        var timers = new SupportTimers();
        Check(!timers.TryCast(ArmySupport.Fury, 0, 10, Array.Empty<string>()) && timers.CooldownLeft(ArmySupport.Fury, 0) == 0,
            "empty army cannot consume a cooldown");
        var members = new List<string> { "captain", "archer", "archer" };
        Check(timers.TryCast(ArmySupport.Fury, 0, 10, members), "ready support casts on existing deployed recipients");
        members.Add("newcomer"); members.Clear();
        Check(timers.Active(ArmySupport.Fury, "archer", one, out var castLevel) && castLevel == 10
            && !timers.Active(ArmySupport.Fury, "newcomer", one, out _), "cast snapshots preserve recipients and casting level");
        Check(!timers.TryCast(ArmySupport.Fury, one, 100, new[] { "archer" })
            && timers.CooldownLeft(ArmySupport.Fury, one) == 34 * one, "repeated clicks cannot stack or refresh a running skill");
        Check(timers.TryCast(ArmySupport.Ward, one, 1, new[] { "archer" })
            && timers.Active(ArmySupport.Fury, "archer", one, out _) && timers.Active(ArmySupport.Ward, "archer", one, out _),
            "different support effects can coexist with independent cooldowns");
        Check(timers.Active(ArmySupport.Fury, "archer", 20 * one - 1, out _)
            && !timers.Active(ArmySupport.Fury, "archer", 20 * one, out _)
            && timers.CooldownLeft(ArmySupport.Fury, 20 * one) == 15 * one,
            "buff expires exactly at its duration without clearing remaining cooldown");
        Check(timers.TryCast(ArmySupport.Fury, 35 * one, 11, new[] { "archer" }), "skill becomes available exactly at cooldown end");
        Check(SupportRules.Regenerate(1000 * one, one, 1) == 15 * one
            && SupportRules.Regenerate(1000 * one, 50 * one, 1) == 15 * one,
            "renewal scales with max health and cannot burst-heal an entire stalled interval");
        var renewal = new SupportTimers();
        renewal.TryCast(ArmySupport.Renewal, 10 * one, 20, new[] { "a" });
        Check(renewal.ActiveElapsed(ArmySupport.Renewal, "a", 10 * one + one / 4, one, out _) == one / 4,
            "renewal does not heal time before the actual cast");
        Check(renewal.ActiveElapsed(ArmySupport.Renewal, "a", 20 * one + one / 4, one / 2, out _) == one / 4
            && renewal.ActiveElapsed(ArmySupport.Renewal, "a", 21 * one, one / 2, out _) == 0,
            "renewal counts only the active part of an expiration-crossing tick");
        timers.Clear();
        Check(!timers.Active(ArmySupport.Fury, "archer", 36 * one, out _) && timers.DurationLeft(ArmySupport.Ward, 0) == 0,
            "session cleanup drops transient support effects");
        Console.WriteLine($"{count} support policy checks passed. Native effects and UI require game acceptance.");
    }
}
