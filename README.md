# DeskFence

A modern, open-source desktop organizer for Windows — group your real desktop icons into named fences, the Stardock Fences experience rebuilt with a modern stack. **English** | [简体中文](README.zh-CN.md)

> ⚠️ Early development. No release yet — the codebase is being bootstrapped. Design decisions live in [docs/adr](docs/adr/), and the domain language in [GLOSSARY.md](GLOSSARY.md).

## What it will do

- **Fences** — draw named, semi-transparent regions on your desktop; real desktop icons snap inside them
- **Position-based membership** — an icon belongs to whichever fence contains it; no second source of truth ([ADR 0002](docs/adr/0002-position-based-membership.md))
- **Packed layout** — members auto-arrange in a tight column-first grid
- **Double-click hiding** — double-click empty desktop to hide all icons, fences stay
- **Lightweight & free** — MIT licensed, self-contained single executable

## Architecture

| Layer | Project | Purpose |
|---|---|---|
| Core | `src/DeskFence.Core` | Pure domain logic (models, packing engine). Zero platform dependencies. |
| Platform | `src/DeskFence.Platform.Windows` | Win32 interop: desktop ListView hook, WorkerW backdrop layer. |
| App | `src/DeskFence.App` | Host + UI (Avalonia, planned). |

macOS is a future target: Core and App are platform-agnostic by design ([ADR 0003](docs/adr/0003-dotnet-avalonia-layered-architecture.md)); a `DeskFence.Platform.MacOS` project would be the only addition.

## Build

Requires the .NET 10 SDK.

```sh
dotnet build
dotnet test tests/DeskFence.Core.Tests
dotnet run --project src/DeskFence.App   # technical validation host for now
```

## License

[MIT](LICENSE)
