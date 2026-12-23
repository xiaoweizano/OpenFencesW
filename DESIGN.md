---
name: DeskFence
description: 墨玻璃——钉在壁纸上的深色磨砂玻璃栅栏,壁纸从玻璃后真的透出来
world: ink-glass
colors:
  ink-glass-dark: "rgba(11, 15, 22, 125)"
  ink-glass-light: "rgba(248, 250, 253, 105)"
  night-blue-dark: "rgba(112, 205, 255, 235)"
  night-blue-light: "rgba(0, 120, 215, 240)"
  ink-text-dark: "rgba(238, 243, 250, 235)"
  ink-text-light: "rgba(22, 32, 44, 235)"
  secondary-text-dark: "rgba(176, 190, 205, 185)"
  secondary-text-light: "rgba(60, 72, 88, 190)"
  glass-rim-dark: "rgba(112, 205, 255, 210)"
  glass-rim-light: "rgba(0, 120, 215, 190)"
  inner-highlight-dark: "rgba(255, 255, 255, 40)"
  inner-highlight-light: "rgba(255, 255, 255, 180)"
  titlebar-fill-dark: "rgba(13, 18, 26, 150)"
  titlebar-fill-light: "rgba(252, 253, 255, 200)"
  titlebar-border-dark: "rgba(255, 255, 255, 45)"
  titlebar-border-light: "rgba(16, 24, 32, 60)"
  edge-handle-dark: "rgba(112, 205, 255, 150)"
  edge-handle-light: "rgba(0, 120, 215, 150)"
  window-back-dark: "#11161E"
  window-back-light: "#F4F7FB"
  card-back-dark: "#1C242E"
  card-back-light: "#FFFFFF"
  card-border-dark: "rgba(255, 255, 255, 70)"
  card-border-light: "rgba(16, 24, 32, 70)"
  wallpaper-fallback-a: "#1A2340"
  wallpaper-fallback-b: "#0D1220"
typography:
  title:
    fontFamily: "Microsoft YaHei UI"
    fontSize: "9.5pt"
    fontWeight: 700
  body:
    fontFamily: "Microsoft YaHei UI"
    fontSize: "9.5pt"
    fontWeight: 400
  label:
    fontFamily: "Microsoft YaHei UI"
    fontSize: "8pt"
    fontWeight: 400
  pager-symbol:
    fontFamily: "Segoe UI Symbol"
    fontSize: "10pt"
    fontWeight: 400
rounded:
  fence: "14px"
spacing:
  sm: "8px"
  md: "12px"
  lg: "14px"
  titlebar: "28px"
  pager-segment: "30px"
components:
  fence-panel:
    backgroundColor: "{colors.ink-glass-dark}"
    rounded: "{rounded.fence}"
    width: "min 160px"
    height: "min 100px"
  fence-titlebar:
    backgroundColor: "{colors.titlebar-fill-dark}"
    textColor: "{colors.ink-text-dark}"
    typography: "{typography.title}"
    height: "{spacing.titlebar}"
    padding: "4px 12px"
  pager-indicator:
    textColor: "{colors.night-blue-dark}"
    typography: "{typography.title}"
    height: "{spacing.titlebar}"
    width: "90px"
  dialog:
    backgroundColor: "{colors.window-back-dark}"
    textColor: "{colors.ink-text-dark}"
    typography: "{typography.body}"
  dialog-button:
    backgroundColor: "{colors.card-back-dark}"
    textColor: "{colors.ink-text-dark}"
    typography: "{typography.body}"
    height: "30px"
  text-input:
    backgroundColor: "{colors.card-back-dark}"
    textColor: "{colors.ink-text-dark}"
    typography: "{typography.body}"
    height: "26px"
---

# Design System: DeskFence

> **Replacement world(墨玻璃)。** 本文档替换此前"灰半透明色块降级版"视觉世界(FORM 记录 seed:ad0e05755c3ad0b4,用户选定墨玻璃)。全部 token 取自已出货代码(ThemeHelper.cs / WallpaperSample.cs / BackdropWindow.cs / FenceChromeWindow.cs / Packing.cs / SettingsDialog.cs / PromptWindow.cs)与成品截图,非设计意图。与方向契约的分歧以代码为准:标题条实为 28px(契约稿写 34px)、图标内边距实为 8px(契约稿写 14px)、深色强调色实为 #70CDFF(契约稿写 #5CC8FF)、深色遮罩实为 rgba(11,15,22,125)(契约稿写 rgba(13,17,24,~0.55))。

