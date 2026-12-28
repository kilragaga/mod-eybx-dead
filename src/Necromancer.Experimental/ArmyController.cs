using System.Collections.Concurrent;
using System.Reflection;
using HarmonyLib;
using Il2CppPhoton.Deterministic;
using Il2CppQuantum;
using UnityEngine;

namespace Necromancer.Experimental;

internal sealed partial class ArmyController : IDisposable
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
        internal string MemberId = "";
        internal FP FollowTeleportDistance;
        internal FPVector3 HoldPosition;
        internal bool Marching;
        internal bool Recovering;
        internal bool Phased;
        internal bool ReachedSafety;
        internal FPVector3 Origin;
        internal FPVector3 Destination;
        internal FP OldTeleportDistance;
        internal bool[]? ColliderEnabled;
        internal EntityRef LastThreat;
        internal long RecoveryStarted;
        internal int FormationSlot;
    }
    internal sealed record Row(string MemberId, string Name, string Health, string State,
        bool Present, Vector3 Position, float Distance, bool Recovering, AttackMode Attack, bool Captain, bool Stowed = false, EntityRef Entity = default, bool Phased = false, bool Attention = false);

    internal ArmyController(ResurrectionMod mod, HarmonyLib.Harmony patches)
    {
        _mod = mod;
        _skills = new NativeSkills(mod);
        _current = this;
        InstallManagement(patches);
        NativeEntityViews.Install(patches);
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
                _panel = new NativeArmyPanel(() => Interlocked.Exchange(ref _install, 1), command => _commands.Enqueue(command));
                _mod.Note("Compact army panel ready; F7 opens management / support / squads / settings. Panel captures offline gameplay input.");
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.F7)) _panel.Toggle();
            _names.Refresh(_mod.Note);
            _panel.ReadPointer();
            _panel.Refresh(_skills.Status + "\n" + _persistenceStatus, Volatile.Read(ref _rows), Volatile.Read(ref _supportView), Volatile.Read(ref _squadRows), Volatile.Read(ref _feedback));
        }
        catch (Exception error)
        {
            _uiError = true;
            _panel?.Dispose();
            _panel = null;
            _mod.Note("Native UGUI failed at " + NativeArmyPanel.CreationStage + ": " + error);
        }
    }

    internal void Reset()
    {
        _soldiers.Clear();
        ResetManagement();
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
        _skills.Discover(frame);
        if (Interlocked.Exchange(ref _install, 0) != 0) _skills.Install(frame, owner);
        TickRoster(frame, owner);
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
        if (army == null || !__instance._f.IsVerified) return;
        // Owner may not yet be attached at this event. Reconcile on the next tick.
        if (army._captureRestoreSpawn && army._restoringId != null) army._restoreEntity = __0;
        else army._freshSpawns.Add(__0);
    }

    private static void BeforeDamage(Frame __0, ref Damage __1, ref DamageResponse __2)
    {
        var army = _current;
        var entity = __1.HitEntity;
        if (army != null && __0.IsVerified && __0.Game != null && __0.Game.IsOffline)
        {
            bool Protected(EntityRef source) => army._soldiers.TryGetValue(source, out var state) && (state.Recovering || state.Phased) && Owned(__0, source);
            if (__1.Proxy.TryGetProxyOfType(ProxyTypeFlags.Enemy, out var enemy) && Protected(enemy)
                || __1.Proxy.TryGetMainProxy(out var main) && Protected(main)
                || __1.Proxy.TryGetTeamProxy(out var team) && Protected(team))
            { IgnoreDamage(ref __2); return; }
        }
        if (army != null) army.SupportDamage(__0, __1, ref __2);
        if (army != null) army.RecordThreat(__0, __1, __2);
        if (army == null || !__0.IsVerified || !Owned(__0, entity) || !NativeHealth.TryRead(__0, entity, out var health, out _)) return;
        if (army._soldiers.TryGetValue(entity, out var protectedSoldier) && (protectedSoldier.Recovering || protectedSoldier.Phased))
        {
            IgnoreDamage(ref __2);
            return;
        }
        if (__2.AmountTaken.RawValue <= 0 || __2.AmountTaken.RawValue < health - One) return;
        // ApplyDamage was confirmed to write HP directly. Clamp the final response before that write.
        __2.AmountTaken = Raw(Math.Max(0, health - One));
        if (!army._soldiers.TryGetValue(entity, out var soldier))
            army._soldiers[entity] = soldier = new Soldier();
        if (soldier.Recovering) return;
        soldier.Recovering = true;
        soldier.RecoveryStarted = __0.TimeSinceStart.RawValue;
        if (__0.TryGet<RaisedMinionComponent>(entity, out var raised)) soldier.OldTeleportDistance = raised.MaxDistanceBeforeTeleport;
        if (__0.TryGet<TransformComponent>(entity, out var transform)) soldier.Origin = transform.Position;
        soldier.Destination = default;
        NativeRecoveryCollision.SetGhost(__0, entity, ref soldier.ColliderEnabled, true);
        army.SaveRecovery(soldier, true);
        army._mod.Note($"Owned minion {entity} entered retreat/recovery; lethal HP subtraction clamped.");
    }

    private static void IgnoreDamage(ref DamageResponse response)
    {
        response.Type = DamagePayloadResponseType.Ignored;
        response.AmountTaken = response.PoiseDamageTaken = response.InterruptionTaken = response.StaggerTaken = Raw(0);
    }

    private static bool ValidTarget(EntityRef __2, ref bool __result)
    {
        if (_current?._soldiers.TryGetValue(__2, out var soldier) == true && (soldier.Recovering || soldier.Phased))
        { __result = false; return false; }
        return true;
    }

    private static void RaisedTarget(Frame __0, EntityRef __1, EntityRef __2, ref bool __result)
    {
        if (_current is { } army && army._soldiers.TryGetValue(__1, out var soldier) && !army.AllowsTarget(__0, soldier, __2)) __result = false;
    }

    private static bool FindEnemy(RaisedMinionSystem __instance, Frame __0, EntityRef __1, FPVector3 __2, FP __3, ref EntityRef __4, ref bool __result)
    {
        if (_current is { } army && army._soldiers.TryGetValue(__1, out var soldier))
        {
            if (army.Passive(soldier)) { __4 = default; __result = false; return false; }
            if (army.Mode(soldier) == AttackMode.Retaliate)
            {
                __4 = default;
                var closest = __3.RawValue > 0 ? __3 * __3 : Raw(0);
                foreach (var threat in army._threats)
                {
                    if (threat.Value < __0.TimeSinceStart.RawValue || !__0.Exists(threat.Key)
                        || !__0.TryGet<TransformComponent>(threat.Key, out var pose)) continue;
                    var distance = (pose.Position - __2).SqrMagnitude;
                    if (distance.RawValue <= closest.RawValue && __instance.IsTargetStillValid(__0, __1, threat.Key))
                    { closest = distance; __4 = threat.Key; }
                }
                __result = __4.IsValid;
                return false;
            }
        }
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
        army.TickSupport(__0, Math.Min(elapsed, One));
        foreach (var pair in army._soldiers.ToArray())
        {
            var entity = pair.Key;
            var state = pair.Value;
            if (!Owned(__0, entity)) continue;
            if (!state.Recovering) { army.SpreadFollower(__instance, __0, owner, entity, state); continue; }
            if (!NativeHealth.TryRead(__0, entity, out var health, out var maximum)
                || !ComponentAccess.TryRaisedMinionComponent(__0, entity, out var raised)
                || !ComponentAccess.TryMovementComponent(__0, entity, out var movement)
                || !__0.TryGet<TransformComponent>(entity, out var transform)) continue;
            NativeRecoveryCollision.SetGhost(__0, entity, ref state.ColliderEnabled, true);
            var threat = army.NearestThreat(__0, entity, state, transform.Position, out var danger);
            var safe = !danger || (transform.Position - threat).SqrMagnitude.RawValue >= 100 * One;
            if ((decimal)health / maximum >= 0.8m && safe)
            {
                NativeRecoveryCollision.SetGhost(__0, entity, ref state.ColliderEnabled, state.Phased);
                state.Recovering = false;
                state.ReachedSafety = false;
                raised->MaxDistanceBeforeTeleport = army.Holding(state) ? Raw(1000000 * One) : state.FollowTeleportDistance;
                army.SaveRecovery(state, false);
                army._mod.Note($"Minion {entity} recovered and may rejoin combat.");
                continue;
            }
            if (!safe || state.Destination.Equals(default(FPVector3)))
            {
                var direction = danger ? transform.Position - threat : __0.Get<TransformComponent>(owner).Position - transform.Position;
                direction.Y = Raw(0);
                if (direction.SqrMagnitude.RawValue < One / 100) direction = new FPVector3(Raw(One), Raw(0), Raw(0));
                state.Destination = danger ? transform.Position + direction.Normalized * Raw(12 * One)
                    : __0.Get<TransformComponent>(owner).Position + direction.Normalized * Raw(3 * One);
                state.OldTeleportDistance = raised->MaxDistanceBeforeTeleport;
                raised->MaxDistanceBeforeTeleport = Raw(1000 * One);
            }
            if (ComponentAccess.TryAiControllerComponent(__0, entity, out var ai)) ai->UnsetAttackTarget(__0);
            if (ComponentAccess.TryActionComponent(__0, entity, out var action)) action->AbortAll(__0);
            __instance.MoveTowardPosition(__0, entity, movement, state.Destination, transform.Position, raised);
            state.ReachedSafety = safe && (now - state.RecoveryStarted >= 2 * One);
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

    private static unsafe bool OriginalNpc(RaiseMinionActionData __instance, Frame __0, EntityRef __1, RaiseMinionInstanceData* __2, out bool? __state)
    {
        __state = null;
        if (_current?._skills.OwnRaise(__instance) != true || !NativeSkills.Local(__0, __1)) return true;
        if (__2 == null || !__0.TryGet<CorpseMarkerComponent>(__2->TargetCorpseEntity, out var corpse)) return false;
        var npc = __0.InstanceDataStorage.Get(corpse.OriginalNpcData);
        if (npc == null || !EnemySupport.Supports(npc.EnemyType)) return false;
        __state = __instance.UseCorpseNpcType;
        __instance.UseCorpseNpcType = true;
        return true;
    }
    private static Exception? RestoreNpc(RaiseMinionActionData __instance, bool? __state, Exception? __exception)
    {
        if (__state.HasValue) __instance.UseCorpseNpcType = __state.Value;
        return __exception;
    }

    public void Dispose()
    {
        Reset();
        _store.Flush();
        _panel?.Dispose();
        NativeEntityViews.Clear();
        _current = null;
    }
}
