# 恶意不息 · 死灵军团 Mod

单机实验项目，当前版本 **0.4.9**。目标是复活原版敌人，保留其模型、装备和攻击方式，成为跟随玩家的亡灵军团，**不设置 Mod 随从数量上限**。

目前已由玩家确认法书领取和手动复活至少一名敌人。自动复活、军团列表、武器显示和濒死恢复仍在修复与游戏验收阶段，不能当作稳定版使用。**退出游戏后保存军团尚未实现。**

- 当前交接与验证记录：[docs/PROGRESS.md](docs/PROGRESS.md)
- 本版修复：[docs/RELEASE_049.md](docs/RELEASE_049.md)
- 安装、快捷键与回退：[INSTALL.md](INSTALL.md)
- 自有 Mod DLL：[releases/0.4.9/Mods/Necromancer.Experimental.dll](releases/0.4.9/Mods/Necromancer.Experimental.dll)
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
