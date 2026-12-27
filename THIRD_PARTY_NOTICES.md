# 第三方来源与致谢

## NRFW / Wicked Unbound

本项目的系统树激活方法、原生死灵符文及治疗宝典的资源调查，参考并改编自 Venompool888 的 NRFW Necromancy 源码。

- 仓库：https://github.com/Venompool888/wicked-unbound （旧名 nrfw-second-crucible-unlock）
- 相关源码：src/Necromancy/NecromancyMod.cs、NecromancyPolicy.cs
- Copyright (c) 2026 Venompool888
- 代码采用 MIT 许可，完整许可见 docs/NRFW-MIT-LICENSE.md。
- 本包不包含该仓库的插件二进制、音乐、游戏资产、Boss 图标或额外玩法模块。

## Native UGUI

原生 Canvas/UI 控件的构造参考 Native UGUI 的示例模式。This mod uses example patterns from Native UGUI by Kalila (KalilaViolette).

- https://github.com/KalilaViolette/NativeUGUI
- Copyright (c) 2026 KalilaViolette
- 按作者许可，在自己的《恶意不息》Mod 中使用示例模式并署名；不分发 Native UGUI 库、修改版库或示例插件。
- 本项目的 NativeArmyPanel 是专用实现，不依赖该库 DLL，不是该库的镜像或重新打包。

## 元数据调查

inspect_metadata.py 的 IL2CPP 数据结构布局参考 Perfare/Il2CppDumper 的 MetadataClass.cs（MIT）。没有打包游戏元数据或游戏程序集。
