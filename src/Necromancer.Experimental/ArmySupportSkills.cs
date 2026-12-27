using HarmonyLib;
using Il2CppPhoton.Deterministic;
using Il2CppQuantum;

namespace Necromancer.Experimental;

internal sealed partial class ArmyController
{
    private readonly SupportTimers _support = new();
    private string _supportView = "进入离线国度后可施放军团辅助";
    private string _supportNotice = "作用于施放时 25 米内已出场的亡灵；同类不叠加";

    private void InstallSupport(HarmonyLib.Harmony patches)
    {
        var healing = AccessTools.DeclaredMethod(typeof(HealMinionsActionData), "ApplyHealingToMinions")
            ?? throw new MissingMethodException("HealMinionsActionData.ApplyHealingToMinions");
        patches.Patch(healing, prefix: Callback(nameof(ScaleHealing)), finalizer: Callback(nameof(RestoreHealing)));
    }

    private static int OwnerLevel(Frame frame, EntityRef owner)
        => frame.Has<LevelComponent>(owner) ? SupportRules.Level(LevelSystem.GetLevel(frame, owner)) : 1;

    private readonly record struct HealingScope(bool Changed, FP Percent, FP Flat);
    private static void ScaleHealing(HealMinionsActionData __instance, Frame __0, EntityRef __1, out HealingScope __state)
    {
        __state = default;
        if (_current is not { } army || !__0.IsVerified || !NativeSkills.Local(__0, __1)
            || !army._skills.OwnHeal(__0, __instance)) return;
        var level = OwnerLevel(__0, __1);
        __state = new(true, __instance.HealPercentage, __instance.FlatHealAmount);
        __instance.HealPercentage = Raw((long)(SupportRules.HealPercent(level) * One));
        __instance.FlatHealAmount = Raw(SupportRules.HealFlat(level));
    }
    private static Exception? RestoreHealing(HealMinionsActionData __instance, HealingScope __state, Exception? __exception)
    {
        if (__state.Changed) { __instance.HealPercentage = __state.Percent; __instance.FlatHealAmount = __state.Flat; }
        return __exception;
    }

    private void CastSupport(Frame frame, CommandKind command)
    {
        if (!TryOwner(frame, out var owner) || !frame.IsVerified || !NativeHealth.TryRead(frame, owner, out var hp, out _) || hp <= 0) return;
        var skill = command switch
        { CommandKind.Fury => ArmySupport.Fury, CommandKind.Ward => ArmySupport.Ward, CommandKind.Renewal => ArmySupport.Renewal,
            CommandKind.Phase => ArmySupport.Phase, _ => ArmySupport.March };
        var now = frame.TimeSinceStart.RawValue;
        if (_support.CooldownLeft(skill, now) > 0)
        { _supportNotice = SupportRules.Name(skill) + "尚在冷却"; return; }
        if (!frame.TryGet<TransformComponent>(owner, out var hero)) return;
        var recipients = _soldiers.Where(p => p.Value.MemberId.Length != 0 && !p.Value.Recovering && Owned(frame, p.Key)
            && frame.TryGet<TransformComponent>(p.Key, out var pose) && (pose.Position - hero.Position).SqrMagnitude.RawValue <= 625 * One
            && NativeHealth.TryRead(frame, p.Key, out var health, out _) && health > 0).Select(p => p.Value.MemberId).ToArray();
        if (!_support.TryCast(skill, now, OwnerLevel(frame, owner), recipients))
        { _supportNotice = "25 米内没有可以接受增益的出场亡灵"; return; }
        if (skill == ArmySupport.Phase) TickPhase(frame);
        _supportNotice = $"{SupportRules.Name(skill)}已施放：{recipients.Length} 只亡灵";
        _mod.Note(_supportNotice);
    }

    private bool SupportActive(Frame frame, EntityRef entity, ArmySupport skill, out int level)
    {
        level = 1;
        return _soldiers.TryGetValue(entity, out var state) && !state.Recovering && Owned(frame, entity)
            && _support.Active(skill, state.MemberId, frame.TimeSinceStart.RawValue, out level);
    }
    private EntityRef DamageSource(Frame frame, Damage damage)
    {
        if (damage.Proxy.TryGetProxyOfType(ProxyTypeFlags.Enemy, out var enemy) && Owned(frame, enemy)) return enemy;
        if (damage.Proxy.TryGetMainProxy(out var main) && Owned(frame, main)) return main;
        if (damage.Proxy.TryGetTeamProxy(out var team) && Owned(frame, team)) return team;
        return default;
    }
    private void SupportDamage(Frame frame, Damage damage, ref DamageResponse response)
    {
        if (!frame.IsVerified || frame.Game == null || !frame.Game.IsOffline || response.AmountTaken.RawValue <= 0
            || response.Type != DamagePayloadResponseType.Taken) return;
        var source = DamageSource(frame, damage);
        var furyLevel = 1;
        bool fury = source.IsValid && SupportActive(frame, source, ArmySupport.Fury, out furyLevel);
        bool ward = SupportActive(frame, damage.HitEntity, ArmySupport.Ward, out var wardLevel);
        response.AmountTaken = Raw(SupportRules.ScaleDamage(response.AmountTaken.RawValue, fury, ward, furyLevel, wardLevel));
    }

