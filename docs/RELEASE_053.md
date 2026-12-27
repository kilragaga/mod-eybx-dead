# 0.5.3：法书技能中文显示

此前只翻译了军团面板；法书沿用原生符文名称 / 描述，因此仍可能出现英文。这次补充显示层覆盖：

- 复活符文显示为“亡者复苏”，说明复活对象、归属、指令与排除类型。
- 治疗符文显示为“亡灵治疗”，说明治疗随等级成长，并引导在辅助强化页查看当前数值。
- 精确匹配现有复活 / 治疗符文资源 GUID，不按英文关键词替换其他技能，不修改整个游戏的语言设置。
- 兼容现有法书的相同资源引用，无需重领或修改背包 / 原版存档。卸载插件后显示恢复原游戏行为。

接口依据：本机 HeroItemDataAsset.GetName() / GetDescription() 均为返回 string 的实例方法；字段 ItemNameMsg 与 DescriptionData.Description 为 LocalizedMessage。对两种已知符文返回中文显示，并将其真实消息 Id 注册到显示覆盖表。LocalizedMessage 的 ILocalizedMessage GetLocalizedText / GetLocalizedRawText 重载只在消息 Id 已注册时覆盖返回值，其余沿用原逻辑。每 10 秒在 Unity 展示线程检查已加载 HeroRuneDataAsset，不接触 Quantum 模拟指针或持久化数据。

Release 编译 0 警告 / 0 错误；61 项已有策略 / 存档测试通过，199 个直接 Unity / IL2CPP 调用目标检查通过；旧 0.5.1 危险组件复制回归检查仍能拦截。以上不验证真实界面是否还存在其他未覆盖的英文显示路径，须启动后检查法书技能名与说明。

保留 0.5.2 的紧凑分页和主角组件复制修复。此版没有更改复活、治疗数值、伤害、收放或军团存档格式。
