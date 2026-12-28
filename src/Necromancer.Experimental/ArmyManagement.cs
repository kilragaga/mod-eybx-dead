using System.Collections.Concurrent;
using HarmonyLib;
using Il2CppPhoton.Deterministic;
using Il2CppQuantum;
using MelonLoader.Utils;
using UnityEngine;

namespace Necromancer.Experimental;

internal sealed partial class ArmyController
{
    internal enum CommandKind { Rename, Follow, Hold, Rest, Execute, Rally, FollowAll, CycleAttack, ToggleCaptain, ToggleStow, StowAll, DeployAll, Fury, Ward, Renewal, March, Phase, CreateSquad, RenameSquad, DeleteSquad, ToggleSquadMember, ActivateSquad }
    private SquadRecord[] _squadRows = Array.Empty<SquadRecord>();
    internal sealed record Command(CommandKind Kind, string MemberId, string Text = "", Vector3? Target = null);
    private readonly ConcurrentQueue<Command> _commands = new();
    private readonly UnitNameCatalog _names = new();
    private readonly ArmySaveStore _store = new(Path.Combine(MelonEnvironment.UserDataDirectory, "Necromancer", "Armies"),
        text => MelonLoader.MelonLogger.Msg(text));
    private ArmyLedger? _ledger;
    private string _profile = "";
    private string _blockedProfile = "";
    private string _persistenceStatus = "军团存档：等待角色与国度";
    private EntityRef _lastOwner;
    private long _restoreAfter;
    private string? _restoringId;
    private EntityRef _restoreEntity;
    private readonly RestoreAttempts _restores = new();
    private RaiseMinionActionData? _restoreAction;
    private bool _dirty, _reconcileExisting, _captureRestoreSpawn;
    private readonly HashSet<EntityRef> _freshSpawns = new();
    private readonly Dictionary<EntityRef, long> _threats = new();
    internal static volatile bool TextEntryActive;
    internal static volatile bool TargetingActive;
    internal static volatile bool PanelActive;
    internal static volatile bool UiInputBlocked;
    internal static long InputResumeAt;
    private static bool _inputGateObserved;