    private void TickSupport(Frame frame, long elapsed)
    {
        if (!TryOwner(frame, out var owner) || !frame.IsVerified) return;
        var now = frame.TimeSinceStart.RawValue;
        TickPhase(frame);
        if (NativeHealth.TryRead(frame, owner, out var heroHealth, out _) && heroHealth > 0)
            foreach (var pair in _soldiers)
            {
                if (pair.Value.Recovering || !Owned(frame, pair.Key)) continue;
                var duration = _support.ActiveElapsed(ArmySupport.Renewal, pair.Value.MemberId, now, elapsed, out var castLevel);
                if (duration > 0 && NativeHealth.TryRead(frame, pair.Key, out var hp, out var max) && hp > 0 && hp < max)
                    NativeHealth.Restore(frame, pair.Key, SupportRules.Regenerate(max, duration, castLevel));
            }
        var level = OwnerLevel(frame, owner);
        string Timer(ArmySupport skill)
        {
            var duration = _support.DurationLeft(skill, now);
            var cooldown = _support.CooldownLeft(skill, now);
            return duration > 0 ? $"生效 {(duration + One - 1) / One}s · 冷却 {(cooldown + One - 1) / One}s"
                : cooldown > 0 ? $"冷却 {(cooldown + One - 1) / One}s" : "可施放";
        }
        Volatile.Write(ref _supportView,
            $"角色等级 {level} · 治疗 {SupportRules.HealPercent(level):0.#}% 最大生命 + {SupportRules.HealFlat(level) / One}\n"
            + $"狂热：伤害 +{SupportRules.FuryPercent(level):0.#}% · {Timer(ArmySupport.Fury)}\n"
            + $"庇护：承伤 -{SupportRules.WardPercent(level):0.#}% · {Timer(ArmySupport.Ward)}\n"
            + $"滋养：每秒回血 {SupportRules.RenewalPercent(level):0.##}% · {Timer(ArmySupport.Renewal)}\n"
            + $"行军：跟随速度 +35% · {Timer(ArmySupport.March)}\n"
            + $"虚化：穿过奴仆 / 停战 · {Timer(ArmySupport.Phase)}\n" + _supportNotice);
    }

    private static unsafe void StopPhaseAttacks(Frame frame, EntityRef entity)
    {
        if (ComponentAccess.TryAiControllerComponent(frame, entity, out var ai)) ai->UnsetAttackTarget(frame);
        if (ComponentAccess.TryActionComponent(frame, entity, out var action)) action->AbortAll(frame);
    }
    private void TickPhase(Frame frame)
    {
        foreach (var pair in _soldiers)
        {
            if (!Owned(frame, pair.Key)) continue;
            var state = pair.Value;
            state.Phased = _support.Active(ArmySupport.Phase, state.MemberId, frame.TimeSinceStart.RawValue, out _);
            if (state.Phased) StopPhaseAttacks(frame, pair.Key);
            var ghost = SupportRules.GhostRequired(state.Recovering, state.Phased);
            if (ghost || state.ColliderEnabled != null)
                NativeRecoveryCollision.SetGhost(frame, pair.Key, ref state.ColliderEnabled, ghost);
        }
    }

    private readonly record struct MoveScope(bool Changed, FP Speed);
    private static unsafe void SupportMovement(Frame frame, EntityRef entity, out MoveScope scope)
    {
        scope = default;
        if (_current is not { } army || !frame.IsVerified || !army.SupportActive(frame, entity, ArmySupport.March, out _)
            || !ComponentAccess.TryRaisedMinionComponent(frame, entity, out var raised)) return;
        scope = new(true, raised->FollowSpeed);
        raised->FollowSpeed = Raw((long)Math.Clamp((decimal)raised->FollowSpeed.RawValue * 1.35m, 0, long.MaxValue));
    }
    private static unsafe Exception? RestoreMovement(Frame __0, EntityRef __1, MoveScope __state, Exception? __exception)
    {
        if (__state.Changed && ComponentAccess.TryRaisedMinionComponent(__0, __1, out var raised)) raised->FollowSpeed = __state.Speed;
        return __exception;
    }
}
