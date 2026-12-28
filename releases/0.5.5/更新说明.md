# 0.5.5：F7 输入穿透修复

用户实测 0.5.4 面板仍穿透攻击。上版门控状态测试不验证真实游戏调用路径，不能作为输入问题实机解决的证据。

本机构建原生 Poll(Frame) 在 RVA 0x926C8FA 直接调用 UpdateRInputQuantumInput(Frame)（目标 0x9271350），随后复制 m_input 返回。旧钩子 UpdateQuantumInput(Frame) 位于 0x926DAA0，仅为 8 字节转发包装，Poll 绕过它。

本版 prefix 移到真实 UpdateRInputQuantumInput。离线游戏的面板、文字输入、选点及关闭释放间隔期间，调用原生 Clear 清空输入并跳过采集。Clear 位于 0x926CAC0，清空对象 +0x20 起 0x110 字节缓存。没有对大结构体返回的 Poll 新增钩子。Unity 面板输入保留。

日志在转换时显示 Native gameplay input gate: BLOCKED / RESUMED。关闭仍等鼠标释放并留 150 毫秒间隔。军团逻辑和存档格式不变。

待实测：离线国度打开 F7，点击页面并按移动 / 攻击键，角色不应收到新指令；关闭后恢复。已有挥刀动画不强制取消。游戏运行中不热替换。
