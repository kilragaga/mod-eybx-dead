# 恶意不息 · 死灵军团 Mod

单机实验项目，当前开发版本 **0.5.6**（尚待游戏验收）。目标是复活原版敌人，保留其模型、装备和攻击方式，成为跟随玩家的亡灵军团，**不设置 Mod 随从数量上限**。

玩家确认 0.4.9 符合其希望的死灵法师玩法、随从能被推开，该版保留为可回退基准。新开发版加入自由命名、逐只攻击模式、队长扩军、集合点、收起 / 放出、军团外置存档、等级治疗、四种军团强化、虚化让道及自定义编队。**0.5.1 发生闪退，0.5.2 已根据转储修正危险的主角组件复制，并改为紧凑分页；游戏验收仍未完成。**

- 本轮可靠性与操作反馈：[docs/RELEASE_056.md](docs/RELEASE_056.md)
- 体验优化路线：[docs/EXPERIENCE_OPTIMIZATION.md](docs/EXPERIENCE_OPTIMIZATION.md)
- 面板输入修复：[docs/RELEASE_055.md](docs/RELEASE_055.md)
- 当前交接与验证记录：[docs/PROGRESS.md](docs/PROGRESS.md)
- 本版编队、名牌、输入和复活调整：[docs/RELEASE_054.md](docs/RELEASE_054.md)
- 法书中文显示：[docs/RELEASE_053.md](docs/RELEASE_053.md)，分页与闪退修复见 [0.5.2](docs/RELEASE_052.md)，辅助技能见 [0.5.1](docs/RELEASE_051.md)，军团管理见 [0.5.0](docs/RELEASE_050.md)
- 安装、快捷键与回退：[INSTALL.md](INSTALL.md)
- 自有 Mod DLL：[releases/0.5.6/Mods/Necromancer.Experimental.dll](releases/0.5.6/Mods/Necromancer.Experimental.dll)
- 历史设计与本机调查在 `docs/`，早期版本限制以最新进度文档为准。

## 环境

当前只针对 Windows x64、Steam Build **22928553**、MelonLoader **0.7.5** 开发。启动时核对 GameAssembly 和 metadata 的 SHA256，文件不匹配时关闭实验模块。仅支持离线单玩家。构建依赖用户自己安装游戏后生成的 `MelonLoader/Il2CppAssemblies`；仓库不包含游戏程序集、游戏资源、Loader、SDK、存档或崩溃转储。

## 构建与检查

需要 .NET 8 SDK（插件目标 net6.0，检查工具目标 net8.0）。

```powershell
./build.ps1 -GameDirectory 'C:\SteamLibrary\steamapps\common\NoRestForTheWicked'
./verify.ps1 -GameDirectory 'C:\SteamLibrary\steamapps\common\NoRestForTheWicked'
```

可通过 `-DotnetPath '完整路径/dotnet.exe'` 使用便携 SDK。构建输出和缓存保存在 `.build/`。测试中的宿主为模拟实现，只验证调度策略；API 检查基于实际本机生成程序集，二者都不能替代游戏实测。

参考来源和第三方许可见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

