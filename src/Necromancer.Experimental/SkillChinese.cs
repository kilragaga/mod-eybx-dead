namespace Necromancer.Experimental;

internal static class SkillChinese
{
    internal const long ReviveRune = 565977864064423183;
    internal const long HealRune = 4408421902141782894;
    internal sealed record Text(string Name, string Description);
    internal static bool TryGet(long guid, out Text text)
    {
        text = guid switch
        {
            ReviveRune => new("亡者复苏", "消耗 20 点专注。复活附近的普通敌人或精英，使其成为你的亡灵随从。保留原单位类型并跟随作战，可在军团管理中调整命令、攻击模式或收起。巨型、首领和剧情敌人暂不支持。"),
            HealRune => new("亡灵治疗", "治疗你的亡灵随从。治疗比例与固定治疗量随角色等级提升，当前数值可在军团面板的辅助强化页查看。治疗不会直接取消重伤亡灵的撤离安全判定。"),
            _ => null!
        };
        return text != null;
    }
}
