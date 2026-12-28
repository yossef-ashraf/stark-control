# Stark Control 0.8.0 on Windows

## Start and recover

Use the self-contained x64 EXE or the per-user MSI. Exit an older tray instance when ready to stop its projects, then launch the new EXE. Minimize keeps the session running. The catalog remains under `%LOCALAPPDATA%\StarkControl`. Take a snapshot in Backups before changing settings. The installer does not bundle third-party runtimes.

1. Inspect Runtimes, Ports and Diagnostics. Check the executable path and installation source before starting anything. Detection reads known Herd, ServBay, DBngin, rustup, user installation and PATH locations. It can miss portable binaries. Packages opens official download pages. Installation is manual.
2. Add a trusted folder or scan its immediate children. Settings saves a category, domain and runtime choice per project. Filter by category in Applications. Review scripts and tool paths before starting. Code runs with your account's permissions.
3. Start dependencies first. Check PostgreSQL and any separate API URLs in the project. Start projects together through the picker. A listener can be healthy while an upstream API fails. A 401 may require login. A 503 means the route is waiting for a project. Inspect Logs and Direct, then compare the configured API port to Ports.
4. A stale Herd link does not move a project. Register its real folder. Leave external services under their original owner. Importing a project does not change Windows DNS or copy its data.

## Projects

| Folder marker | Launch behavior |
|---|---|
| package.json | Choose a supported dev script and npm, pnpm, Yarn or Bun. The selected Node directory takes precedence in the child environment. |
| public/index.php | Select php.exe. The built-in PHP server serves public on loopback. Artisan identifies Laravel. Install Composer dependencies separately and keep sensitive files outside public. |
| index.html without package.json | Choose nginx.exe, httpd.exe or caddy.exe. Generated configuration in the app runtime directory binds to loopback and limits asset types. Apache and Caddy are experimental. Use a dedicated public directory without links or secrets. |
| manage.py | Select Python. A local .venv/Scripts/python.exe takes priority. Uses Django runserver without reload. |
| go.mod or Cargo.toml | Select go.exe or cargo.exe. The development program must respect HOST and PORT. Go uses the local toolchain and disables the module proxy. Cargo uses offline mode. Preinstall toolchains and dependencies. |

Native project markers take priority over Node manifests. The application does not sandbox arbitrary project code. Review listener addresses after starting third-party applications. Stop ends managed project processes through Windows jobs. The global PATH is unchanged.

## Routing

Kestrel listens on IPv4 loopback. HTTP tries 80, 18890, then 18892. The application uses a .test domain only when Windows resolves it to 127.0.0.1 exclusively. Otherwise try .localhost or Direct. The DNS page opens hosts in Notepad for inspection. There is no automatic cleanup or DNS replacement.

Enable HTTPS explicitly after registering sites. You can install the optional **Stark Control Local CA** (`Trust Local CA`) into your `CurrentUser\Root` store so Chrome and Edge trust local HTTPS certificates without warnings, or use the one-day self-signed preview without modifying trust. Remove the CA cleanly anytime with `Remove Local CA`. The DNS & HTTPS page also includes **Sync hosts** (with automatic backup) to map registered `.test` domains to `127.0.0.1`.

## Databases

The Databases page reads DBngin metadata (`DBEngines.json`) and supports starting, stopping, and restarting verified **PostgreSQL**, **MySQL**, and **Redis** instances natively, plus one-click **TablePlus ↗** launch, interactive CLI (`psql`, `mysql`, `redis-cli`), **Copy URL**, **Config**, and **Data folder** shortcuts. Close DBngin before starting or stopping instances in Stark Control so two managers never control the same data directory. The Quick Services bar at the top of Applications provides one-click controls for databases and Mailpit.

Close DBngin before using Stark Control to start a stopped PostgreSQL cluster. Only a cluster started in this session can be stopped or restarted here. Smart shutdown waits for clients. PostgreSQL remains running when you exit. Stop it first if you want it offline. Never remove a PID file to force startup. Check the original manager and logs.

Use psql for interactive work. List databases and Back up use the postgres role on loopback with noninteractive client authentication. Configure credentials in your local PostgreSQL client if required. Dumps use custom format and are checked with pg_restore --list. Restore copy accepts a trusted local dump and creates a new database with a random name. It skips grants and owners. Failed restores may leave an empty database. Keep dumps private. The current command timeout is 45 seconds, so use native tools for large databases.

## Mail and tools

For optional local capture, extract the [Mailpit 1.35.1 Windows x64 release](https://github.com/axllent/mailpit/releases/tag/v1.35.1) to `%LOCALAPPDATA%\StarkControl\tools\Mailpit\mailpit.exe`. This preview pins the executable SHA-256 in LocalMail.cs. Start capture, copy the displayed SMTP settings and send a local test. Ports start at 1025 and 8025 and move when busy. Refresh lists recent subjects. Open inbox shows the full Mailpit UI. Capture binds to loopback, strips inherited MP_ settings and sets no relay. Stopping discards messages. Other users on this computer may reach local listeners. Avoid sensitive mail.

Warp uses its registered URI handler with an encoded project directory. Terminal opens cmd and Folder opens Explorer. Files supports navigation, filtering, sorting and selected small UTF-8 text formats. Review changes before saving. JSON is parsed before replacement. The editor rejects several sensitive patterns but cannot identify every secret. Prefer an external editor for sensitive or complex formats.

## Backups and removal

Snapshots copy the catalog, hosts, DBngin inventory and Herd settings if present. Only the project catalog has built-in snapshot restore. Stop projects first. Editor originals are saved as .bak files. Review and copy the appropriate original back manually if needed. External configurations and live database data are never restored by catalog restore.

Exit the application before uninstalling from Windows Settings. A portable build can be removed by deleting its distribution folder. Keep the separate StarkControl data folder until you have exported needed snapshots, dumps, logs and configuration. Optional Mailpit can be removed from its tools folder while stopped. No automatic service, startup task, trust root or PATH entry is required. See the [build instructions](../README.md#building-from-source).
