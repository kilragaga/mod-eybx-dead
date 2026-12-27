# 0.4.6 开发版

用户要求普通、精英、小动物可复活，排除巨型。0.4.6 的支持表为 Normal、Elite、Critters；Giant、Boss、PlotEnemy 暂时跳过。

原生 CorpseMarkerSystem.OnNpcDied 在 EnemyType=Critters 时提前返回。新增逻辑在死亡前读取实际 NpcData、阵营、位置和人形装备配置；小动物死亡后创建独立的 TransformComponent + CorpseMarkerComponent 实体，并关联原死者。使用死亡伤害的 Hero proxy 验证击杀者，补足部分动物不触发 OnEnemyKilled 的路径。

包含 0.4.5 的新尸体实体匹配、人形武器配置恢复和生命包装空值处理。人物、小动物、精英的实际复活/跟随/攻击与装备外观均须实测，不将编译通过当成功能验收。

验证：Release 0 warning / 0 error；112 个直接 Unity/Quantum API 调用检查，无已知无效空壳或指针构造，无未解析引用。已备份旧 DLL 并按用户授权安装启动；用户自行进行游戏测试。

SHA256: 49B36A877E5D1FFFC4FAA18E6A92BBFAD68D6ED158390079A9A73121FFC89E94