    private void InstallManagement(HarmonyLib.Harmony patches)
    {
        var move = AccessTools.DeclaredMethod(typeof(RaisedMinionSystem), "MoveTowardPosition")
            ?? throw new MissingMethodException("RaisedMinionSystem.MoveTowardPosition");
        patches.Patch(move, prefix: Callback(nameof(ManageDestination)), finalizer: Callback(nameof(RestoreMovement)));
        InstallSupport(patches);
        // Native Poll calls UpdateRInputQuantumInput directly at RVA 0x926C8FA.
        // UpdateQuantumInput is only an 8-byte forwarding wrapper and is bypassed.
        var poll = AccessTools.DeclaredMethod(typeof(Il2CppMoon.Forsaken.QuantumLocalInputSource), "UpdateRInputQuantumInput", new[] { typeof(Frame) })
            ?? throw new MissingMethodException("QuantumLocalInputSource.UpdateRInputQuantumInput(Frame)");
        patches.Patch(poll, prefix: Callback(nameof(EditingInput)));
        _mod.Note("Panel input gate installed on native Poll -> UpdateRInputQuantumInput(Frame).");
    }
    private static bool EditingInput(Il2CppMoon.Forsaken.QuantumLocalInputSource __instance, Frame __0)
    {
        var blocked = (PanelActive || UiInputBlocked || TextEntryActive || TargetingActive
            || Environment.TickCount64 <= Interlocked.Read(ref InputResumeAt))
            && __0.Game != null && __0.Game.IsOffline;
        if (_inputGateObserved != blocked)
        {
            _inputGateObserved = blocked;
            _current?._mod.Note("Native gameplay input gate: " + (blocked ? "BLOCKED" : "RESUMED"));
        }
        if (!blocked) return true;
        // Verified native Clear zeros the entire 0x110-byte command buffer.
        __instance.Clear();
        return false;
    }
    private static void ManageDestination(Frame __0, EntityRef __1, ref FPVector3 __3, out MoveScope __state)
    {
        SupportMovement(__0, __1, out __state);
        var army = _current;
        if (army != null && army._soldiers.TryGetValue(__1, out var state) && army.Holding(state) && !state.Recovering)
            __3 = state.HoldPosition;
    }
    private bool Holding(Soldier state) => _ledger?.Members.TryGetValue(state.MemberId, out var member) == true
        && member.Order != SoldierOrder.Follow;
    private AttackMode Mode(Soldier state) => _ledger?.Members.TryGetValue(state.MemberId, out var member) == true ? member.Attack : AttackMode.Active;
    private bool Passive(Soldier state) => state.Recovering || state.Phased || state.Marching || Mode(state) == AttackMode.Passive;
    private bool AllowsTarget(Frame frame, Soldier state, EntityRef target) => !Passive(state)
        && (Mode(state) == AttackMode.Active || _threats.TryGetValue(target, out var until) && until >= frame.TimeSinceStart.RawValue);
    private void RecordThreat(Frame frame, Damage damage, DamageResponse response)
    {
        if (!frame.IsVerified || response.AmountTaken.RawValue <= 0 || frame.Game == null || !frame.Game.IsOffline
            || (!NativeSkills.Local(frame, damage.HitEntity) && !Owned(frame, damage.HitEntity))) return;
        if (damage.Proxy.TryGetProxyOfType(ProxyTypeFlags.Enemy, out var source) && frame.Exists(source) && !Owned(frame, source))
        {
            _threats[source] = frame.TimeSinceStart.RawValue + 10 * One;
            if (Owned(frame, damage.HitEntity))
            {
                if (!_soldiers.TryGetValue(damage.HitEntity, out var victim)) _soldiers[damage.HitEntity] = victim = new Soldier();
                victim.LastThreat = source;
            }
        }
    }
    internal static bool IsCaptain(Frame frame, EntityRef entity)
        => _current is { } army && frame.IsVerified && Owned(frame, entity)
            && army._soldiers.TryGetValue(entity, out var state) && army._ledger?.Members.TryGetValue(state.MemberId, out var member) == true && member.Captain;
    internal static bool IsOwnedMinion(Frame frame, EntityRef entity) => frame.IsVerified && Owned(frame, entity);
    private void SaveRecovery(Soldier state, bool recovering)
    {
        if (_ledger == null || !_ledger.Members.TryGetValue(state.MemberId, out var member)) return;
        _ledger.Members[state.MemberId] = member with { Recovering = recovering };
        SaveRoster();
    }
    private void SaveRoster() { _dirty = true; }
    private void PersistDirty() { if (_dirty && _ledger != null) { _store.Save(_ledger.Snapshot()); _dirty = false; } }
    private void ResetManagement()
    {
        PersistDirty();
        _support.Clear();
        _supportNotice = "作用于施放时 25 米内已出场的亡灵；同类不叠加";
        Volatile.Write(ref _supportView, "进入离线国度后可施放军团辅助");
        Notice("等待离线角色与国度");
        Volatile.Write(ref _feedback, "等待离线角色与国度");
        _ledger = null;
        Volatile.Write(ref _squadRows, Array.Empty<SquadRecord>());
        _profile = _blockedProfile = "";
        _lastOwner = default;
        _restoringId = null;
        _restoreEntity = default;
        _restores.Clear();
        _restoreAction = null;
        _restoreAfter = 0;
        _freshSpawns.Clear(); _threats.Clear();
        _persistenceStatus = "军团存档：等待角色与国度";
        while (_commands.TryDequeue(out _)) { }
    }

