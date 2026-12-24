# Product

<!-- impeccable:product-schema 1 -->

## Platform

windows(native desktop;Win32 + GDI+ 自绘栅栏窗口,WinForms 对话框;UI 宿主计划迁移 Avalonia)

## Stack

C#/.NET 10:Avalonia(计划,ADR 0003)/ WinForms(当前对话框)/ 纯 Win32 P/Invoke(桌面 hook、WorkerW 夹层)。Core 层纯逻辑零平台依赖。

## Users

- 主要用户:Windows 10/11 桌面图标多而杂乱的个人用户,想要"圈起来、分好类、看着舒服"的桌面。
- 当前验收用户:作者本人(单显示器 1080p 100% DPI);开源发布后面向中文为主的 Windows 用户。

## Product Purpose

DeskFence 把真实桌面图标收纳进可命名的半透明"栅栏"区域,提供现代版 Stardock Fences 体验。成功 = 用户桌面井然有序、操作零学习成本、不干扰正常桌面使用。

## Positioning

- **Hook 真实桌面图标**(Explorer SysListView32 跨进程读写),不是自绘代理层——图标只有一份事实。
- **位置制归属**:图标在哪个矩形内就属于哪个栅栏,不维护第二份名单。
- 开源(MIT)、轻量、界面默认中文。

## Operating Context

常驻托盘,托盘菜单是主要入口;栅栏窗口挂在壁纸与图标之间(WorkerW 夹层),鼠标穿透不挡图标;交互集中在栅栏标题条(移动/缩放/菜单)与设置窗口。Explorer 重启需自恢复。

## Capabilities and Constraints

- 功能:新建(托盘或拖动空白处画框)/移动(成员跟随)/缩放/内联重命名/删除栅栏、压紧排列、排序方式、溢出推出、一键整理(按类型,报价确认+自动快照)、双击隐藏(默认关,可设置开启)、快照备份还原、开机自启、主题(浅/深/跟随系统)、Alt 编辑态、热键(整理/隐藏)、布局持久化、Explorer 重启自恢复。翻页未实现(位置制下 Explorer 不允许图标停在屏幕外,已从承诺中移除)。
- 约束(必须保留):图标之下渲染(WorkerW 夹层);标题条/边缘可交互而中部完全鼠标穿透(分层窗口 alpha=0 穿透);位置制(ADR 0002);双击隐藏与翻页暂存(-32000 / -20000)互不冲突;Explorer 重启自恢复;崩溃防线(不留无法退出的托盘)。
- 渲染现状:栅栏背景与标题条为 GDI+ 纯色半透明"降级版亚克力";设置窗口为 WinForms 原生控件。用户判定整体丑,要求重新设计(本轮任务)。

## Brand Commitments

名称 **DeskFence**(避开 Stardock "Fences" 商标);界面文案默认中文(资源化预留多语言);README 中英双语;MIT。

## Product Principles

1. 真实图标是唯一事实——视觉永不欺骗归属关系。
2. 不打扰——栅栏只是视觉与少量热区,桌面的一切正常操作照旧。
3. 现代感来自材料与细节,不来自堆砌——向 Windows 11 的材料语言看齐。

## Accessibility & Inclusion

未确立。发布前建议:深浅色对比度达标、键盘可达性评估。