## Overview

**Creative North Star: "墨玻璃(Ink Glass)"**

DeskFence 的栅栏不是悬浮卡片,也不是凑合的半透明色块——它是一块钉在壁纸上的磨砂玻璃。壁纸经过取样模糊,真的从玻璃后透出来;玻璃上是深色遮罩、夜蓝细光和一枚粗体栅栏名。桌面即视口:两三块深玻璃面板钉在壁纸上,图标浮在玻璃上,鼠标照常穿透,一切正常桌面操作不变。

层次从不靠阴影堆:深度来自壁纸模糊与遮罩的叠放、遮罩深浅的差别、以及几条 1px 的光线。唯一的颜色戏剧是夜蓝——它只出现在页码、边光、把手这些"可操作"的细节上,绝不染指正文。

**Key Characteristics:**
- 玻璃必须真的透东西:每块栅栏第一层是壁纸取样模糊,纯色半透明填充是已被替换的降级做法。
- 唯一强调色:夜蓝,深色 #70CDFF / 浅色 #0078D7。
- 系统字体栈,9.5pt 世界:GDI+ 原生渲染,无自定义字体。
- 平台约束(必须保留):栅栏渲染在 WorkerW 夹层(壁纸之上、图标之下);中部鼠标完全穿透(分层窗口 alpha=0),只有标题条与边缘把手携带不透明像素;深浅主题 + 跟随系统(注册表 AppsUseLightTheme)。

## Colors

调色板是一组成对出现的玻璃材料:遮罩给玻璃深度,夜蓝给玻璃"这里可以操作"的信号,文字色保证在玻璃上可读。所有值即 `ThemeHelper.Palette` 的 `Color.FromArgb(a, r, g, b)` 原值,alpha 为 0–255。

### Primary

- **夜蓝·深 Night Blue**(rgba(112, 205, 255, 235)):唯一强调色,深色主题。用于:翻页页码文字、栅栏边光(alpha 210)、边缘把手(alpha 150)。永不用作正文或大面积填充。
- **夜蓝·浅**(rgba(0, 120, 215, 240)):同一强调色的浅色主题形态,接近 Windows 强调蓝,用途相同。

### Neutral

- **墨玻璃·深 Ink Glass**(rgba(11, 15, 22, 125)):栅栏玻璃遮罩(深色主题),叠在壁纸模糊层之上,约 49% 不透明度的近黑墨色。
- **墨玻璃·浅**(rgba(248, 250, 253, 105)):浅色主题遮罩,约 41% 的雾白。
- **墨色文字·深**(rgba(238, 243, 250, 235)):深色主题标题/正文白。
- **墨色文字·浅**(rgba(22, 32, 44, 235)):浅色主题文字墨。
- **次要文字·深**(rgba(176, 190, 205, 185)):深色主题翻页箭头、分组小标题。
- **次要文字·浅**(rgba(60, 72, 88, 190)):浅色主题同角色。
- **标题条·深**(rgba(13, 18, 26, 150)):标题条叠层遮罩,比栅栏本体更实一档。
- **标题条·浅**(rgba(252, 253, 255, 200)):浅色主题标题条。
- **窗底·深 #11161E / 窗底·浅 #F4F7FB**:对话框窗体底色。
- **卡片底·深 #1C242E / 卡片底·浅 #FFFFFF**:对话框内按钮、输入框、卡片底色。
- **卡片边·深**(rgba(255, 255, 255, 70))**/ 卡片边·浅**(rgba(16, 24, 32, 70)):对话框控件 1px 边框。

### Named Rules

**玻璃必须透东西规则。** 任何栅栏面板的第一层都是 1:1 贴上壁纸取样模糊位图(圆角裁剪),再叠遮罩;只画纯色半透明矩形 = 回到被替换的降级世界,禁止。壁纸不可用时的唯一合法替身是 45° 深蓝渐变 rgba(26,35,64)→rgba(13,18,32)(`WallpaperSample.Render` fallback)。

**唯一夜蓝规则。** 全系统只有一个强调色;页码、边光、把手、勾选从它取色(各自带不同 alpha),新增可交互提示先复用夜蓝,再考虑新增色。

### 光线色(细节层)