    private bool BindProfile(Frame frame, EntityRef owner)
    {
        if (!RuntimeCharacterDataAPI.TryGetCharacterRef(frame, owner, out var character)) return false;
        var references = frame.GetSharedVerifiedData().CrossReferences;
        if (!character.IsValid || character.Index < 0 || character.Index >= references.Characters.Count) return false;
        var characterId = references.Characters[character.Index].LocalSaveId.AsGuid.ToString("N");
        var account = SavesAPI.TryGetLocalPlayerAccountReference(frame);
        if (account.IsDefault) return false;
        var realmId = SavesAPI.TryGetCurrentLocalRealmIdFromAccountId(frame, account).ToString("N");
        if (characterId == new string('0', 32) || realmId == new string('0', 32)) return false;
        var key = characterId + ":" + realmId;
        if (key == _blockedProfile) return false;
        if (_profile == key && _ledger != null) return true;
        PersistDirty();
        _ledger = null;
        _support.Clear();
        _profile = "";
        _soldiers.Clear();
        Volatile.Write(ref _rows, Array.Empty<Row>());
        Volatile.Write(ref _squadRows, Array.Empty<SquadRecord>());
        Volatile.Write(ref _feedback, "正在读取当前角色与国度的军团");
        while (_commands.TryDequeue(out _)) { }
        try
        {
            var ledger = new ArmyLedger(_store.Load(characterId, realmId));
            _soldiers.Clear();
            _ledger = ledger;
            _profile = key;
            _dirty = false;
            Notice("已读取军团，正在核对出场成员");
            _reconcileExisting = true;
            _freshSpawns.Clear();
            _restoringId = null;
            _restores.Clear();
            _restoreAfter = frame.TimeSinceStart.RawValue + 2 * One;
            _mod.Note($"Army profile loaded: {ledger.Members.Count} saved members; existing minions reconciled before any reconstruction.");
            _persistenceStatus = "军团存档：已关联当前角色与国度";
            return true;
        }
        catch (Exception error)
        {
            _blockedProfile = key;
            Volatile.Write(ref _feedback, "读取失败：原军团文件保留，请检查日志");
            _persistenceStatus = "军团存档读取失败：原文件已保留，详见日志";
            _mod.Note("Army profile load blocked: " + error);
            return false;
        }
    }

    private unsafe void TickRoster(Frame frame, EntityRef owner)
    {
        if (!frame.IsVerified || !BindProfile(frame, owner) || _ledger == null) return;
        var now = frame.TimeSinceStart.RawValue;
        if (now - _lastSnapshot < One / 2 && _commands.IsEmpty) return;
        _lastSnapshot = now;
        if (_ledger.RefreshDefaultNames(_names.Get)) SaveRoster();
        bool ownerChanged = _lastOwner.Raw != 0 && _lastOwner.Raw != owner.Raw;
        foreach (var pair in _soldiers.ToArray())
        {
            if (ownerChanged && ComponentAccess.TryRaisedMinionComponent(frame, pair.Key, out var minion)
                && minion->Owner.Raw == _lastOwner.Raw)
            {
                // Only rebind versioned entities already recorded as ours in this world.
                minion->Owner = owner;
            }
            if (!Owned(frame, pair.Key)) _soldiers.Remove(pair.Key); // Keep its persistent member record.
        }
        if (ownerChanged) _restoreAfter = now + 2 * One;
        _lastOwner = owner;
        foreach (var pair in frame.GetComponentIterator<RaisedMinionComponent>())
        {
            if (!Owned(frame, pair.Entity)) continue;
            if (_soldiers.TryGetValue(pair.Entity, out var registered) && registered.MemberId.Length != 0) continue;
            Register(frame, pair.Entity);
        }
        _reconcileExisting = false;
        // Finish a previously saved recall if the game exited between durable save and despawn.
        foreach (var pair in _soldiers.ToArray())
            if (_ledger.Members.TryGetValue(pair.Value.MemberId, out var stored) && stored.Stowed && Owned(frame, pair.Key))
            { frame.Events.DespawnMinion(pair.Key); frame.Destroy(pair.Key); _soldiers.Remove(pair.Key); }
        foreach (var stale in _threats.Where(p => p.Value < now).Select(p => p.Key).ToArray()) _threats.Remove(stale);
        var bindings = _soldiers.Where(p => p.Value.MemberId.Length != 0).ToDictionary(p => p.Value.MemberId, p => p.Key);
        if (_restoringId != null && bindings.ContainsKey(_restoringId))
        {
            _mod.Note("Army member reconstructed: " + _restoringId);
            _restores.Remove(_restoringId);
            _restoringId = null;
            _restoreEntity = default;
        }
        // A failed/uncertain native generation is never retried blindly in the same session.
        if (_restoringId != null && now > _restoreAfter + 3 * One)
        {
            if (_restores.Fail(_restoringId, RestoreIssue.Uncertain, now))
                _mod.Note("Army reconstruction not confirmed; member retained, no blind retry: " + _restoringId);
            _restoringId = null;
            _restoreEntity = default;
        }
        ProcessCommands(frame);
        if (_restoringId == null && now >= _restoreAfter && NativeHealth.TryRead(frame, owner, out var hp, out _) && hp > 0
            && ComponentAccess.TryHeroComponent(frame, owner, out var hero) && !hero->IsRespawning)
        {
            var bound = _soldiers.Values.Select(s => s.MemberId).ToHashSet();
            var missing = _ledger.Members.Values.FirstOrDefault(m => !m.Stowed && !bound.Contains(m.Id) && _restores.Ready(m.Id, now));
            if (missing != null) RestoreMember(frame, owner, missing);
        }
        if (!frame.TryGet<TransformComponent>(owner, out var ownerPose)) return;
        var ownerPosition = ownerPose.Position;
        var rows = new List<Row>();
        bindings = _soldiers.Where(p => p.Value.MemberId.Length != 0).ToDictionary(p => p.Value.MemberId, p => p.Key);
        foreach (var member in _ledger.Members.Values.OrderBy(m => m.NpcGuid).ThenBy(m => m.Serial))
        {
            var entity = bindings.GetValueOrDefault(member.Id);
            var state = _soldiers.GetValueOrDefault(entity);
            var name = SoldierNames.Display(member, _names.Get(member.NpcGuid, member.BaseName));
            if (state == null || !Owned(frame, entity) || !frame.TryGet<TransformComponent>(entity, out var transform))
            {
                rows.Add(new(member.Id, name, "—", member.Stowed ? "已收起" : _restoringId == member.Id ? "放出中" : _restores.Status(member.Id, now), false, default, 0, member.Recovering, member.Attack, member.Captain, member.Stowed, Attention: _restores.Blocked(member.Id)));
                continue;
            }
            var healthText = NativeHealth.TryRead(frame, entity, out var health, out var maximum)
                ? $"{health / (double)One:0}/{maximum / (double)One:0}" : "读取中";
            var status = state.Recovering ? "撤退恢复" : state.Phased ? "虚化让道" : member.Order == SoldierOrder.Rally ? "集合驻守" : member.Order == SoldierOrder.Hold ? "原地待命" : "跟随";
            var p = transform.Position;
            state.Marching = member.Order == SoldierOrder.Rally && (p - state.HoldPosition).SqrMagnitude.RawValue > 4 * One;
            rows.Add(new(member.Id, name, healthText, status, true,
                new Vector3(p.X.AsFloat, p.Y.AsFloat, p.Z.AsFloat), (p - ownerPosition).Magnitude.AsFloat, state.Recovering, member.Attack, member.Captain, Entity: entity, Phased: state.Phased));
        }
        var snapshot = rows.ToArray();
        UpdateFeedback(snapshot);
        Volatile.Write(ref _rows, snapshot);
        Volatile.Write(ref _squadRows, _ledger.Squads.Values.Select(s => s with { Members = s.Members.ToArray() }).ToArray());
        PersistDirty();
        _freshSpawns.RemoveWhere(entity => !frame.Exists(entity));
    }

