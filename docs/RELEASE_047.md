# 0.4.7 开发版

用户 21:05 日志确认：CorpseTracking.BeforeDeath 调用 InstanceDataStorageSystem.Add(NpcData)，导致已存在 ID 的 Dictionary 重复键异常，随后自动复活无法匹配尸体。

修复：使用本机生成程序集确认存在的 Lookup(NpcData) -> NpcDataRef，拒绝默认引用，不再重复注册。死亡前后与装备恢复回调增加异常隔离，记录失败并允许原生死亡流程继续。

列表：用已验证的非泛型 Frame.GetPointer 读取 RaisedMinionComponent.Owner；每半秒遍历 RaisedMinionComponent 集合，补登记当前本地玩家的亡灵，弥补生成事件发生时 Owner 尚未就绪或缓存被重置的问题。每个实体独立一条记录，不增加数量限制。

验证：Release 编译 0 警告、0 错误；113 个直接 Unity/Quantum API 检查，无已知无效空壳、指针构造或未解析引用。游戏已退出时备份旧 DLL 和 Latest.log，然后安装 0.4.7 并启动；游戏行为须由用户实测。未将编译和静态检查当成功能验收。

本版仍未实现退出后保存/重建军团；不会恢复此前已经消失的单位。武器外观、自动复活、精英/小动物、退避回血和面板逐条显示仍需实际验收。

DLL SHA256: E8C180908AA1B819AD0D62C7024EA15E420787B9BAB596745FDB3B8EDC9AEBE4

启动日志确认：21:11:51.824 加载 v0.4.7，21:12:00.134 创建原生面板，21:12:21.888 启用尸体及亡灵系统。此时尚无新击杀复活记录，不能确认重复键问题已在实际击杀中消除。
