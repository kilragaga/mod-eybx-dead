using Necromancer.Experimental;

internal static class LedgerTests
{
    internal static void Run()
    {
        var count = 0;
        void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine("PASS " + name); count++; }
        var initial = new ArmyDocument { CharacterId = "character-a", RealmId = "realm-a" };
        var ledger = new ArmyLedger(initial);
        var first = ledger.Add(new() { NpcGuid = 101, BaseName = "螃蟹" });
        var second = ledger.Add(new() { NpcGuid = 101, BaseName = "螃蟹" });
        var elite = ledger.Add(new() { NpcGuid = 202, BaseName = "精英盾兵" });
        Check(SoldierNames.Display(first) == "螃蟹 1" && SoldierNames.Display(second) == "螃蟹 2" && elite.Serial == 1, "default names use unit type plus monotonically increasing serial");
        ledger.Rename(first.Id, "小蟹王");
        Check(SoldierNames.Display(ledger.Members[first.Id], "新译名") == "小蟹王", "custom name survives localization changes");
        ledger.Rename(first.Id, "");
        Check(SoldierNames.Display(ledger.Members[first.Id], "螃蟹") == "螃蟹 1", "empty rename restores default identity");
        ledger.Members.Remove(second.Id);
        Check(ledger.Add(new() { NpcGuid = 101, BaseName = "螃蟹" }).Serial == 3, "removing a soldier does not renumber or reuse serials");
        Check(SoldierNames.Backspace("甲😀") == "甲" && SoldierNames.Backspace("甲e\u0301") == "甲", "backspace preserves Unicode grapheme boundaries");
        Check(SoldierNames.Clean("  名\n字\t  ") == "名字" && SoldierNames.Clean(new string('甲', 33)).Length == 32, "rename length and control-character handling");
        Check(!first.Captain && first.Attack == AttackMode.Active, "new recruits default to ordinary active soldiers, not captains");
        ledger.Members[first.Id] = ledger.Members[first.Id] with { Captain = true, Attack = AttackMode.Passive, Order = SoldierOrder.Rally, RallyX = 12345 };
        var roleRoundtrip = new ArmyLedger(ledger.Snapshot()).Members[first.Id];
        Check(roleRoundtrip.Captain && roleRoundtrip.Attack == AttackMode.Passive && roleRoundtrip.Order == SoldierOrder.Rally && roleRoundtrip.RallyX == 12345,
            "captain role, attack mode and rally order survive roster snapshots");
        var offsets = Enumerable.Range(0, 100).Select(ArmyPolicy.RallyOffset).ToArray();
        Check(offsets.Distinct().Count() == 100 && offsets.All(p => double.IsFinite(p.X) && double.IsFinite(p.Z)), "rally formation supplies distinct finite slots without a fixed army cap");
        var follow = Enumerable.Range(0, 250).Select(ArmyPolicy.FollowOffset).ToArray();
        Check(follow.Distinct().Count() == 250 && follow.All(p => p.X * p.X + p.Z * p.Z >= 12.24), "follow slots remain distinct and leave the player's immediate space clear");
        ledger.Members[first.Id] = ledger.Members[first.Id] with { Stowed = true, StoredHealthRatio = 16384, Recovering = true };
        var stowed = new ArmyLedger(ledger.Snapshot()).Members[first.Id];
        Check(stowed.Stowed && stowed.StoredHealthRatio == 16384 && stowed.Recovering && stowed.Captain
            && stowed.Attack == AttackMode.Passive && stowed.Serial == first.Serial, "stowing retains identity, injury, recovery, captain role and stance");
        var releaseLedger = new ArmyLedger(ledger.Snapshot());
        releaseLedger.Members[first.Id] = stowed with { Stowed = false };
        Check(releaseLedger.Members[first.Id].StoredHealthRatio == 16384 && releaseLedger.Members.Count == ledger.Members.Count,
            "deployment retains stored injury and does not create another persistent member");
        var snapshot = ledger.Snapshot();
        ledger.Members.Remove(first.Id);
        Check(snapshot.Members.Any(m => m.Id == first.Id), "queued disk snapshots do not share mutable member collections");
        var directory = Path.Combine(Path.GetTempPath(), "necromancer-ledger-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var errors = new List<string>();
            var store = new ArmySaveStore(directory, errors.Add);
            store.Save(snapshot); store.Flush();
            var loaded = new ArmyLedger(store.Load("character-a", "realm-a"));
            Check(loaded.Members.Count == snapshot.Members.Count && loaded.Members.ContainsKey(first.Id), "army identities survive save and reload");
            Check(loaded.Members[first.Id].Stowed && loaded.Members[first.Id].StoredHealthRatio == 16384,
                "stowed state and injured health ratio survive atomic disk save and reload");
            Check(store.Load("character-a", "realm-b").Members.Count == 0 && store.Load("character-b", "realm-a").Members.Count == 0, "characters and realms remain isolated");
            loaded.Rename(first.Id, "持久化名字");
            store.Save(loaded.Snapshot()); store.Flush();
            Check(new ArmyLedger(store.Load("character-a", "realm-a")).Members[first.Id].CustomName == "持久化名字", "renamed soldier roundtrips through atomic disk save");
            var primary = Directory.GetFiles(directory, "*.json").Single();
            File.WriteAllText(primary, "{broken");
            var recovered = store.Load("character-a", "realm-a");
            Check(recovered.Members.Count == snapshot.Members.Count, "corrupt primary recovers last good backup");
            var backupBefore = File.ReadAllText(primary + ".bak");
            store.Save(recovered); store.Flush();
            Check(File.ReadAllText(primary + ".bak") == backupBefore, "saving after recovery preserves good backup");
            var removed = new ArmyLedger(recovered); removed.Members.Remove(first.Id);
            store.Save(removed.Snapshot()); store.Flush();
            Check(!new ArmyLedger(store.Load("character-a", "realm-a")).Members.ContainsKey(first.Id), "explicit removal stays removed after reload");
            File.WriteAllText(primary, "{broken"); File.WriteAllText(primary + ".bak", "{broken");
            bool blocked = false; try { store.Load("character-a", "realm-a"); } catch (InvalidDataException) { blocked = true; }
            Check(blocked && File.ReadAllText(primary) == "{broken", "two corrupt saves block loading without wiping data");
            Check(errors.Count == 1 && errors[0].Contains("recovered"), "only backup recovery emits a store warning in successful tests");
        }
        finally { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
        bool rejectsDuplicate = false;
        try { _ = new ArmyLedger(initial with { Members = new() { first, first } }); } catch (InvalidDataException) { rejectsDuplicate = true; }
        Check(rejectsDuplicate, "duplicate persistent identifiers are rejected");
        bool rejectsRatio = false;
        try { _ = new ArmyLedger(initial with { Members = new() { first with { StoredHealthRatio = 65537 } } }); }
        catch (InvalidDataException) { rejectsRatio = true; }
        Check(rejectsRatio, "out-of-range saved health ratios are rejected");
        Console.WriteLine($"{count} roster/persistence checks passed. Native reconstruction remains a game acceptance test.");
    }
}