- **边光·深**(rgba(112, 205, 255, 210))**/ 边光·浅**(rgba(0, 120, 215, 190)):栅栏四边 1.6px 描边(GDI+ Pen 1.6f)。
- **内高光·深**(rgba(255, 255, 255, 40))**/ 内高光·浅**(rgba(255, 255, 255, 180)):上缘 1px 白内高光,内缩 1px、圆角 13px 的描边路径。
- **标题条分隔·深**(rgba(255, 255, 255, 45))**/ 标题条分隔·浅**(rgba(16, 24, 32, 60)):标题条底边 1px 分隔线,两端各留 6px 不画满。
- **把手**(强调色 alpha 150):四角 L 形角标与边缘短线,见 Components。

## Typography

**标题/正文/标签字体:** Microsoft YaHei UI,GDI+ 系统栈,无 web 字体、无自定义字体——这是平台约束(原生 P/Invoke + GDI+ 自绘),不是选择。字符气质来自字重(标题 bold)与位置,不来自字体本身。

**翻页箭头字体:** Segoe UI Symbol(10pt,regular),全系统唯一允许的第二字体,仅用于 ‹ › 两个字符。

### Hierarchy

- **Title**(Microsoft YaHei UI 9.5pt bold):栅栏名,标题条内 12px 左缩进、4px 上缩进;翻页页码同款但用夜蓝。
- **Body**(Microsoft YaHei UI 9.5pt regular):对话框窗体字体(WinForms `Font`),按钮/输入框/单选/复选继承。
- **Label**(Microsoft YaHei UI 8pt regular):对话框分组小标题("主题"、"快照"),次要文字色。
- **Pager Symbol**(Segoe UI Symbol 10pt regular):‹ › 翻页箭头,次要文字色。

文本渲染统一 `TextRenderingHint.AntiAliasGridFit`;缩放统一 `SmoothingMode.AntiAlias`。

## Layout

桌面即视口,无页面网格。栅栏是自由摆放的矩形,最小 160×100(`FenceChromeWindow.MinWidth/MinHeight`)。

- **标题条高度 28px**(`Packing.DefaultTitleBarHeight`),顶部两角随栅栏圆角(14px),底部两角直角。
- **图标区内边距 8px**(`Packing.DefaultPadding`):压紧排列从标题条下、左右各 8px 起按列填充,网格单元尺寸取自 Explorer 宿主列表 spacing——图标网格与桌面天然对齐,不另设栅格。
- **翻页指示器**:标题条右侧三段,每段 30px,总宽 90px,仅多页时出现。
- **对话框**:固定尺寸不可缩放(`FixedDialog`)——设置窗 356×286、重命名输入框 330×122,均屏幕居中;内容距窗缘 14px,分组面板间距按 30px 高按钮行排布。

## Elevation & Depth

**无投影。** 全系统没有一次 drop shadow——深度是材料叠出来的,固定五层,从底到顶:

1. 壁纸取样模糊(整屏一张,与桌面坐标 1:1);
2. 栅栏玻璃遮罩(墨玻璃色,圆角 14 裁剪);
3. 标题条叠层遮罩(比本体更实一档);
4. 1.6px 夜蓝边光描边;
5. 1px 白内高光 + 标题条底边 1px 分隔线 + 把手细线。

**Shadow Vocabulary:** 无 box-shadow 等价物;若未来出现任何投影形态,视为违反本节。

## Shapes

- **栅栏圆角 14px**:四角圆弧的 `GraphicsPath`(AddArc 直径 28px);内高光路径内缩 1px、圆角 13px 与之同心。
- **标题条只圆上两角**(14px),底边平直,与分隔线配合形成"玻璃上压了一条更深的玻璃条"。
- **对话框无圆角**:WinForms `FixedDialog` 原生窗体,不伪造圆角;控件内用 1px 直角边框(卡片边色)。
- **把手线宽 1.5px**(GDI+ Pen 1.5f):四角 L 形(臂长 9px)、标题条下沿左右两段 8px 竖线、底边中央 24px 横线——把手既是视觉签名也是缩放热区的提示。

### Named Rules

**1px 细节规则。** 墨玻璃的精致感全部由亚像素级细节承担:1.6px 边光、1px 内高光、1px 分隔线、1.5px 把手。粗过 2px 的装饰线在栅栏上没有位置。

## Components

### Fence 面板(BackdropWindow)

钉在壁纸上的磨砂玻璃本体,由全屏背景窗口一次绘出,整窗 `WS_EX_TRANSPARENT` 鼠标穿透。

