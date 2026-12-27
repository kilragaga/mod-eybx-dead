# 单体复活试验

先读 ENVIRONMENT_REPORT.md；所有类型和签名以本机生成程序集为准。

## 路线选择

原对象复活路线暂无可逆死亡流程证据。优先试验原生 RaiseMinionActionData.SpawnMinion 路线，它会基于尸体 NpcData 重建，而后交给 RaisedMinionSystem 管理。

不把 MaxActiveMinions 设成一个大数字，不伪造 CountActiveMinions 结果。直接调用已确认没有计数检查的 SpawnMinion 入口；本 Mod 不新增数量阈值或替换旧单位的逻辑。

## 最小流程

1. 游戏版本、metadata、GameAssembly 指纹完全匹配时启用试验模块。
2. 快捷键只提交一次请求，不在 Unity 渲染回调直接改 Quantum 实体。
3. 在 CorpseMarkerSystem.Update(Frame) 后处理请求，使用该次调用的 Frame；不跨帧保存 Frame、组件指针或实体。
4. 验证 Game.IsOffline、唯一活跃玩家及唯一本地玩家，解析本地主人的 hero。
5. 原生 TryFindNearbyCorpse 找尸体，验证未消费、存在且 NpcData 为普通敌人。
6. 用原 NPC 类型，构造局部 RaiseMinionInstanceData，仅调用一次原生 SpawnMinion。
7. 日志仅记录原生调用返回，不将此当作友军/攻击/跟随验收通过。
8. 场景切换清空请求，卸载解除自己的 Harmony hook；失败停止当前请求，不循环创建。

## 关键风险

- 原生 SpawnMinion 在完成所有生成步骤前就会消费尸体；需要预检查，无法承诺异常回滚。
- 该路径重新解析 NPC attachments，可能与死亡前随机装备不同。
- 绕过动画施法入口可能遗漏 action context 的隐含前提；须验证所用局部 instance data 与原函数所有读取一致。
- Quantum 模拟可能重演；试验仅限明确离线，需确认 tick 调用行为。
- 没有 Mod 人为上限不意味着引擎对象池、整型或内存无限。压力测试与优化另行开展。

## 验收

先普通近战：击杀 → 复活 → 原模型/至少一个攻击 → 不打玩家 → 打另一敌人 → 跟随。再第二只、第五只，确认旧单位不被替换。随后才测试盾兵与弓箭手。

使用新建本地测试角色/测试国度；未经用户要求不进入或编辑已有正式角色。初期不做跨场景或存档持久化承诺。