    private unsafe void Register(Frame frame, EntityRef entity)
    {
        if (_ledger == null || !ComponentAccess.TryRaisedMinionComponent(frame, entity, out var raised)) return;
        var npc = AttachmentAPI.NpcData.TryResolveDataForNpc(frame, entity);
        if (npc == null || npc.Guid.Value == 0) return;
        var hasEquipment = frame.TryGet<HumanoidEnemyComponent>(entity, out var equipment);
        var bound = _soldiers.Values.Select(s => s.MemberId).ToHashSet();
        MemberRecord? member = null;
        if (_restoringId != null && entity.Raw == _restoreEntity.Raw) _ledger.Members.TryGetValue(_restoringId, out member);
        if (member == null && _restoringId != null && !_freshSpawns.Contains(entity)
            && _ledger.Members.TryGetValue(_restoringId, out var pending) && pending.NpcGuid == npc.Guid.Value && !bound.Contains(pending.Id))
            member = pending;
        if (_reconcileExisting && !_freshSpawns.Contains(entity))
            member ??= _ledger.Members.Values.FirstOrDefault(m => !bound.Contains(m.Id) && m.NpcGuid == npc.Guid.Value
                && m.HasEquipment == hasEquipment && (!hasEquipment || m.MainWeapon == equipment.MainWeapon.Id.Value));
        var state = _soldiers.GetValueOrDefault(entity) ?? new Soldier();
        if (member == null)
        {
            var sourceName = string.IsNullOrWhiteSpace(npc.Path) ? npc.CharacterType.ToString() : Path.GetFileNameWithoutExtension(npc.Path.Replace('\\', '/'));
            member = _ledger.Add(new MemberRecord { NpcGuid = npc.Guid.Value,
                BaseName = _names.Get(npc.Guid.Value, sourceName), Recovering = state.Recovering,
                HasEquipment = hasEquipment, MainWeapon = hasEquipment ? equipment.MainWeapon.Id.Value : 0,
                OffHandItem = hasEquipment ? equipment.OffHandItem.Id.Value : 0,
                HasShield = hasEquipment && equipment.HasShield, CanBlock = hasEquipment && equipment.CanBlock });
            SaveRoster();
        }
        state.MemberId = member.Id;
        state.FollowTeleportDistance = raised->MaxDistanceBeforeTeleport;
        state.OldTeleportDistance = raised->MaxDistanceBeforeTeleport;
        state.Recovering = member.Recovering;
        state.RecoveryStarted = frame.TimeSinceStart.RawValue;
        var occupiedSlots = _soldiers.Where(p => p.Key.Raw != entity.Raw).Select(p => p.Value.FormationSlot).ToHashSet();
        state.FormationSlot = 0;
        while (occupiedSlots.Contains(state.FormationSlot)) state.FormationSlot++;
        if (frame.TryGet<TransformComponent>(entity, out var transform)) { state.HoldPosition = transform.Position; state.Origin = transform.Position; }
        state.Destination = default;
        _soldiers[entity] = state;
        _freshSpawns.Remove(entity);
        if (member.Order != SoldierOrder.Follow) raised->MaxDistanceBeforeTeleport = Raw(1000000 * One);
        if (member.Order == SoldierOrder.Rally) state.HoldPosition = new FPVector3(Raw(member.RallyX), Raw(member.RallyY), Raw(member.RallyZ));
        _mod.Note($"Army roster registered owned minion {entity}, member={member.Id}, name={SoldierNames.Display(member)}.");
    }