- 形状:圆角 14px 矩形,最小 160×100。
- 层序:壁纸模糊(圆角裁剪 1:1 贴图)→ 玻璃遮罩 `{colors.ink-glass-dark}`(浅色主题 `{colors.ink-glass-light}`)。
- 细节:1.6px 边光描边全周;1px 内高光沿上缘内缩路径(全周)。
- 状态:无 hover/active——面板本体不可交互。

### Fence 标题条(FenceChromeWindow)

栅栏唯一交互热区:按住拖动 = 移动,右键 = 菜单;高度 28px,只圆上两角。

- 底色:`{colors.titlebar-fill-dark}` / 浅色 `{colors.titlebar-fill-light}`(比玻璃本体更实一档)。
- 文字:栅栏名,Title 字体,`{colors.ink-text-dark}`(浅色 `{colors.ink-text-light}`),位于 (12, 4)。
- 分隔:底边 1px `{colors.titlebar-border-dark}`(浅色 `{colors.titlebar-border-light}`),x 从 6 到 width-6。
- 光标:主体 IDC_SIZEALL,边缘按缩放方向切换尺寸光标,翻页箭头 IDC_HAND。

### 翻页指示器(‹ 1/2 ›)

仅 `TotalPages > 1` 时渲染在标题条右侧,总宽 90px(3×30px)。

- ‹ ›:Segoe UI Symbol 10pt,次要文字色,各占外侧 30px 段,点击翻页。
- 页码 `1/2`:Title 字体(bold),**夜蓝**,居中于中段。
- 三段各有独立热区,中段仍归移动。

### 边缘把手

强调色 alpha 150、1.5px 线:四角 L 形角标(臂长 9px)、标题条正下方左右各一段 8px 竖线、底边中央 24px 横线。其余像素 alpha=0,分层窗口自动穿透。

### 设置对话框(SettingsDialog)

墨玻璃的室内形态:`FixedDialog`、ClientSize 356×286、屏幕居中,窗体字体 Body,底色 `{colors.window-back-dark}`(浅色 `{colors.window-back-light}`),前景 `{colors.ink-text-dark}`。

- 分组面板:窗底同色 + 1px 卡片边直角描边,Label 字体小标题用次要文字色。
- 按钮:`{colors.card-back-dark}` 底 + 卡片边 1px 边框(Flat),30px 高,悬停底色切到标题条遮罩色;禁用态交给 WinForms 原生灰化。

### 重命名输入框(PromptWindow)

同材质语言的迷你对话框:FixedDialog、330×122;输入框 `{colors.card-back-dark}` 底、`FixedSingle` 1px 边框、26px 高;确定钮卡片底/墨字,取消钮窗底/次要文字色,均 88×30、1px 卡片边、悬停切标题条遮罩色。回车确认、Esc 取消(AcceptButton/CancelButton)。

## Do's and Don'ts

### Do:

- **Do** 在任何新栅栏类表面上先贴壁纸取样模糊层(1:1、圆角 14 裁剪),再叠对应主题遮罩 rgba(11,15,22,125) / rgba(248,250,253,105)。
- **Do** 用夜蓝 rgba(112,205,255,*) / rgba(0,120,215,*) 表达一切"可操作"信号,用 alpha(210 边光 / 150 把手 / 235 页码)区分强度。
- **Do** 用遮罩深浅(alpha 125 vs 150)区分玻璃本体与标题条,层次变化走五层固定层序。
- **Do** 新对话框沿用窗底 #11161E / #F4F7FB + 卡片底 #1C242E / #FFFFFF + 1px 卡片边 + 30px 按钮高的组合,FixedDialog、屏幕居中。
- **Do** 浅色主题成对换色:每加一个深色 token,必须同时给出浅色对应值并接入 `ThemeHelper.GetPalette`。

### Don't:

- **Don't** 用纯色半透明矩形冒充玻璃——那已被 replacement world 替换;没有壁纸模糊层的栅栏面板不允许合入。
- **Don't** 引入第二个强调色,或把夜蓝用于正文、大面积填充。
- **Don't** 引入自定义/web 字体,或在 Microsoft YaHei UI / Segoe UI Symbol(仅 ‹ ›)之外新增字体。
- **Don't** 添加投影;深度只来自遮罩层叠与 1px 光线。
- **Don't** 在栅栏面板上做 hover/active 视觉态——面板本体必须保持鼠标穿透,交互只在标题条与边缘把手。
