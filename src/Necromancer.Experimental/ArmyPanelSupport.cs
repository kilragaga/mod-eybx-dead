using UnityEngine;
using UnityEngine.UI;

namespace Necromancer.Experimental;

internal sealed partial class NativeArmyPanel
{
    private void BuildSupport(RectTransform panel)
    {
        var support = panel;
        Label(Rect("SupportHint", support, 16, 0, 588, 66), "点击施放 · 25 米内出场成员 · 冷却制\n治疗继续使用法书，数值随角色等级提升\n保护恢复中的亡灵不接受临时增益", 17);
        _supportLabel = Label(Rect("SupportState", support, 16, 76, 588, 170), "正在等待离线国度", 18);
        Button(Rect("Fury", support, 16, 252, 588, 36), "军团狂热 · 增伤 20 秒 / 冷却 35 秒",
            () => _command(new(ArmyController.CommandKind.Fury, "")));
        Button(Rect("Ward", support, 16, 296, 588, 36), "白骨庇护 · 减伤 20 秒 / 冷却 40 秒",
            () => _command(new(ArmyController.CommandKind.Ward, "")));
        Button(Rect("Renewal", support, 16, 340, 588, 36), "灵魂滋养 · 回血 10 秒 / 冷却 30 秒",
            () => _command(new(ArmyController.CommandKind.Renewal, "")));
        Button(Rect("March", support, 16, 384, 588, 36), "亡者行军 · 跟随加速 20 秒 / 冷却 30 秒",
            () => _command(new(ArmyController.CommandKind.March, "")));
        Button(Rect("Phase", support, 16, 428, 588, 36), "虚化让道 · 停战穿行 8 秒 / 冷却 20 秒",
            () => _command(new(ArmyController.CommandKind.Phase, "")));
    }
}