    private unsafe void RestoreMember(Frame frame, EntityRef owner, MemberRecord member)
    {
        if (_ledger == null) return;
        EntityRef marker = default;
        bool spawnInvoked = false;
        var issue = RestoreIssue.BeforeSpawn;
        _restoringId = member.Id;
        _restoreEntity = default;
        _restoreAfter = frame.TimeSinceStart.RawValue + One;
        try
        {
            var npc = frame.Context.ResourceManager.GetAsset(new AssetGuid { Value = member.NpcGuid })?.TryCast<NpcData>();
            if (npc == null) { issue = RestoreIssue.ResourceLoading; throw new InvalidOperationException("NPC resource not loaded; guid=" + member.NpcGuid); }
            if (!EnemySupport.CanRestore(npc.EnemyType)) { issue = RestoreIssue.Unsupported; throw new InvalidOperationException("Saved NPC type excluded: " + npc.EnemyType + "; guid=" + member.NpcGuid); }
            NpcDataRef reference;
            try { reference = frame.InstanceDataStorage.Lookup(npc); }
            catch (Il2CppInterop.Runtime.Il2CppException error) when (error.Message.Contains("InstanceDataLookupException", StringComparison.Ordinal))
            { reference = frame.InstanceDataStorage.Add(npc); } // Add only after the native lookup proves it is absent.
            if (reference.IsDefault) throw new InvalidOperationException("NPC instance data is not yet registered.");
            var pose = frame.Get<TransformComponent>(owner);
            var position = pose.Position + new FPVector3(Raw(2 * One), Raw(0), Raw(0));
            pose.Position = position;
            marker = frame.Create();
            frame.Set(marker, pose);
            frame.Set(marker, new CorpseMarkerComponent { OriginalNpcData = reference, OriginalTeam = npc.TeamData,
                DeathTime = frame.TimeSinceStart, IsConsumed = false });
            _restoreAction ??= NativeSkills.CreateRaise(frame);
            var instance = new RaiseMinionInstanceData { TargetCorpseEntity = marker, SpawnPosition = position };
            _captureRestoreSpawn = true;
            spawnInvoked = true;
            _restoreAction.SpawnMinion(frame, owner, &instance);
            if (_restoreEntity.IsValid && frame.Exists(_restoreEntity))
                NativeHealth.ApplyRatio(frame, _restoreEntity, member.StoredHealthRatio);
            if (_restoreEntity.IsValid && frame.Exists(_restoreEntity) && member.HasEquipment
                && frame.TryGet<HumanoidEnemyComponent>(_restoreEntity, out var gear))
            {
                gear.MainWeapon = new() { Id = new AssetGuid { Value = member.MainWeapon } };
                gear.OffHandItem = new() { Id = new AssetGuid { Value = member.OffHandItem } };
                gear.HasShield = member.HasShield;
                gear.CanBlock = member.CanBlock;
                gear.WantsToBlock = false;
                frame.Set(_restoreEntity, gear);
            }
        }
        catch (Exception error)
        {
            if (spawnInvoked) issue = RestoreIssue.Uncertain;
            if (_restores.Fail(member.Id, issue, frame.TimeSinceStart.RawValue))
                _mod.Note($"Army restoration deferred: member={member.Id}, npc={member.NpcGuid}, stage={issue}; record retained. {error.GetType().Name}: {error.Message}");
            if (!spawnInvoked) _restoringId = null;
        }
        finally { _captureRestoreSpawn = false; if (marker.IsValid && frame.Exists(marker)) frame.Destroy(marker); }
    }

