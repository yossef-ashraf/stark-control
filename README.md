<p align="center">
  <img src="src/Brand/mark.png" alt="Stark Control Logo" width="84" />
</p>

<h1 align="center">Stark Control</h1>

<p align="center">
  <strong>A Windows workspace for running local sites, managing PHP/Node/multi-stack runtimes, controlling PostgreSQL/MySQL/Redis, trusted local HTTPS, and capturing development mail.</strong><br/>
  Automatic port allocation · <code>.test</code> / <code>.localhost</code> reverse proxy · Isolated Windows Job Object process control
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%20x64-A4573F?style=flat-square" alt="Windows x64" />
  <img src="https://img.shields.io/badge/Framework-.NET%208%20WPF-413933?style=flat-square" alt=".NET 8 WPF" />
  <img src="https://img.shields.io/badge/Proxy-YARP%202.3-9F523B?style=flat-square" alt="YARP Reverse Proxy" />
  <img src="https://img.shields.io/badge/Version-0.10.2%20Preview-E04F33?style=flat-square" alt="Version 0.10.2" />
</p>

---

## Windows environment preview

Start several trusted projects together, choose any project stack & runtime version manually (Node.js, PHP, Laravel, Static Nginx/Apache/Caddy, Django, Go, Rust), control PostgreSQL, MySQL and Redis with one-click TablePlus & CLI access, sync `.test` domains to `hosts`, enable trusted local HTTPS via a Local Dev CA, capture mail with Mailpit, and inspect ports & logs from one native desktop window.

See the [setup and recovery guide](docs/environment.md) and [verification matrix](docs/verification.md) for tested combinations and limits.

[Windows 0.8.0 verification, driver examples and limitations (Arabic)](docs/stark-control-ar.md)

## Screenshots (v0.9.0 — Herd-inspired Split Workspace)

### Applications — Light Mode (Split List + Contextual Site Inspector)
![Applications Light](docs/screenshots/applications-list.png)

### Applications — Dark Mode (Obsidian Theme)
![Applications Dark](docs/screenshots/applications-grid.png)

### Databases (PostgreSQL, MySQL, Redis & TablePlus)
![Databases View](docs/screenshots/databases.png)

### Local DNS & HTTPS
![DNS & HTTPS View](docs/screenshots/dns-https.png)

---

## Run multiple projects

1. Start any databases your apps depend on. For example, the tested Astro setup uses PostgreSQL on loopback port 5423. Stark Control leaves external databases and servers running.
2. Choose **Start projects…**, tick the projects you trust and review each command. Search by name, framework or domain. **Select visible** adds matching eligible projects to your selection. Clearing the search keeps selected projects. Hover over a row for the working folders. Missing framework tools and detected Next.js locks are shown in the picker.
3. Click **Start N projects**. The app saves your selection for the next launch. Watch **Running** for readiness. **Open** uses the displayed local domain and **Direct** opens the internal port.
4. **Stop** ends the selected project's child processes, including both services in a recognized console. **Stop all** ends all managed projects. Minimize to keep them running. Launch Stark Control again to restore the same window from the tray.

The picker recognizes paired console-web/console-server and apps/frontend/apps/backend layouts with matching package scripts. Each gets independent Web and API ports. NestJS services prefer PORT in .env.local or .env and fall back to the 4000–4999 range. Other services normally use 3000–3999. A project must own every expected loopback listener before it is shown as running. Readiness does not guarantee database health or authentication.

Stark Control sets process-local variables for paired services and loads a small Node module from %LOCALAPPDATA%\StarkControl\runtime for NestJS to bind the assigned listener to loopback. No project dependency is installed automatically. If a Next.js dev server is already running elsewhere, stop it there before launching the same project in Stark Control. Only run trusted projects, because scripts and their hooks have your Windows permissions.

## Features

- **Automatic Project Detection:** Reads `package.json` to detect the framework (`Next.js`, `Vite`, `Astro`, `Nuxt`, `SvelteKit`, `NestJS`, `Express`, `Hono`, `Fastify`, `Node.js`), package manager (`npm`, `pnpm`, `yarn`, `bun`), and available scripts. Includes a folder scanner for multi-project directories.
- **Isolated Process-Tree Control:** Every running project is attached to a dedicated Windows **Job Object**. Stopping a project terminates its entire process tree asynchronously in the background without freezing the UI or affecting unrelated servers, and verifies that the port is released.
- **Smart Port Allocation:** Automatically selects available service ports while skipping ports already bound by external processes.
- **Built-in Reverse Proxy (YARP):** Routes local `.test` and `.localhost` hostnames with WebSocket / HMR support. Uses port `80` when available and falls back automatically to `18890` or `18892` without interfering with existing local servers.
- **Quick Actions:** Open the routed local domain in your default browser (`Open`), open the internal loopback port (`Direct`), or jump straight to the project folder, VS Code, or Command Prompt.
- **System Tray & Safe Shutdown:** Minimize uses the taskbar by default, with optional tray mode; closing the app cleanly stops all managed dev servers.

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
# Optional icon regeneration from the repository root (Node.js and npm)
npm.cmd ci --prefix installer
node installer/icon.cjs

# Build Debug
dotnet build src

# Run integration test suite (requires npm, free ports 18891 and 18443 and available development ports)
$result = Join-Path $env:TEMP ("stark-" + [guid]::NewGuid() + ".txt")
dotnet src/bin/Debug/net8.0-windows/StarkControl.dll --check (Resolve-Path tests).Path $result
if ($LASTEXITCODE) { throw "Integration failed. See $result" }
Get-Content $result
dotnet run --project tests/drivers

# Debug-only WPF navigation and filter checks
Start-Process src/bin/Debug/net8.0-windows/StarkControl.exe -ArgumentList '--check-ui' -Wait
Get-Content src/bin/Debug/net8.0-windows/check-ui.txt

# Publish self-contained EXE
dotnet publish src -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/candidate-0.10.2/app

# Build MSI installer (requires WiX Toolset v5)
dotnet tool install wix --tool-path .tools --version 5.0.2
.tools/wix.exe build installer/StarkControl.wxs -arch x64 -o dist/candidate-0.10.2/StarkControl.msi
```

---

## Verification and release

See [0.10.2 results and limitations](docs/VERIFICATION-0.10.2.md). Earlier audit reports and tests/result.txt are historical. The candidate is unsigned. Compose projects use Docker Up and Down separately from native Start All. Creation runs local tools first. Generated database credentials are bound to the current Windows user and folder path under the Stark home compose-keys directory. Back up credentials before moving a project or restoring a catalog.

## Roadmap

- [x] Project discovery, multi-project execution, automatic port assignment, and live logs
- [x] Windows Job Object process isolation and background `Stop`
- [x] Built-in YARP reverse proxy with `.test` / `.localhost` routing and WebSocket/HMR forwarding
- [x] Custom brand identity, Grid/List views, System Tray, and `EXE` / `MSI` packaging
- [x] Database controls for PostgreSQL, MySQL & Redis with TablePlus, CLI, and Quick Services bar
- [x] Manual project stack/runtime/port selection + Herd/ServBay-style grouped Runtimes page (`Set default`, `php.ini`, `Extensions`, `Assign…`)
- [x] Local HTTPS with CurrentUser Local Dev CA (`Trust Local CA` / `Remove Local CA`) and safe `.test` `hosts` sync
- [ ] Isolated MSI install / upgrade / uninstall verification
- [ ] Code signing for release binaries
