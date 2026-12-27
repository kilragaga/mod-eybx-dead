using HarmonyLib;
using Il2CppQuantum;

namespace Necromancer.Experimental;

internal static class AutoResurrection
{
    private static volatile bool _enabled;
    internal static bool Enabled => _enabled;
    internal static void SetEnabled(bool value)
    {
        _enabled = value;
        _mod?.Note($"Auto revive switch: {(value ? "ON" : "OFF")}. F8 or panel toggles this setting.");
    }
    internal static void Toggle() => SetEnabled(!Enabled);
    private static readonly Dictionary<EntityRef, long> Pending = new();
    private static readonly Queue<EntityRef> Work = new();
    private static RaiseMinionActionData? _action;
    private static ResurrectionMod? _mod;
    internal static void Install(ResurrectionMod mod, HarmonyLib.Harmony patches)
    {
        _mod = mod;
        var method = AccessTools.DeclaredMethod(typeof(Frame.FrameSignals), "OnEnemyKilled", new[] { typeof(EntityRef), typeof(EntityRef) })
            ?? throw new MissingMethodException("OnEnemyKilled");
        patches.Patch(method, postfix: new HarmonyMethod(typeof(AutoResurrection), nameof(Killed)));
    }
    internal static void Reset() { Pending.Clear(); Work.Clear(); _action = null; }
    private static void Enqueue(Frame frame, EntityRef dead, string source)
    {
        if (!Enabled || !frame.IsVerified || !Pending.TryAdd(dead, frame.TimeSinceStart.RawValue + 131072)) return;
        Work.Enqueue(dead);
        _mod?.Note($"Auto revive queued: dead={dead}, source={source}.");
    }
    internal static void RecordPlayerKill(Frame frame, EntityRef dead)
    {
        Enqueue(frame, dead, "death damage proxy");
    }
    private static void Killed(Frame.FrameSignals __instance, EntityRef __0, EntityRef __1)
    {
        var frame = __instance._f;
        if (!frame.IsVerified || frame.Game == null || !frame.Game.IsOffline) return;
        var local = NativeSkills.Local(frame, __1) || ArmyController.IsCaptain(frame, __1);
        _mod?.Note($"Kill signal: dead={__0}, credited={__1}, local={local}, auto={Enabled}.");
        if (local) Enqueue(frame, __0, "OnEnemyKilled");
    }
    internal static unsafe void Tick(Frame frame)
    {
        if (!frame.IsVerified) return;
        if (!Enabled) { Pending.Clear(); Work.Clear(); return; }
        if (Work.Count == 0) return;
        var local = frame.Game.GetLocalPlayers();
        if (local == null || local.Count != 1) return;
        var owner = frame.GetPlayerHero(local[0]);
        if (!NativeSkills.Local(frame, owner)) return;
        // One pending corpse per frame is a work budget, never a minion count limit.
        var key = Work.Dequeue();
        if (!Pending.TryGetValue(key, out var deadline)) return;
        var candidate = new KeyValuePair<EntityRef, long>(key, deadline);
        if (CorpseTracking.IsAutoBlocked(key)) { Pending.Remove(key); return; }
        var corpseEntity = CorpseTracking.Resolve(candidate.Key);
        if (!corpseEntity.IsValid || !frame.TryGet<CorpseMarkerComponent>(corpseEntity, out var corpse))
        {
            if (frame.TimeSinceStart.RawValue > candidate.Value)
            { Pending.Remove(candidate.Key); _mod?.Note("Auto revive: native corpse marker missing; skipped."); }
            else
            {
                // A missing corpse must not hold every later kill behind this entry.
                Work.Enqueue(candidate.Key);
            }
            return;
        }
        Pending.Remove(candidate.Key);
        if (corpse.IsConsumed || !frame.TryGet<TransformComponent>(corpseEntity, out var transform)) return;
        var npc = frame.InstanceDataStorage.Get(corpse.OriginalNpcData);
        if (npc == null || !EnemySupport.Supports(npc.EnemyType))
        { _mod?.Note("Auto revive: enemy type excluded; Normal, Elite and Critters are enabled."); return; }
        _action ??= NativeSkills.CreateRaise(frame);
        var instance = new RaiseMinionInstanceData { TargetCorpseEntity = corpseEntity, SpawnPosition = transform.Position };
        CorpseTracking.Prepare(owner, corpseEntity);
        try
        {
            _mod?.Note($"Auto revive invoking native spawn: dead={candidate.Key}, corpse={corpseEntity}, owner={owner}, type={npc.EnemyType}.");
            _action.SpawnMinion(frame, owner, &instance);
            _mod?.Note("Auto revive native call returned for player kill " + candidate.Key);
        }
        catch (Exception error) { _mod?.Note("Auto revive failed for one corpse: " + error); }
    }
}
