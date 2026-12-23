# 0003 - C#/.NET 10 + Avalonia 11 三层架构,预留未来 macOS

技术栈定为 C#/.NET 10 + Avalonia 11,分三层:`src/DeskFence.Core`(纯领域逻辑,零平台依赖)、`src/DeskFence.Platform.Windows`(Win32 P/Invoke:桌面 hook、WorkerW 夹层窗口)、`src/DeskFence.App`(Avalonia UI)。理由:要求"现在 Windows、架构预留 macOS",Avalonia 的 UI 层天然跨平台,未来 Mac 只需新增 Platform 层,Core 与 UI 直接复用。

**Considered Options**:

- WPF:Windows UI 最成熟,但 UI 层锁死 Windows,未来要整体重写,放弃
- C++/Qt 或 Rust:性能天花板更高,对这个项目开发速度吃亏,放弃

**Consequences**: Windows 专属能力(亚克力/Mica、托盘、自启)全部收在 Platform.Windows,Core 禁止引用任何 OS API;Win10 为功能基准,Win11 可用,不强行用尽 Mica。