    private unsafe void ProcessCommands(Frame frame)
    {
        while (_commands.TryDequeue(out var command))
        {
            if (_ledger != null && command.Kind is CommandKind.CreateSquad or CommandKind.RenameSquad or CommandKind.DeleteSquad or CommandKind.ToggleSquadMember or CommandKind.ActivateSquad)
            {
                if (command.Kind == CommandKind.CreateSquad) { _ledger.CreateSquad(); Notice("已新建编队"); }
                else if (command.Kind == CommandKind.RenameSquad) { _ledger.RenameSquad(command.MemberId, command.Text); Notice("编队名称已更新"); }
                else if (command.Kind == CommandKind.DeleteSquad) { _ledger.Squads.Remove(command.MemberId); Notice("编队已删除，成员保留"); }
                else if (command.Kind == CommandKind.ToggleSquadMember) { _ledger.ToggleSquadMember(command.MemberId, command.Text); Notice("编队成员已更新"); }
                else
                {
                    if (_ledger.SquadStowPlan(command.MemberId) is { } plan) ApplyStowPlan(frame, plan);
                    else Notice("空编队无法切换，请先勾选成员");
                    continue;
                }
                SaveRoster();
                continue;
            }
            if (command.Kind is CommandKind.Fury or CommandKind.Ward or CommandKind.Renewal or CommandKind.March or CommandKind.Phase)
            { CastSupport(frame, command.Kind); continue; }
            if (_ledger != null && command.Kind is CommandKind.StowAll or CommandKind.DeployAll)
            {
                SetStowed(frame, _ledger.Members.Values.ToArray(), command.Kind == CommandKind.StowAll);
                continue;
            }
            if (_ledger != null && command.Kind is CommandKind.Rally or CommandKind.FollowAll)
            { GroupOrder(frame, command); continue; }
            if (_ledger == null || !_ledger.Members.TryGetValue(command.MemberId, out var member)) continue;
            var pair = _soldiers.FirstOrDefault(p => p.Value.MemberId == member.Id);
            var entity = pair.Key;
            var state = pair.Value;
            if (command.Kind == CommandKind.ToggleStow)
            { SetStowed(frame, new[] { member }, !member.Stowed); continue; }
            if (command.Kind == CommandKind.Rename)
            { _ledger.Rename(member.Id, command.Text); Notice("成员名字已更新"); SaveRoster(); continue; }
            if (command.Kind == CommandKind.CycleAttack || command.Kind == CommandKind.ToggleCaptain)
            {
                _ledger.Members[member.Id] = command.Kind == CommandKind.CycleAttack
                    ? member with { Attack = (AttackMode)(((int)member.Attack + 1) % 3) }
                    : member with { Captain = !member.Captain };
                if (state != null && Owned(frame, entity))
                {
                    if (ComponentAccess.TryAiControllerComponent(frame, entity, out var target)) target->UnsetAttackTarget(frame);
                    if (ComponentAccess.TryActionComponent(frame, entity, out var running)) running->AbortAll(frame);
                }
                Notice(command.Kind == CommandKind.ToggleCaptain
                    ? (member.Captain ? "已取消队长身份" : "已任命为队长")
                    : "攻击模式：" + ArmyPolicy.AttackLabel(_ledger.Members[member.Id].Attack));
                SaveRoster(); continue;
            }
            if (command.Kind == CommandKind.Execute)
            {
                if (state != null && Owned(frame, entity)) { frame.Events.DespawnMinion(entity); frame.Destroy(entity); _soldiers.Remove(entity); }
                Notice("已永久移除此成员");
                _ledger.RemoveMember(member.Id);
                _restores.Remove(member.Id);
                SaveRoster();
                _mod.Note("Player explicitly removed permanent army member: " + member.Id);
                continue;
            }
            if (state == null || !Owned(frame, entity) || !ComponentAccess.TryRaisedMinionComponent(frame, entity, out var raised))
            { Notice("指令未执行：成员尚未出场"); continue; }
            if (ComponentAccess.TryAiControllerComponent(frame, entity, out var ai)) ai->UnsetAttackTarget(frame);
            if (ComponentAccess.TryActionComponent(frame, entity, out var action)) action->AbortAll(frame);
            if (command.Kind == CommandKind.Rest)
            {
                if (!state.Recovering)
                {
                    state.Recovering = true; state.ReachedSafety = false; state.Destination = default;
                    state.RecoveryStarted = frame.TimeSinceStart.RawValue;
                    if (frame.TryGet<TransformComponent>(entity, out var origin)) state.Origin = origin.Position;
                }
                SaveRecovery(state, true);
                Notice("已命令撤退休整");
            }
            else
            {
                var order = command.Kind == CommandKind.Hold ? SoldierOrder.Hold : SoldierOrder.Follow;
                state.Marching = false;
                if (frame.TryGet<TransformComponent>(entity, out var pose)) state.HoldPosition = pose.Position;
                _ledger.Members[member.Id] = member with { Order = order };
                if (!state.Recovering) raised->MaxDistanceBeforeTeleport = order == SoldierOrder.Hold ? Raw(1000000 * One) : state.FollowTeleportDistance;
                Notice(order == SoldierOrder.Hold ? "已命令原地待命" : "已命令跟随作战");
                SaveRoster();
            }
        }
    }

