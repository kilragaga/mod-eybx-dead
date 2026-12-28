# 本机调查与首启验证

日期：2026-12-27。目标为用户本机 Steam 安装；商店发布阶段与文件是否完全未经第三方修改未另行证明。

## 已确认

- 游戏目录：`C:\SteamLibrary\steamapps\common\NoRestForTheWicked`。
- Steam appid：1371980；`steamapps/appmanifest_1371980.acf` 的 buildid 为 **22928553**。
- EXE/UnityPlayer 文件版本：6000.1.15.0；ProductVersion：6000.1.15f1m1 (0)。Loader 实际识别 Unity 6000.1.15f1，游戏版本字符串 1.0。
- 使用 IL2CPP：存在 GameAssembly.dll 和 `NoRestForTheWicked_Data/il2cpp_data/Metadata/global-metadata.dat`；metadata header version 31，Cpp2IL 识别布局为 31.1。
- 元数据读取器验证 35,280 类型、228,654 方法、151 image；类型与方法归属、成员区间及 method token 检查通过。
- 原先无 MelonLoader/BepInEx 目录或代理 DLL。用户批准后已安装官方 MelonLoader **0.7.5 x64**，新增文件逐项校验，见 LOADER_INSTALL_MANIFEST.json。
- 下载包 SHA256：`d9907a43f57b8301e5564273e06c143b2acff10df1dfa3722f07ef7ad628e9fc`，匹配官方 GitHub release API。
- 首启由 Loader 生成 Il2CppAssemblies；Cpp2IL 2022.1.0-pre-release.21，Il2CppInterop 1.6.0-ci.1191，Unity dependencies 6000.1.15。
- 初始没有 .NET SDK。使用微软官方便携 SDK 8.0.428（SHA512 已核对发布元数据），仅放工作区；Mod target net6.0 与 Loader net6 一致。
- 诊断 Mod 0.1.0 已编译，0 warning / 0 error；10:35 日志记录加载成功，Build/hash 检查通过，9 类接口成功解析，mainMenu 场景加载成功。
- 游戏核心 EXE、GameAssembly、UnityPlayer 和两个本地存档目录已备份到工作区 `work/backups/before-loader`。未由本项目编辑正式角色存档。

## 游戏文件指纹

| 文件 | SHA256 |
|---|---|
| NoRestForTheWicked.exe | FE6EC10D47D183C872ED575114EBCA29F6EBD99B47E0AE66C6316A62A6044CF6 |
| GameAssembly.dll | 5B00EE90833B1BE2EA73E01CB83E710E09E86199D12AC769BE3C0E82ADD8B4BB |
| global-metadata.dat | 4C8DFE07E5F5178F8EEFD3D079412EC164EBA5DA798EFD2A2AE03AA37DC79502 |

## 真实接口证据

原始 image `moon.quantum.forsaken.dll`；Loader 生成 `MelonLoader/Il2CppAssemblies/Il2Cppmoon.quantum.forsaken.dll`，托管代理命名空间增加 Il2Cpp 前缀。

| 原生类型/方法 | token / RVA | 已确认事实 |
|---|---|---|
| Quantum.CorpseMarkerSystem.OnNpcDied | 0x60029d9 | 参数含 Frame、deadEntity、Damage、DamageResponse、deathChunkIntegrationId |
| Quantum.RaiseMinionActionData.Execute | 0x6002173 / 0x5A670E0 | 查找尸体后计数，与对象偏移 0x148 的上限比较，达到时返回失败 |
| Quantum.RaiseMinionActionData.TryFindNearbyCorpse | 0x6002175 / 0x5A673C0 | Frame, EntityRef caster, out EntityRef corpseEntity, out FPVector3 position |
| Quantum.RaiseMinionActionData.SpawnMinion | 0x6002176 / 0x5A67800 | Frame, EntityRef caster, RaiseMinionInstanceData*；原生函数内无 CountActiveMinions 调用 |
| Quantum.RaiseMinionActionData.CountActiveMinions | 0x6002177 / 0x5A68280 | Frame, EntityRef owner，返回 Int32 |
| Quantum.RaiseMinionActionData.CanRaiseNearby | 0x6002178 / 0x5A68520 | 同样查尸体并比较数量上限 |
| Quantum.RaisedMinionSystem.Update | 0x60029e2 / 0x5B497F0 | 包含主人目标、附近敌人、编队和移动相关方法 |
| Quantum.TeamData / TeamUtils | 多个方法 | 友好、敌对、友伤与 AreAllies 判定入口存在 |

关键字段：CorpseMarkerComponent 有 OriginalTeam、OriginalNpcData、DeathTime、IsConsumed；RaisedMinionComponent 有 Owner、RaiseTime、IsFollowing、跟随/索敌/避让参数；RaiseMinionActionData 有 UseCorpseNpcType、MaxActiveMinions。

