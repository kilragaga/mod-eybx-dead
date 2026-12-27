# 安装与测试 0.4.9

适用：Windows x64，Steam Build 22928553，已安装 MelonLoader 0.7.5。先使用测试角色或备份存档。本仓库不包含 Loader 和游戏文件。

1. 完全退出游戏。
2. 备份 `Mods/Necromancer.Experimental.dll` 旧版和 `MelonLoader/Latest.log`。
3. 将本仓库 `releases/0.4.9/Mods/Necromancer.Experimental.dll` 复制到游戏 `Mods/`，替换同名文件。不要同时保留改名后的旧版 DLL。
4. 校验 SHA256，参考 `releases/0.4.9/SHA256SUMS.txt`。
5. 启动游戏，在日志确认加载 `Necromancer Experimental v0.4.9`。

## 操作

- F7：显示或隐藏军团面板，标题应显示 0.4.9。
- F8：开关自动复活；首次安装默认关闭。开启时绿色文字和深绿底，关闭时灰色文字和灰底。面板按钮也能切换，新版会保存开关状态。
- F6：开发调试用单体复活。
- 面板“领取双技能法书”：领取新副手，在背包装备后使用游戏原生符文施法。不会覆盖原装备。
- 每只亡灵单独占一条记录，每页显示 10 只；分页不限制军团总数。
- “处死”只移除选中的己方亡灵。

## 本轮验收

开启 F8 后，确认日志 `Auto revive switch: ON`。击杀一只新普通敌人，观察是否自动复活、列表出现一条记录、生命值可显示且游戏不闪退。再分别测试精英、小动物、多只连续击杀、武器显示、攻击与跟随。

若失败，保留 `Latest.log` 和游戏 `Player.log`。新版日志依次记录 `Death credit`、`Kill signal`、`Auto revive queued`、`Corpse matched`、`Auto revive invoking native spawn`、`Army roster registered`，可以确定停在哪一步。原生生成调用返回不等于玩法验收通过。

本轮未实现退出后的军团保存。巨型、Boss 和剧情敌人暂不支持。濒死退避与回血仍需实测。不要联机使用。

## 回退

退出游戏，把备份的同名 Mod DLL 放回 `Mods/`。禁用时移走本 Mod 的 DLL 即可；不要删除游戏资产或存档。手动部署和 Vortex 部署应只选择一种，避免加载两份插件。
