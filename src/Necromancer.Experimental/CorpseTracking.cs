using HarmonyLib;
using Il2CppQuantum;
using Il2CppPhoton.Deterministic;

namespace Necromancer.Experimental;

internal static class CorpseTracking
{
    private sealed record Snapshot(FPVector3 Position, long Time, HumanoidEnemyComponent Equipment, bool HasEquipment,
        NpcDataRef Npc, AssetRefTeamData Team, bool Critter, TransformComponent Transform);
    private static readonly Dictionary<EntityRef, Snapshot> Dead = new();
    private static readonly Dictionary<EntityRef, EntityRef> CorpseByDead = new();
    private static readonly Dictionary<EntityRef, Snapshot> DataByCorpse = new();
    private static readonly Dictionary<EntityRef, EntityRef> Casts = new();
    private static readonly HashSet<EntityRef> AutoBlocked = new();
    private static ResurrectionMod? _mod;
    internal static void Install(ResurrectionMod mod, HarmonyLib.Harmony patches)
    {
        _mod = mod;
        var died = AccessTools.DeclaredMethod(typeof(CorpseMarkerSystem), "OnNpcDied");
        patches.Patch(died, prefix: new HarmonyMethod(typeof(CorpseTracking), nameof(BeforeDeath)), postfix: new HarmonyMethod(typeof(CorpseTracking), nameof(AfterDeath)));
        var spawned = AccessTools.DeclaredMethod(typeof(Frame.FrameEvents), "RaisedMinionSpawned");
        patches.Patch(spawned, postfix: new HarmonyMethod(typeof(CorpseTracking), nameof(Spawned)));
    }
    internal static void Reset() { Dead.Clear(); CorpseByDead.Clear(); DataByCorpse.Clear(); Casts.Clear(); AutoBlocked.Clear(); }
    internal static bool IsAutoBlocked(EntityRef dead) => AutoBlocked.Contains(dead);
    private static void BeforeDeath(Frame __0, EntityRef __1, Damage __2)
    {
        // Prefix failures must not prevent the game's original death callback from running.
        Dead.Remove(__1);
        try { CaptureDeath(__0, __1, __2); }
        catch (Exception error) { _mod?.Note($"Death capture failed for {__1}; native death continues: {error}"); }
    }
    private static void CaptureDeath(Frame __0, EntityRef __1, Damage __2)
    {
        if (!__0.IsVerified || __0.Game == null || !__0.Game.IsOffline
            || __0.Has<RaisedMinionComponent>(__1) || !__0.TryGet<TransformComponent>(__1, out var pose)) return;
        var hasEquipment = __0.TryGet<HumanoidEnemyComponent>(__1, out var equipment);
        var npc = AttachmentAPI.NpcData.TryResolveDataForNpc(__0, __1);
        if (npc == null || !EnemySupport.Supports(npc.EnemyType)) return;
        // This data is already registered by the game's NPC spawn path. Add would insert
        // the same stable ID twice and throw before the native corpse can be generated.
        var npcRef = __0.InstanceDataStorage.Lookup(npc);
        if (npcRef.IsDefault) return;
        var team = __0.TryGet<TeamComponent>(__1, out var actualTeam) ? actualTeam.Data : npc.TeamData;
        Dead[__1] = new Snapshot(pose.Position, __0.TimeSinceStart.RawValue, equipment, hasEquipment, npcRef, team,
            npc.EnemyType == EnemyType.Critters, pose);
        _mod?.Note($"Death captured: entity={__1}, type={npc.EnemyType}, humanoid={hasEquipment}");
        var hasHero = __2.Proxy.TryGetProxyOfType(ProxyTypeFlags.Hero, out var hero);
        var hasMain = __2.Proxy.TryGetMainProxy(out var main);
        var hasTeam = __2.Proxy.TryGetTeamProxy(out var teamProxy);
        var hasEnemy = __2.Proxy.TryGetProxyOfType(ProxyTypeFlags.Enemy, out var enemyProxy);
        var captainKill = hasEnemy && ArmyController.IsCaptain(__0, enemyProxy)
            || hasMain && ArmyController.IsCaptain(__0, main)
            || hasTeam && ArmyController.IsCaptain(__0, teamProxy);
        var minionSource = hasEnemy && ArmyController.IsOwnedMinion(__0, enemyProxy)
            || hasMain && ArmyController.IsOwnedMinion(__0, main)
            || hasTeam && ArmyController.IsOwnedMinion(__0, teamProxy);
        if (minionSource && !captainKill) AutoBlocked.Add(__1);
        var localKill = hasHero && NativeSkills.Local(__0, hero)
            || hasMain && NativeSkills.Local(__0, main)
            || hasTeam && NativeSkills.Local(__0, teamProxy);
        _mod?.Note($"Death credit: dead={__1}, hero={hero}, main={main}, team={teamProxy}, local={localKill}, captain={captainKill}, auto={AutoResurrection.Enabled}.");
        if (captainKill || localKill && !minionSource)
            AutoResurrection.RecordPlayerKill(__0, __1);
    }
    private static void AfterDeath(Frame __0, EntityRef __1)
    {
        try { MatchCorpse(__0, __1); }
        catch (Exception error) { _mod?.Note($"Corpse tracking failed for {__1}; simulation continues: {error}"); }
    }
    private static void MatchCorpse(Frame __0, EntityRef __1)
    {
        if (!Dead.TryGetValue(__1, out var snapshot)) return;
        // Native OnNpcDied deliberately returns early for Critters. Create a separate marker entity
        // using the same verified component data model; never reanimate the destroyed actor itself.
        if (snapshot.Critter)
        {
            var markerEntity = __0.Create();
            __0.Set(markerEntity, snapshot.Transform);
            __0.Set(markerEntity, new CorpseMarkerComponent { OriginalNpcData = snapshot.Npc,
                OriginalTeam = snapshot.Team, DeathTime = FP.FromRaw(snapshot.Time), IsConsumed = false });
            CorpseByDead[__1] = markerEntity;
            DataByCorpse[markerEntity] = snapshot;
            _mod?.Note($"Created critter corpse marker: dead={__1}, marker={markerEntity}");
        }
        foreach (var pair in __0.GetComponentIterator<CorpseMarkerComponent>())
        {
            if (DataByCorpse.ContainsKey(pair.Entity) || !__0.TryGet<CorpseMarkerComponent>(pair.Entity, out var marker)
                || marker.IsConsumed || marker.DeathTime.RawValue != snapshot.Time
                || !__0.TryGet<TransformComponent>(pair.Entity, out var pose)
                || (pose.Position - snapshot.Position).SqrMagnitude.RawValue > 655) continue;
            CorpseByDead[__1] = pair.Entity;
            DataByCorpse[pair.Entity] = snapshot;
            _mod?.Note($"Corpse matched: dead={__1}, corpse={pair.Entity}; original humanoid weapon={(snapshot.HasEquipment ? snapshot.Equipment.MainWeapon.Id.ToString() : "not humanoid")}");
            break;
        }
        foreach (var key in Dead.Where(p => __0.TimeSinceStart.RawValue - p.Value.Time > 40L * 65536).Select(p => p.Key).ToArray())
        { Dead.Remove(key); CorpseByDead.Remove(key); AutoBlocked.Remove(key); }
        foreach (var key in DataByCorpse.Keys.Where(e => !__0.Exists(e)).ToArray()) DataByCorpse.Remove(key);
    }
    internal static EntityRef Resolve(EntityRef dead) => CorpseByDead.TryGetValue(dead, out var corpse) ? corpse : default;
    internal static void Prepare(EntityRef owner, EntityRef corpse) => Casts[owner] = corpse;
    internal static void PrepareNative(RaiseMinionActionData action, Frame frame, EntityRef owner)
    {
        if (NativeSkills.Local(frame, owner) && action.TryFindNearbyCorpse(frame, owner, out var corpse, out _)) Prepare(owner, corpse);
    }
    private static void Spawned(Frame.FrameEvents __instance, EntityRef __0)
    {
        try { RestoreEquipment(__instance._f, __0); }
        catch (Exception error) { _mod?.Note($"Minion equipment restore failed for {__0}; simulation continues: {error}"); }
    }
    private static unsafe void RestoreEquipment(Frame frame, EntityRef entity)
    {
        if (!ComponentAccess.TryRaisedMinionComponent(frame, entity, out var raised) || !Casts.Remove(raised->Owner, out var corpse)
            || !DataByCorpse.TryGetValue(corpse, out var original) || !original.HasEquipment
            || !frame.TryGet<HumanoidEnemyComponent>(entity, out var current)) return;
        var generatedWeapon = current.MainWeapon.Id;
        current.MainWeapon = original.Equipment.MainWeapon;
        current.OffHandItem = original.Equipment.OffHandItem;
        current.HasShield = original.Equipment.HasShield;
        current.CanBlock = original.Equipment.CanBlock;
        current.WantsToBlock = false;
        frame.Set(entity, current);
        _mod?.Note($"Restored humanoid weapon configuration: generated={generatedWeapon}, original={current.MainWeapon.Id}, new minion={entity}. Visual/attack verification pending.");
    }
}
