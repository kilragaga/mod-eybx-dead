using System.Collections.Concurrent;
using System.Reflection;
using HarmonyLib;
using Il2CppPhoton.Deterministic;
using Il2CppQuantum;
using UnityEngine;

namespace Necromancer.Experimental;

internal sealed class ArmyController : IDisposable
{
    private static ArmyController? _current;
    private readonly ResurrectionMod _mod;
    private readonly NativeSkills _skills;
    private readonly Dictionary<EntityRef, Soldier> _soldiers = new();
    private readonly ConcurrentQueue<EntityRef> _executions = new();
    private int _install;
    private NativeArmyPanel? _panel;
    private bool _uiError;
    private Row[] _rows = Array.Empty<Row>();
    private long _lastSnapshot;
    private long _lastRecovery;
    private IntPtr _game;
    private const long One = 65536;
    private sealed class Soldier
    {
        internal bool Recovering;
        internal bool ReachedSafety;
        internal FPVector3 Origin;
        internal FPVector3 Destination;
        internal FP OldTeleportDistance;
    }
    internal sealed record Row(EntityRef Entity, string Health, bool Recovering);

    internal ArmyController(ResurrectionMod mod, HarmonyLib.Harmony patches)
    {
        _mod = mod;
        _skills = new NativeSkills(mod);
        _current = this;
        Bind(typeof(Frame.FrameEvents), "RaisedMinionSpawned", nameof(Spawned), false);
        Bind(typeof(DamageResolverSystem), "ApplyDamage", nameof(BeforeDamage), true);
        Bind(typeof(RaisedMinionSystem), "Update", nameof(AfterMinionUpdate), false);
        Bind(typeof(AiUtils), "IsValidTarget", nameof(ValidTarget), true);
        Bind(typeof(RaisedMinionSystem), "IsTargetStillValid", nameof(RaisedTarget), false);
        Bind(typeof(RaisedMinionSystem), "TryFindNearbyEnemy", nameof(FindEnemy), true);
        foreach (var name in new[] { "Execute", "CanRaiseNearby" })
        {
            var method = AccessTools.DeclaredMethod(typeof(RaiseMinionActionData), name, new[] { typeof(Frame), typeof(EntityRef) })
                ?? throw new MissingMethodException(name);
            patches.Patch(method, prefix: Callback(nameof(OpenLimit)), finalizer: Callback(nameof(CloseLimit)));
        }
        var spawn = AccessTools.DeclaredMethod(typeof(RaiseMinionActionData), "SpawnMinion")
            ?? throw new MissingMethodException("SpawnMinion");
        patches.Patch(spawn, prefix: Callback(nameof(OriginalNpc)), finalizer: Callback(nameof(RestoreNpc)));

        void Bind(Type type, string method, string callback, bool prefix)
        {
            var target = AccessTools.DeclaredMethod(type, method) ?? throw new MissingMethodException(type.FullName, method);
            patches.Patch(target, prefix: prefix ? Callback(callback) : null, postfix: prefix ? null : Callback(callback));
        }
    }

