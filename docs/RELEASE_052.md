# 0.5.2 修复版：紧凑分页与主角组件越界复制

## 本次真实崩溃证据

用户运行 0.5.1 后反馈界面过大、再次闪退。Latest.log 确认 DLL 校验值与 0.5.1 发布包一致；23:20:24 载入军团档，0 个成员。Windows 应用事件在 2026-12-27 23:20:40（本机时间）记录未处理异常 0xe0434352，故障模块显示 KERNELBASE.dll。

已使用本机 MelonLoader 附带的 Microsoft.Diagnostics.Runtime 3.1.10.12801 离线读取 Windows WER 转储；未下载调试器。崩溃线程上实际异常为：

```text
Il2CppInterop.Runtime.Il2CppException:
System.InvalidOperationException: E.00000.000- does not exist
  Quantum.Core.FrameBase.Get<T>(EntityRef)
  Necromancer.Experimental.ArmyController.TickRoster(Frame, EntityRef)
```

普通日志没有此调用栈，不能仅从 KERNELBASE 模块名推断游戏本体或系统故障。此次发生时军团仍为空，尚无复活 / 收放事件。

## 确认的内存风险与修复

- TickRoster 在恢复队列检查中调用 `Frame.TryGet<HeroComponent>`，随后读取主人 Transform。
- 原始元数据中 HeroComponent.SIZE 为 **3136 字节**。原生内联缓冲区包括 AttackedTargets 80、NearbyStreamingLocations 256、UtilityRuneSlots 64 字节；PositionHistory 内的 Positions 2400、Chunks 48 字节。
- 生成代理虽然把 HeroComponent 标成值类型，但其固定缓冲区都变成只有一个字节字段、没有 ClassSize 的结构。仅检查 IsValueType 会漏掉这个问题。Frame.TryGet 会按原生组件大小复制到管理侧更小的栈目标，可能破坏相邻局部量；这与后续 Transform 读取收到空实体的转储堆栈吻合。
- 删除全部 HeroComponent 泛型整块复制，改用非泛型 Has / GetPointer，同步读取当前帧原生 IsRespawning 属性，不保留指针、不复制整块组件。主人 Transform 使用 TryGet，缺失则跳过当前快照。
- 启动时对实际按值复制的五类组件核对 Marshal.SizeOf 与原生 SIZE，不匹配就关闭玩法模块。HeroComponent 专门记录管理 / 原生尺寸供日志核查。
- ApiAudit 递归检查所有被 Frame 泛型复制的值类型内部字段，发现丢失 ClassSize 的固定缓冲区即拒绝。对原 0.5.1 可精确检出 TickRoster 的 HeroComponent 违规，对新版无检出。verify.ps1 固定执行此回归。
- 这些确认并移除了危险调用；未在真实游戏运行后，不声称所有闪退均已消除。

## 新界面

- 从 1306×860 的并排区域改为 **620×650** 单窗口，均为 1920×1080 参考画布单位，随分辨率缩放。
- 顶部三页：**军团管理**（列表、改名、模式、队长、收放、集合）、**辅助强化**（四种辅助、数值、计时）、**设置 / 法书**（存档状态、领取法书、说明）。只显示当前页。
- 默认关闭，只保留小型 F7 入口；按 F7 开关，关闭后不占据大面积画面。自动复活开关保留绿色 / 灰色和 F8。
- 列表每页 6 只，仍不限制军团总数；选择、分页、收放与攻击模式数据不受切换页影响。攻击模式集中在选中成员按钮显示，缩短列表文本。
- 模态改名 / 处死确认限制在窗口内；隐藏页按钮不会接受点击。

## 检查与待验收

- Release 编译 0 警告、0 错误；既有 61 项策略 / 存档检查通过。
- 新 DLL 195 个直接 Unity / IL2CPP 调用目标检查通过；对旧 0.5.1 的新回归检测按预期拒绝。
- 没有启动游戏或进入正式存档；用户仍须确认新界面实际比例、进入国度持续运行和逐项玩法。首先确认日志 `Native component copy sizes checked`，再测试少量单位。
- 本次转储、日志只保留在本地工作目录，不上传转储、游戏程序集或存档。0.4.9 满意基准仍可回退；0.5.1 留作历史和审计回归，不推荐回退到它继续玩。
