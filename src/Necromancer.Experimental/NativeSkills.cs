using HarmonyLib;
using Il2CppQuantum;

namespace Necromancer.Experimental;

internal sealed class NativeSkills
{
    private readonly ResurrectionMod _mod;
    private RuneData? _raise;
    private RuneData? _heal;
    private readonly HashSet<string> _raiseActions = new();
    private bool _scanned;
    private EntityRef _grantedTo;
    private const long ReviveRune = SkillChinese.ReviveRune;
    private const long HealRune = SkillChinese.HealRune;
    private const long HealingTome = 3937520191132810478;
    internal string Status = "进入离线测试国度后检查原生技能资源";
    internal NativeSkills(ResurrectionMod mod) => _mod = mod;

    internal void Reset() { _raise = null; _heal = null; _scanned = false; _grantedTo = default; _raiseActions.Clear(); }

    internal void Discover(Frame frame)
    {
        if (_scanned) return;
        _scanned = true;
        // GUIDs documented by NRFW's same-build investigation; verify their real local types here.
        foreach (var id in new[] { ReviveRune, HealRune })
        {
            var item = frame.Context.ResourceManager.GetAsset(new AssetGuid { Value = id })?.TryCast<HeroRuneData>();
            if (item == null) continue;
            var actions = item.Actions;
            if (actions == null) continue;
            bool raise = false, heal = false;
            foreach (var reference in actions)
            {
                var action = frame.FindAsset<ActionData>(reference.Id);
                if (action == null) continue;
                if (action.TryCast<RaiseMinionActionData>() != null)
                {
                    raise = true;
                    _raiseActions.Add(action.Guid.ToString());
                    // Change the real startup/affordability cost source, including existing books.
                    // No replacement item and no large-struct-return Harmony patch.
                    var entries = new Il2CppSystem.Collections.Generic.List<Il2Cpp.CostEntry>();
                    entries.Add(new Il2Cpp.CostEntry { Mode = Il2Cpp.CostMode.Flat,
                        Amount = Il2CppPhoton.Deterministic.FP.FromRaw(20L * 65536) });
                    action.Cost = new Il2Cpp.MultiHeroActionCostHelper { Costs = new[] {
                        new Il2Cpp.HeroActionCostHelper { Resource = Il2Cpp.ResourceType.Focus, Entries = entries } } };
                    action.AdditionalCost = new Il2Cpp.MultiHeroActionCostHelper {
                        Costs = Array.Empty<Il2Cpp.HeroActionCostHelper>() };
                    _mod.Note("Resurrection rune base focus cost set to 20; native affordability/payment use the same cost data.");
                }
                if (action.TryCast<HealMinionsActionData>() != null) heal = true;
            }
            if (!raise && !heal) continue;
            var native = RunesAPI.GetRune(frame, new AssetRefHeroItemData { Id = item.Guid }).Get(frame);
            if (native == null) continue;
            if (raise && _raise == null) _raise = native;
            if (heal && _heal == null) _heal = native;
            _mod.Note($"Native rune catalog: {item.Path}, Guid={item.Guid}, raise={raise}, heal={heal}");
        }
        Status = _raise != null && _heal != null
            ? "两个原生符文已确认；可以领取装有它们的新法书"
            : "原生动作存在，但未找到完整双符文资源；暂不能添加，详见日志";
        _mod.Note(Status);
    }

