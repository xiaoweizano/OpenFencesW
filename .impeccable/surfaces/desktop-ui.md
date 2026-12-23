# Surface brief: DeskFence 桌面 UI(栅栏/标题条/设置窗口/输入框)

- **Scope**: GDI+ 自绘栅栏窗口、标题条热点窗口、设置对话框、重命名输入框的全部视觉;行为与交互不变。
- **Mode**: Operate(工具:可扫读、一致、真实使用场景优先)。
- **Audience**: 中文 Windows 用户,桌面常驻;当前验收用户单屏 1080p。
- **Job**: 栅栏像"长在桌面上"的原生层,一眼读懂归属与页码;设置不打扰。
- **Constraints**: 用户 pin 材料=壁纸取样模糊(每卡强制);GDI+ 渲染(系统字体 Microsoft YaHei UI;无 web 字体);窗口类型为 WorkerW child + 顶层分层窗口;深浅主题 + 跟随系统。

## Direction contract

- **THESIS:** 栅栏是钉在壁纸上的深色磨砂玻璃,壁纸从玻璃后透出来;拒绝的是"灰半透明色块"的凑合版——玻璃必须真的透东西。
- **OWN-WORLD:** 壁纸取样模糊做底(降采样-放大等效高斯)+ 深色遮罩 rgba(11,15,22,~125 alpha);文字白 #EEF3FA / 浅色主题墨 #16202C;唯一强调色夜蓝(深色 #70CDFF / 浅色 #0078D7)——页码、边光、把手、勾选;标题条 28px、内边距 8、圆角 14,系统字体粗体标题;密度宽松,层次靠遮罩深浅与 1px 边光,不用阴影堆。
- **STORY:** 一眼看懂:玻璃透着壁纸、图标浮在玻璃上、这个面板属于这块桌面;页码在哪、怎么翻、怎么整理,托盘和标题条一处可达。
- **FIRST VIEWPORT:** 桌面即视口:两三块深玻璃面板钉在壁纸上,标题条左侧白色粗体栅栏名、右侧夜蓝 ‹1/2›;四边 1px 夜蓝微光,上缘 1px 白内高光;图标浮在玻璃上,鼠标照常穿透。
- **FORM:** seed:ad0e05755c3ad0b4;掷骰指派(我的共鸣列表第 4 位「深色玻璃 + 强调色」,IMPECCABLE'S PICK 是列表第 1 位「Fluent 亚克力」但未被指派);用户 pin 的壁纸取样模糊为全卡强制材料;降级掷(无挑战者),单卡+常规对照,用户选定墨玻璃。
- **FINISH:** "unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance"