静态原生分析确认 SpawnMinion 在 UseCorpseNpcType 分支读取尸体 OriginalNpcData，再经 AttachmentAPI.ResolveNpcAttachmentsFor 和 SpawningAPI.SpawnEntity 重建 NPC。它并非把原尸体对象重新启用；随机装备/变体的精确保留仍需测试。

## 推测与待验证

0.5.3 本地化接口：已确认展示程序集 HeroItemDataAsset 的 GetName() / GetDescription()、ItemNameMsg、DescriptionData.Description，以及 LocalizedMessage 的 ILocalizedMessage 字符串解析方法。中文覆盖仅针对两个已确认符文资源和其实际消息 Id，不修改全局语言或存档；存在其他显示路径未覆盖的可能，游戏验收待完成。

0.5.2 转储与布局补充：本次 0.5.1 未处理异常的真实堆栈为 ArmyController.TickRoster → Frame.Get<TransformComponent>，传入空实体。确认前序 TryGet<HeroComponent> 使用了包含被生成器截断固定缓冲区的结构：原生 SIZE=3136，生成嵌套 FixedBuffer 只有单字节字段且无 ClassSize，存在越界复制风险。本版删除该调用，以指针同帧读取字段，启动核对允许复制的组件尺寸。ApiAudit 新增递归检测并能拒绝旧 0.5.1 DLL 的具体违规。分析细节见 RELEASE_052.md，尚待游戏运行验收。

0.5.1 辅助接口补充：本机确认 LevelSystem.GetLevel(Frame,EntityRef)；HealMinionsActionData.ApplyHealingToMinions 原生以百分数 0..100 计算最大生命治疗，并叠加 FlatHealAmount；RaisedMinionSystem.MoveTowardPosition 读取 FollowSpeed 构造移动请求。完整签名、RVA 与字段语义证据见 RELEASE_051.md。该版 189 个直接调用目标检查通过，原生效果尚未游戏验收。

2026-12-27 / 0.5.0 补充接口核验：

- 生成程序集 AiUtils.IsValidTarget 的参数名 / 顺序为 `Frame f, EntityRef attacker, EntityRef target`，目标对应 Harmony `__2`，不是 `__1`。
- PhysicsColliderComponent 在管理侧是引用包装，不能使用 Frame.Get / TryGet 泛型复制。其原生值显式 il2cpp_value_box 后可读取 Colliders 句柄，同帧 ResolveList 得到碰撞体列表。
- PhysicsCollider 为可直接读写的值类型，包含 QBoolean Enabled。恢复期间逐项保存 / 关闭 / 还原 Enabled，不缓存列表或组件指针，不改共享资源。
- 原生 MaskColliders(Frame,EntityRef,int)（RVA 0x5C74000）反汇编确认按位写列表元素 Enabled；为避免其整数位宽与强制开启原本关闭项的问题，本版不使用固定掩码，改按实际列表长度记录。
- HealthComponent.SetAmount(Frame,EntityRef,FP) 与现有 Heal 一样通过生成 MethodInfo 与当前未装箱组件指针调用，应用收起前血量比例。以上仅是接口和内存布局证据，游戏内全部攻击、投射物、地形碰撞行为尚待确认。

- 原生 RaisedMinion 系统可能覆盖大部分跟随与战斗需求；存在接口不等于游戏内行为通过。
- 原生生成流程设置专用 team 并建立 owner 数据；是否所有近战/投射物/区域伤害均正确识别盟友，待实测。
- 尸体有效期、生成失败时消费标记、跨场景和主人死亡后的生命周期需单独验证。
- 不保证 Boss、剧情敌人、精英变体或装备精确保留。MVP 先只允许 EnemyType.Normal。
- 未发现常见反作弊文件不能证明无完整性保护；不研究或绕过 DRM/反作弊。
- 复活、跟随、攻击、第二只保留与大规模性能测试尚未通过，MVP 不能标完成。

## 依赖来源

- https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.5
- https://github.com/KalilaViolette/NativeUGUI （生态佐证，不作为本机兼容性证明）
- https://builds.dotnet.microsoft.com/dotnet/release-metadata/8.0/releases.json
- https://raw.githubusercontent.com/Perfare/Il2CppDumper/master/Il2CppDumper/Il2Cpp/MetadataClass.cs （元数据布局参考）

结论：已具备建立和编译本机版本最小工程的条件；加载链路已实际验证。可以进入单体复活试验，仍须与完成版区分。

## 0.5.5 输入链核对

原生 Poll 直接调用 UpdateRInputQuantumInput，绕过 UpdateQuantumInput 包装，详见 RELEASE_055.md。修复后真实键鼠行为仍待验收。
