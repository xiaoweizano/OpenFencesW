# DeskFence

Windows 上的现代化开源桌面整理工具——把真实桌面图标收纳进可命名的栅栏,用现代技术栈重构 Stardock Fences 的体验。[English](README.md) | **简体中文**

> ⚠️ 早期开发中,暂无发布版。设计决策见 [docs/adr](docs/adr/),领域语言见 [GLOSSARY.md](GLOSSARY.md)。

## 计划功能

- **栅栏(Fence)** —— 在桌面上画出命名的半透明区域,真实桌面图标吸附其中
- **位置制归属** —— 图标落在哪个栅栏就属于哪个栅栏,不维护第二份事实([ADR 0002](docs/adr/0002-position-based-membership.md))
- **压紧排列** —— 栅栏成员按列优先网格自动紧密填充
- **双击隐藏** —— 双击桌面空白隐藏全部图标,栅栏框保留
- **轻量免费** —— MIT 协议,self-contained 单可执行文件

## 架构

| 层 | 项目 | 职责 |
|---|---|---|
| Core | `src/DeskFence.Core` | 纯领域逻辑(模型、压紧排列引擎),零平台依赖 |
| Platform | `src/DeskFence.Platform.Windows` | Win32 交互:桌面 ListView hook、WorkerW 壁纸夹层 |
| App | `src/DeskFence.App` | 宿主 + UI(计划采用 Avalonia) |

macOS 是未来目标:Core 与 App 天生平台无关([ADR 0003](docs/adr/0003-dotnet-avalonia-layered-architecture.md)),届时只需新增 `DeskFence.Platform.MacOS`。

## 构建

需要 .NET 10 SDK。

```sh
dotnet build
dotnet test tests/DeskFence.Core.Tests
dotnet run --project src/DeskFence.App   # 当前为技术验证宿主
```

## 协议

[MIT](LICENSE)