    private static HarmonyMethod Callback(string name) => new(typeof(ArmyController).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));
    private static FP Raw(long value) => FP.FromRaw(value);

    internal void ReadInput()
    {
        if (_uiError) return;
        try
        {
            if (_panel == null)
            {
                _panel = new NativeArmyPanel(() => Interlocked.Exchange(ref _install, 1), entity => _executions.Enqueue(entity));
                _mod.Note("NATIVE UGUI army panel created and shown automatically.");
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.F7)) _panel.Toggle();
            _panel.ReadPointer();
            _panel.Refresh(_skills.Status, Volatile.Read(ref _rows));
        }
        catch (Exception error)
        {
            _uiError = true;
            _mod.Note("Native UGUI failed at " + NativeArmyPanel.CreationStage + ": " + error);
        }
    }

    internal void Reset()
    {
        _soldiers.Clear();
        _skills.Reset();
        _rows = Array.Empty<Row>();
        _game = IntPtr.Zero;
        _lastRecovery = _lastSnapshot = 0;
        Interlocked.Exchange(ref _install, 0);
        while (_executions.TryDequeue(out _)) { }
    }

    internal void Tick(Frame frame)
    {
        if (!TryOwner(frame, out var owner)) return;
        if (_game != frame.Game.Pointer)
        {
            Reset();
            _game = frame.Game.Pointer;
        }
        if (Interlocked.Exchange(ref _install, 0) != 0) _skills.Install(frame, owner);
        while (_executions.TryDequeue(out var entity))
        {
            if (!Owned(frame, entity)) continue;
            // Explicit player request: despawn this exact versioned entity, without death loot.
            frame.Events.DespawnMinion(entity);
            frame.Destroy(entity);
            _soldiers.Remove(entity);
            _mod.Note($"Player execution request removed owned minion {entity}.");
        }
        var time = frame.TimeSinceStart.RawValue;
        if (time - _lastSnapshot < One / 2) return;
        _lastSnapshot = time;
        // The event may precede ownership attachment, and a world reset clears the cache.
        // Reconcile only this component set twice a second, rather than relying on one event.
        foreach (var pair in frame.GetComponentIterator<RaisedMinionComponent>())
            if (Owned(frame, pair.Entity) && _soldiers.TryAdd(pair.Entity, new Soldier()))
                _mod.Note($"Army roster registered owned minion {pair.Entity}.");
        var rows = new List<Row>();
        foreach (var entity in _soldiers.Keys.ToArray())
        {
            if (!Owned(frame, entity)) { _soldiers.Remove(entity); continue; }
            if (NativeHealth.TryRead(frame, entity, out var health, out var maximum))
                rows.Add(new Row(entity, $"{health / (double)One:0}/{maximum / (double)One:0}", _soldiers[entity].Recovering));
            else rows.Add(new Row(entity, "读取中", _soldiers[entity].Recovering));
        }
        Volatile.Write(ref _rows, rows.ToArray());
    }

    private static bool TryOwner(Frame frame, out EntityRef owner)
    {
        owner = default;
        var game = frame.Game;
        if (game == null || !game.IsOffline || frame.ActivePlayerCount != 1) return false;
        var players = game.GetLocalPlayers();
        if (players == null || players.Count != 1) return false;
        owner = frame.GetPlayerHero(players[0]);
        return frame.Exists(owner);
    }

    private static unsafe bool Owned(Frame frame, EntityRef entity)
        => ComponentAccess.TryRaisedMinionComponent(frame, entity, out var minion)
        && NativeSkills.Local(frame, minion->Owner);

    private static void Spawned(Frame.FrameEvents __instance, EntityRef __0)
    {
        var army = _current;
        if (army == null || !Owned(__instance._f, __0)) return;
        army._soldiers.TryAdd(__0, new Soldier());
    }

    private static void BeforeDamage(Frame __0, ref Damage __1, ref DamageResponse __2)
    {
        var army = _current;
        var entity = __1.HitEntity;
        if (army == null || !__0.IsVerified || !Owned(__0, entity) || !NativeHealth.TryRead(__0, entity, out var health, out _)) return;
        if (__2.AmountTaken.RawValue < health - One) return;
        // ApplyDamage was confirmed to write HP directly. Clamp the final response before that write.
        __2.AmountTaken = Raw(Math.Max(0, health - One));
        if (!army._soldiers.TryGetValue(entity, out var soldier))
            army._soldiers[entity] = soldier = new Soldier();
        if (soldier.Recovering) return;
        soldier.Recovering = true;
        if (__0.TryGet<RaisedMinionComponent>(entity, out var raised)) soldier.OldTeleportDistance = raised.MaxDistanceBeforeTeleport;
        if (__0.TryGet<TransformComponent>(entity, out var transform)) soldier.Origin = transform.Position;
        soldier.Destination = default;
        army._mod.Note($"Owned minion {entity} entered retreat/recovery; lethal HP subtraction clamped.");
    }

    private static bool ValidTarget(EntityRef __1, ref bool __result)
    {
        if (_current?._soldiers.TryGetValue(__1, out var soldier) == true && soldier.Recovering)
        { __result = false; return false; }
        return true;
    }

    private static void RaisedTarget(EntityRef __1, ref bool __result)
    {
        if (_current?._soldiers.TryGetValue(__1, out var soldier) == true && soldier.Recovering) __result = false;
    }

    private static bool FindEnemy(EntityRef __1, ref EntityRef __4, ref bool __result)
    {
        if (_current?._soldiers.TryGetValue(__1, out var soldier) == true && soldier.Recovering)
        { __4 = default; __result = false; return false; }
        return true;
    }

    private static unsafe void AfterMinionUpdate(RaisedMinionSystem __instance, Frame __0)
    {
        var army = _current;
        if (army == null || !__0.IsVerified || !TryOwner(__0, out var owner)) return;
        var now = __0.TimeSinceStart.RawValue;
        var elapsed = now - army._lastRecovery;
        if (elapsed < One / 4) return;
        army._lastRecovery = now;
        foreach (var pair in army._soldiers.ToArray())
        {
            var entity = pair.Key;
            var state = pair.Value;
            if (!state.Recovering || !Owned(__0, entity)) continue;
            if (!NativeHealth.TryRead(__0, entity, out var health, out var maximum)
                || !ComponentAccess.TryRaisedMinionComponent(__0, entity, out var raised)
                || !ComponentAccess.TryMovementComponent(__0, entity, out var movement)
                || !__0.TryGet<TransformComponent>(entity, out var transform)) continue;
            if ((decimal)health / maximum >= 0.8m)
            {
                state.Recovering = false;
                state.ReachedSafety = false;
                raised->MaxDistanceBeforeTeleport = state.OldTeleportDistance;
                army._mod.Note($"Minion {entity} recovered and may rejoin combat.");
                continue;
            }
            if (state.Destination.Equals(default(FPVector3)))
            {
                var threat = __0.Get<TransformComponent>(owner).Position;
                if (ComponentAccess.TryAiControllerComponent(__0, entity, out var ai0)
                    && ai0->HasAttackTarget(__0, out var enemy) && __0.TryGet<TransformComponent>(enemy, out var enemyTransform))
                    threat = enemyTransform.Position;
                var direction = transform.Position - threat;
                direction.Y = Raw(0);
                if (direction.SqrMagnitude.RawValue < One / 100) direction = new FPVector3(Raw(One), Raw(0), Raw(0));
                state.Destination = transform.Position + direction.Normalized * Raw(12 * One);
                state.OldTeleportDistance = raised->MaxDistanceBeforeTeleport;
                raised->MaxDistanceBeforeTeleport = Raw(1000 * One);
            }
            if (ComponentAccess.TryAiControllerComponent(__0, entity, out var ai)) ai->UnsetAttackTarget(__0);
            if (ComponentAccess.TryActionComponent(__0, entity, out var action)) action->AbortAll(__0);
            __instance.MoveTowardPosition(__0, entity, movement, state.Destination, transform.Position, raised);
            if ((transform.Position - state.Origin).SqrMagnitude.RawValue >= 36 * One) state.ReachedSafety = true;
            if (state.ReachedSafety)
            {
                // Invoke native Heal on the current component; no generic wrapper copy/writeback.
                var seconds = Math.Min(elapsed, One);
                var amount = (long)((decimal)maximum * seconds / One / 50);
                NativeHealth.Restore(__0, entity, amount);
            }
        }
    }

    private static void OpenLimit(RaiseMinionActionData __instance, Frame __0, EntityRef __1, MethodBase __originalMethod, out NativeSkills.LimitState __state)
    {
        if (__originalMethod.Name == "Execute") CorpseTracking.PrepareNative(__instance, __0, __1);
        __state = _current?._skills.OpenCountCheck(__instance, __0, __1) ?? default;
    }

    private static Exception? CloseLimit(RaiseMinionActionData __instance, NativeSkills.LimitState __state, Exception? __exception)
    {
        if (__state.Changed) __instance.MaxActiveMinions = __state.Original;
        return __exception;
    }

    private static void OriginalNpc(RaiseMinionActionData __instance, Frame __0, EntityRef __1, out bool? __state)
    {
        __state = null;
        if (_current?._skills.OwnRaise(__instance) != true || !NativeSkills.Local(__0, __1)) return;
        __state = __instance.UseCorpseNpcType;
        __instance.UseCorpseNpcType = true;
    }
    private static Exception? RestoreNpc(RaiseMinionActionData __instance, bool? __state, Exception? __exception)
    {
        if (__state.HasValue) __instance.UseCorpseNpcType = __state.Value;
        return __exception;
    }

    public void Dispose()
    {
        Reset();
        _panel?.Dispose();
        _current = null;
    }
}
