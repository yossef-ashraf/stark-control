<p align="center">
  <img src="src/Brand/mark.png" alt="Stark Dev Logo" width="84" />
</p>

<h1 align="center">Stark Dev</h1>

<p align="center">
  <strong>A lightweight native Windows desktop manager for local Node.js & web development servers.</strong><br/>
  Automatic port allocation · <code>.test</code> / <code>.localhost</code> reverse proxy · Isolated Windows Job Object process control
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%20x64-A4573F?style=flat-square" alt="Windows x64" />
  <img src="https://img.shields.io/badge/Framework-.NET%208%20WPF-413933?style=flat-square" alt=".NET 8 WPF" />
  <img src="https://img.shields.io/badge/Proxy-YARP%202.3-9F523B?style=flat-square" alt="YARP Reverse Proxy" />
  <img src="https://img.shields.io/badge/Version-0.2.2%20Preview-23704F?style=flat-square" alt="Version 0.2.2" />
</p>

---

## Screenshots

### Applications (Grid View)
![Applications Grid](docs/screenshots/applications-grid.png)

### Applications (List View)
![Applications List](docs/screenshots/applications-list.png)

### Live Logs Inspector
![Logs View](docs/screenshots/logs.png)

### Detected Runtimes
![Runtimes View](docs/screenshots/runtimes.png)

---

## Features

- **Automatic Project Detection:** Reads `package.json` to detect the framework (`Next.js`, `Vite`, `Astro`, `Nuxt`, `SvelteKit`, `NestJS`, `Express`, `Hono`, `Fastify`, `Node.js`), package manager (`npm`, `pnpm`, `yarn`, `bun`), and available scripts. Includes a folder scanner for multi-project directories.
- **Isolated Process-Tree Control:** Every running project is attached to a dedicated Windows **Job Object**. Stopping a project terminates its entire process tree asynchronously in the background without freezing the UI or affecting unrelated servers, and verifies that the port is released.
- **Smart Port Allocation:** Automatically selects available ports in the `3000–3999` range while skipping ports already bound by external processes.
- **Built-in Reverse Proxy (YARP):** Routes local `.test` and `.localhost` hostnames with WebSocket / HMR support. Uses port `80` when available and falls back automatically to `18890` or `18892` without interfering with existing local servers.
- **Quick Actions:** Open the routed local domain in your default browser (`Open`), open the internal loopback port (`Direct`), or jump straight to the project folder, VS Code, or Command Prompt.
- **System Tray & Safe Shutdown:** Minimizing hides Stark Dev to the Windows system tray; closing the app cleanly stops all managed dev servers.

---

## Tech Stack

| Layer | Technology |
|---|---|
| Desktop UI | C# / .NET 8 / WPF (`net8.0-windows`) |
| Reverse Proxy | ASP.NET Core Kestrel + YARP (`Yarp.ReverseProxy 2.3.0`) |
| Process Isolation | Win32 Job Objects (`src/Job.cs`) |
| Packaging | Self-contained single-file `EXE` + WiX Toolset v5 `MSI` |
| Branding | Custom SVG vector mark (`src/Brand/logo-mark.svg`) |

---

## Building from Source

Requires **.NET 8 SDK** on Windows x64.

```powershell
# Format & build debug
dotnet format src/StarkDev.csproj whitespace --no-restore
dotnet build src

# Run integration test suite (requires npm + free ports 3000 & 18891)
$p = Start-Process src/bin/Debug/net8.0-windows/StarkDev.exe -ArgumentList '--check tests tests/result.txt' -Wait -PassThru
Get-Content tests/result.txt

# Publish self-contained EXE
dotnet publish src -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/app

# Build MSI installer (requires WiX Toolset v5)
dotnet tool install wix --tool-path .tools --version 5.0.2
.tools/wix.exe build installer/Stark.wxs -arch x64 -o dist/StarkDev.msi
```

---

## Roadmap

- [x] Project discovery, multi-project execution, automatic port assignment, and live logs
- [x] Windows Job Object process isolation and background `Stop`
- [x] Built-in YARP reverse proxy with `.test` / `.localhost` routing and WebSocket/HMR forwarding
- [x] Custom brand identity, Grid/List views, System Tray, and `EXE` / `MSI` packaging
- [ ] Local HTTPS with trusted local certificates
- [ ] Isolated MSI install / upgrade / uninstall verification
- [ ] Code signing for release binaries