    private void SetStowed(Frame frame, IEnumerable<MemberRecord> members, bool stowed)
        => ApplyStowPlan(frame, members.ToDictionary(m => m.Id, _ => stowed, StringComparer.Ordinal));

    private void ApplyStowPlan(Frame frame, Dictionary<string, bool> plan)
    {
        if (_ledger == null) return;
        if (plan.Count == 0) { Notice("军团中还没有可收放的成员"); return; }
        var originals = new List<MemberRecord>();
        var bound = _soldiers.Where(p => p.Value.MemberId.Length != 0).ToDictionary(p => p.Value.MemberId, p => p.Key);
        foreach (var entry in plan)
        {
            if (!_ledger.Members.TryGetValue(entry.Key, out var member)) continue;
            var stowed = entry.Value;
            if (member.Stowed == stowed) continue;
            var ratio = member.StoredHealthRatio;
            if (stowed && bound.TryGetValue(member.Id, out var live) && Owned(frame, live))
            {
                if (!NativeHealth.TryRead(frame, live, out var hp, out var max))
                {
                    foreach (var original in originals) _ledger.Members[original.Id] = original;
                    Notice("未切换：成员血量未就绪，已保留原阵容");
                    return;
                }
                ratio = (long)Math.Clamp((decimal)hp * One / max, 0, One);
            }
            originals.Add(member);
            _ledger.Members[member.Id] = member with { Stowed = stowed, StoredHealthRatio = ratio };
        }
        if (originals.Count == 0) { _deploymentPlan = new(plan); return; }
        // Rare explicit command: confirm durable ownership before removing the live entity.
        _store.Save(_ledger.Snapshot()); _store.Flush();
        if (_store.LastError != null)
        {
            foreach (var member in originals) _ledger.Members[member.Id] = member;
            Notice("未切换：军团保存失败，已保留原阵容");
            return;
        }
        _deploymentPlan = new(plan);
        foreach (var member in originals.Where(m => plan[m.Id]))
                if (bound.TryGetValue(member.Id, out var live) && Owned(frame, live))
                { frame.Events.DespawnMinion(live); frame.Destroy(live); _soldiers.Remove(live); }
        // The full roster snapshot is already durable. Deploy uses the existing reconstruction queue.
    }

