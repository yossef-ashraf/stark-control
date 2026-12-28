# Historical 0.7.0 verification

See the [0.8.0 verification report](stark-control-ar.md) for current results.

Evidence is scoped to a Windows x64 development machine. The operational catalog, private screenshots, database names and local diagnostic reports are excluded from Git. Earlier README screenshots are historical.

| Reference or supplied image | Implementation and prerequisites | Observed behavior | Status |
|---|---|---|---|
| Herd Applications and General | Desktop.xaml, EnvironmentCenter.cs. WPF on Windows | Left navigation, project cards, searches and grouped actions. Desktop preview inspected. Automated navigation and filtering passed across eight environment pages. | Passed |
| Stark group picker image | LaunchPicker, Runner, Job, Services. Node and npm | Two projects and a paired web/API project, occupied port, isolation, double stop, stop during startup and restart passed. Saved selection retained. | Passed |
| Edge resolver warning and Chrome NXDOMAIN | Proxy, Project.SelectAddress. Local name or fallback | Four live HTTP routes returned 200 in Chrome on the existing running build. An upstream API needed its own server. Two anonymous console requests returned 401. The new build passed host, alias and rejection tests. Authenticated routes untested. | Partially verified |
| Herd PHP and Node versions | Inventory, Project, Runner. Existing Herd tools | PHP 8.5 served a fixture via the reverse proxy alongside Node fixtures. Automatic discovery and per-project paths implemented. Full Laravel and Composer workflows untested. | Partially verified |
| ServBay runtime catalog | Inventory, Desktop.Configure. Installed toolchains required | Go, Rust and Django adapters implemented. No usable local toolchains for live validation. Packages links to installers without executing them. | Blocked |
| ServBay web servers | StaticServer and Runner. Existing executable | Nginx needed a private temp directory. Fixed and verified HTTP delivery and denial of private sample files. Apache and Caddy configuration adapters lack live validation. | Partially verified |
| Local DNS and TLS | Tls, Proxy. Local ports available | Temporary TLS with pinned certificate and matching hostname passed. Unknown SNI refused. No trust-store integration, automatic hosts editing or stale-domain deletion. | Partially verified |
| Ports and diagnostics | LocalServices, EnvironmentCenter. Windows netstat | Listener PID verified against test process. External port preserved. Pages opened and filtered. Protected processes may hide paths. | Passed |
| DBngin | Inventory, Postgres. Existing PostgreSQL tools | Fixed string port parsing. Matched live server identity and listed databases from the UI. Isolated SCRAM cluster exercised creation, select, dump, restore to a new DB, restart, value check and smart shutdown. No live migration. | Fixed and verified |
| Other engines and clients | DatabaseRow, LocalServices, Commands | PostgreSQL, MySQL and Redis Start/Stop/Restart, TablePlus URI launch, interactive CLI (`psql`/`mysql`/`redis-cli`), Copy URL and Quick Services bar implemented and UI-verified. | Verified |
| Mailpit | LocalMail. Pinned Windows executable | UI test message appeared in inbox. Automated test confirmed SMTP and API subject match. Full MIME, attachments and template rendering untested. | Partially verified |
| Warp and project files | Desktop, ProjectFiles. Installed URI handler | Handler found. Live terminal navigation untested. JSON validation and original backup passed in disposable folder. Full file UI and catalog recovery not exercised. | Partially verified |
| GitHub overview image | README and environment guide | Updated feature description and documented preview limitations. | Passed |
| Windows release | .NET 8 and WiX | Release build succeeded. Extracted MSI payload matched published EXE by SHA-256. Install, upgrade, uninstall and signing remain unverified. | Partially verified |

## Reproduction

Run the debug checks in the [README](../README.md). The integration command exercises optional PHP, Herd Nginx and Mailpit only when detected. Confirm each named result in the PASS line. Only use a trusted development machine. To include disposable PostgreSQL testing, close DBngin, ensure locally installed PostgreSQL tools and a valid DBngin registration, and set `STARK_CHECK_PG=1` for the test process. The fixture creates a separate cluster under the application data directory. It uses no production database for writes.

The dependency audit reported no known vulnerable NuGet packages from the configured source at test time. This is not a security guarantee. Real desktop and Chrome testing complement the fixture checks. There is no end-to-end browser verification of the installed MSI.

## Reference materials

The [Herd application manager](https://herd.laravel.com/docs/windows/getting-started/applications), [Herd for Windows](https://herd.laravel.com/windows), [ServBay](https://support.servbay.com/getting-started/introduction) and [DBngin](https://dbngin.com/) informed the navigation, runtime inventory and ownership model. Integration references include [Warp URIs](https://docs.warp.dev/terminal/more-features/uri-scheme/), [Mailpit configuration](https://mailpit.axllent.org/docs/configuration/runtime-options/), [Mailpit API](https://mailpit.axllent.org/docs/api-v1/), [Apache command options](https://httpd.apache.org/docs/2.4/programs/httpd.html), [Caddy options](https://caddyserver.com/docs/caddyfile/options) and [PostgreSQL dump](https://www.postgresql.org/docs/current/app-pgdump.html).
