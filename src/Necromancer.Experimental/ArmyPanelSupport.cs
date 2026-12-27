using UnityEngine;
using UnityEngine.UI;

namespace Necromancer.Experimental;

internal sealed partial class NativeArmyPanel
{
    private void BuildSupport(RectTransform panel)
    {
        var support = Rect("SupportSkills", panel, 776, 0, 530, 546);
        support.gameObject.AddComponent<Image>().color = new Color(.035f, .055f, .075f, .97f);
        Label(Rect("SupportTitle", support, 16, 10, 498, 36), "军团辅助", 25);
        Label(Rect("SupportHint", support, 16, 52, 498, 66), "点击施放 · 25 米内出场成员 · 冷却制\n治疗继续使用法书，数值随角色等级提升\n保护恢复中的亡灵不接受临时增益", 17);
        _supportLabel = Label(Rect("SupportState", support, 16, 126, 498, 186), "正在等待离线国度", 18);
        Button(Rect("Fury", support, 16, 320, 498, 44), "军团狂热 · 增伤 20 秒 / 冷却 35 秒",
            () => _command(new(ArmyController.CommandKind.Fury, "")));
        Button(Rect("Ward", support, 16, 372, 498, 44), "白骨庇护 · 减伤 20 秒 / 冷却 40 秒",
            () => _command(new(ArmyController.CommandKind.Ward, "")));
        Button(Rect("Renewal", support, 16, 424, 498, 44), "灵魂滋养 · 回血 10 秒 / 冷却 30 秒",
            () => _command(new(ArmyController.CommandKind.Renewal, "")));
        Button(Rect("March", support, 16, 476, 498, 44), "亡者行军 · 跟随加速 20 秒 / 冷却 30 秒",
            () => _command(new(ArmyController.CommandKind.March, "")));
    }
}
