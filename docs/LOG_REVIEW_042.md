# 用户 19:27 日志分析与 0.4.2 修复

## 日志已经证明

- 0.4.1 加载成功，安装包并非未安装或版本仍旧。
- build 与游戏文件指纹验证通过。
- 主菜单面板构造在 NativeArmyPanel.Rect 方法内抛出 NotSupportedException: Method unstripping failed。
- 进入离线国度后，SystemSetup 返回的原始树没有 CorpseMarkerSystem、RaisedMinionSystem；补入两者后，日志记录二者均启用。
- active players=0 是首次 verified frame 的读数，此时尚在加载；单独这一行不能证明后续没有本地玩家。
- RemoteAPI 的 Game Not Found 后续仍完成了程序集检查与 Mod 加载，不是本次面板故障的原因。

## 本地代理程序集核验

`UnityEngine.CoreModule.dll` 中：

```
Transform.SetParent(Transform, bool)
  ldstr "Method unstripping failed"
  newobj NotSupportedException
  throw
```

单参数 SetParent(Transform) 与 parent setter 存在真实 IL2CPP 方法调用。RectTransform 的 anchor、pivot、anchoredPosition、sizeDelta setter 也存在真实调用。

0.4.2 使用单参数版本，并显式设置 localPosition、localRotation、localScale，再设置锚点和尺寸。

## 验证

- Release 编译：0 error、0 warning。
- 编译 DLL 对本机生成程序集的直接 Unity API 调用检查：42 个目标，0 裁剪异常空壳，0 未解析引用。
- 游戏内显示与交互：等待用户手动替换 0.4.2 后确认。
- 双技能、濒死撤退恢复、处死与多单位保留：尚未完成验收。

本轮未启动/关闭游戏、未操作鼠标键盘、未替换游戏目录里的 DLL。用户负责手动安装与操作。
