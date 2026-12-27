# 0.3 追加目标与实现边界

用户确认：两个原生技能为「亡者复苏」与「亡灵治疗」。另增加濒死撤退恢复和主动处死选中亡灵。

目标交互：使用游戏原生符文槽施放两种技能；独立亡灵面板用于列出生命/恢复状态、添加技能到空槽与处死选中单位。面板不替代原生施法栏。

## 濒死恢复规则

- 仅作用于本地玩家拥有的复活随从；不保护普通敌人和玩家。
- 致命伤害在生命归零与死亡标记前被限制，目标进入恢复状态。
- 恢复时停止索敌/攻击，向远离交战方向的位置撤离；不靠传送或销毁重建完成撤退。
- 默认在撤退后每秒恢复最大生命的 2%，达到 80% 后归队；这些数值作为初始可调参数，不是用户已经指定的平衡值。
- 亡灵治疗可以帮助恢复中的单位。
- 主动「处死」绕过恢复保护，以明确移除用户选中的一只单位；不自动替换/处死任何旧单位。
- 地形必杀、脚本直接销毁、场景卸载等路径须单独调查，不能将普通伤害拦截宣称为所有场景永久不死。

## 已确认接口与关键发现

- 原生 RuneData.Actions、HeroComponent.SetRune、WeaponComponent.SetRune、RunesAPI.GetRune 存在。
- 存在 HealMinionsActionData 及其原生动画/治疗入口；真实资源 Guid、图标、名称和动作绑定仍须运行时查证，不编造 ID。
- Frame.FindAssetGuidsByType<T> 和 FindAsset<T> 可用于一次性查找真实符文资源。
- 原生 DamageResolverSystem.ApplyDamage 直接写健康组件内存，不经过 HealthComponent.SetAmount。只 Hook SetAmount 不足以防止致命伤。
- 原生 ApplyOneHpRuleIfRelevant(Frame, HealthComponent*, ref Damage, ref DamageResponse) 是候选致命伤过滤位置，必须验证调用顺序及效果。
- HealthComponent 在生成代理中是非 blittable 的 ValueType 包装；不能将 Get<T> 返回的副本当成原组件直接写入。

## 交付状态

本文件记录新增需求与调查事实，不表示功能已完成。0.2 是 F6 复活试验版；两个可装备符文、恢复 AI、管理界面必须分别编译和游戏实测后标记完成。

## 图形化 Mod 管理

本机已有 D:\mods\Vortex\Vortex.exe（2.7.1.0）。Vortex 是 Nexus 的图形化管理器；《恶意不息》社区支持扩展来源：https://www.nexusmods.com/site/mods/2840 。暂未查证游戏提供官方管理器。

后续安装包采用 Mods/ 下仅含自有 DLL 的布局，不打包游戏资产/生成代理程序集/Loader/存档。首次部署前先把手动安装的同名 DLL 纳入备份清单，避免 Vortex 与手动副本重复加载。