    private unsafe void GroupOrder(Frame frame, Command command)
    {
        if (_ledger == null) return;
        var target = command.Target;
        if (command.Kind == CommandKind.Rally && (target == null || !float.IsFinite(target.Value.x)
            || !float.IsFinite(target.Value.y) || !float.IsFinite(target.Value.z))) return;
        int slot = 0;
        var bound = _soldiers.Where(p => p.Value.MemberId.Length != 0).ToDictionary(p => p.Value.MemberId, p => p);
        foreach (var member in _ledger.Members.Values.ToArray())
        {
            var order = command.Kind == CommandKind.FollowAll ? SoldierOrder.Follow : SoldierOrder.Rally;
            var offset = ArmyPolicy.RallyOffset(slot++);
            var point = target.GetValueOrDefault();
            var x = (long)Math.Round((point.x + offset.X) * One);
            var y = (long)Math.Round(point.y * One);
            var z = (long)Math.Round((point.z + offset.Z) * One);
            _ledger.Members[member.Id] = member with { Order = order, RallyX = x, RallyY = y, RallyZ = z };
            if (!bound.TryGetValue(member.Id, out var pair) || !Owned(frame, pair.Key)) continue;
            pair.Value.HoldPosition = new FPVector3(Raw(x), Raw(y), Raw(z));
            pair.Value.Marching = order == SoldierOrder.Rally;
            if (ComponentAccess.TryRaisedMinionComponent(frame, pair.Key, out var raised) && !pair.Value.Recovering)
                raised->MaxDistanceBeforeTeleport = order == SoldierOrder.Follow ? pair.Value.FollowTeleportDistance : Raw(1000000 * One);
            if (ComponentAccess.TryAiControllerComponent(frame, pair.Key, out var ai)) ai->UnsetAttackTarget(frame);
            if (ComponentAccess.TryActionComponent(frame, pair.Key, out var action)) action->AbortAll(frame);
        }
        Notice(command.Kind == CommandKind.FollowAll ? "已命令全体跟随" : "已下达集合驻守指令");
        SaveRoster();
    }

    private unsafe FPVector3 NearestThreat(Frame frame, EntityRef entity, Soldier state, FPVector3 position, out bool found)
    {
        var candidates = _threats.Keys.ToHashSet();
        if (state.LastThreat.IsValid) candidates.Add(state.LastThreat);
        if (ComponentAccess.TryAiControllerComponent(frame, entity, out var ai)
            && ai->HasAttackTarget(frame, out var target)) { candidates.Add(target); state.LastThreat = target; }
        var nearest = default(FPVector3); long distance = long.MaxValue;
        found = false;
        foreach (var enemy in candidates)
        {
            if (!frame.Exists(enemy) || Owned(frame, enemy) || !frame.TryGet<TransformComponent>(enemy, out var pose)
                || NativeHealth.TryRead(frame, enemy, out var hp, out _) && hp <= 0) continue;
            var d = (pose.Position - position).SqrMagnitude.RawValue;
            if (d >= distance) continue;
            distance = d; nearest = pose.Position; found = true;
        }
        return nearest;
    }

    private unsafe void SpreadFollower(RaisedMinionSystem system, Frame frame, EntityRef owner, EntityRef entity, Soldier state)
    {
        if (Holding(state) || !frame.TryGet<TransformComponent>(entity, out var pose)
            || !ComponentAccess.TryRaisedMinionComponent(frame, entity, out var raised)
            || !ComponentAccess.TryMovementComponent(frame, entity, out var movement)) return;
        if (ComponentAccess.TryAiControllerComponent(frame, entity, out var ai) && ai->HasAttackTarget(frame, out _)) return;
        var heroPosition = frame.Get<TransformComponent>(owner).Position;
        var offset = ArmyPolicy.FollowOffset(state.FormationSlot);
        var destination = heroPosition + new FPVector3(Raw((long)(offset.X * One)), Raw(0), Raw((long)(offset.Z * One)));
        var distance = (pose.Position - destination).SqrMagnitude.RawValue;
        if (distance < One || (pose.Position - heroPosition).SqrMagnitude.RawValue > 1600 * One) return;
        if (raised->PlayerAvoidanceRadius.RawValue < 3 * One) raised->PlayerAvoidanceRadius = Raw(3 * One);
        system.MoveTowardPosition(frame, entity, movement, destination, pose.Position, raised);
    }
}