    internal unsafe void Install(Frame frame, EntityRef owner)
    {
        Discover(frame);
        if (_raise == null || _heal == null) return;
        if (_grantedTo.Raw == owner.Raw) { Status = "本次已领取法书，请在背包中查找并装备治疗宝典副手"; return; }
        if (!InventoryAPI.GetInventoryEntity(frame, owner).IsValid) { Status = "背包尚未就绪，请进入国度后再点领取"; return; }
        var tomeData = frame.Context.ResourceManager.GetAsset(new AssetGuid { Value = HealingTome })?.TryCast<HeroItemData>();
        if (tomeData == null) { Status = "本地治疗宝典资源不可用，未创建任何物品"; return; }
        var tome = ItemsAPI.Create(frame, tomeData, 1, ItemRarity.Gold, NewInventoryItemSource.Loot);
        if (!tome.IsValid || !ComponentAccess.TryWeaponComponent(frame, tome, out var weapon))
        {
            if (tome.IsValid) frame.Destroy(tome);
            Status = "法书创建失败，未修改背包";
            return;
        }
        var slots = weapon->RuneSlots;
        var free = new List<int>();
        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots.GetPointer(i);
            if (i != Constants.UniqueRuneSlotIndex && slot->Rune.IsDefault && !slot->IsStaticSlot) free.Add(i);
        }
        if (free.Count < 2)
        {
            frame.Destroy(tome);
            Status = "新法书没有两个空符文槽，已取消领取";
            return;
        }
        var references = new[] {
            RunesAPI.GetRune(frame, new AssetRefHeroItemData { Id = new AssetGuid { Value = ReviveRune } }),
            RunesAPI.GetRune(frame, new AssetRefHeroItemData { Id = new AssetGuid { Value = HealRune } })
        };
        for (int i = 0; i < references.Length; i++)
        {
            var slot = slots.GetPointer(free[i]);
            slot->Unlocked = true;
            slot->Rune = references[i];
            if (!RunesAPI.Weapon.HasRune(frame, tome, free[i]))
            {
                frame.Destroy(tome);
                Status = "原生槽验证失败，已取消领取，未修改已有装备";
                return;
            }
        }
        if (!InventoryAPI.DirectlyAddItemToInventoryOrDropAsBag(frame, owner, tome, NewInventoryItemSource.Loot, false))
        {
            frame.Destroy(tome);
            Status = "背包或地面投放失败，已取消领取";
            return;
        }
        _grantedTo = owner;
        RunesAPI.Weapon.ApplyRuneModification(frame, RuneModificationType.ArmamentReload, tome, 0, default, owner);
        Status = "已领取双技能治疗宝典；打开背包，装备此副手，再用原生符文栏施法";
        _mod.Note(Status);
    }

    internal bool OwnRaise(RaiseMinionActionData action) => _raiseActions.Contains(action.Guid.ToString());

    internal bool OwnHeal(Frame frame, HealMinionsActionData action)
    {
        var rune = frame.Context.ResourceManager.GetAsset(new AssetGuid { Value = HealRune })?.TryCast<HeroRuneData>();
        if (rune?.Actions == null || action.Guid.Value == 0) return false;
        foreach (var reference in rune.Actions)
            if (reference.Id.Value == action.Guid.Value) return true;
        return false;
    }

    internal static RaiseMinionActionData CreateRaise(Frame frame)
    {
        var rune = frame.Context.ResourceManager.GetAsset(new AssetGuid { Value = ReviveRune })?.TryCast<HeroRuneData>();
        if (rune?.Actions != null)
            foreach (var reference in rune.Actions)
            {
                var source = frame.FindAsset<ActionData>(reference.Id)?.TryCast<RaiseMinionActionData>();
                if (source != null)
                    return new RaiseMinionActionData { UseCorpseNpcType = true, ApplyTintOverlay = true, TintColor = source.TintColor };
            }
        throw new InvalidOperationException("Native resurrection style unavailable; generation deferred rather than using a different minion appearance.");
    }

    internal static bool Local(Frame frame, EntityRef owner)
    {
        var game = frame.Game;
        if (game == null || !game.IsOffline || frame.ActivePlayerCount != 1) return false;
        var local = game.GetLocalPlayers();
        return local != null && local.Count == 1 && frame.GetPlayerHero(local[0]).Raw == owner.Raw;
    }

    // A moving check threshold avoids introducing a fixed gameplay limit, while keeping the true
    // CountActiveMinions result and original animated Execute pipeline. The original field is restored.
    internal readonly record struct LimitState(bool Changed, int Original);
    internal LimitState OpenCountCheck(RaiseMinionActionData action, Frame frame, EntityRef owner)
    {
        if (!OwnRaise(action) || !Local(frame, owner)) return default;
        var count = action.CountActiveMinions(frame, owner);
        if (count == int.MaxValue) throw new InvalidOperationException("Native Int32 entity count exhausted; engine boundary reached.");
        var original = action.MaxActiveMinions;
        action.MaxActiveMinions = count + 1;
        return new LimitState(true, original);
    }
}
