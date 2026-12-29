namespace Stark;
static class StaticServer
{
    public static string Prepare(Project site, int port)
    {
        string root = Path.GetFullPath(site.Folder).Replace('\\', '/');
        if (!Regex.IsMatch(root, @"\A[A-Za-z]:/[\p{L}\p{N} _./()+&\-]+\z")) throw new IOException("Unsupported static site path.");
        var prefix = Path.Combine(Inventory.Home, "runtime", site.Runtime.ToLowerInvariant() + "-" + port);
        Directory.CreateDirectory(Path.Combine(prefix, "logs"));
        Directory.CreateDirectory(Path.Combine(prefix, "temp"));
        var config = $$"""
            daemon off;
            master_process off;
            worker_processes 1;
            error_log logs/error.log warn;
            pid logs/nginx.pid;
            events { worker_connections 256; }
            http {
              access_log off;
              server_tokens off;
              types {
                text/html html htm;
                text/css css;
                application/javascript js mjs;
                image/png png;
                image/jpeg jpg jpeg;
                image/svg+xml svg;
                image/webp webp;
                image/x-icon ico;
                font/woff2 woff2;
                font/woff woff;
                application/manifest+json webmanifest;
                application/wasm wasm;
              }
              server {
                listen 127.0.0.1:{{port}};
                root "{{root}}";
                index index.html;
                location ~* "/(?:\.|node_modules/|vendor/)" { return 404; }
                location = / { try_files /index.html =404; }
                location ~* "\.(html?|css|m?js|png|jpg|jpeg|svg|webp|ico|woff2?|webmanifest|wasm)$" { try_files $uri =404; }
                location / { return 404; }
              }
            }
            """;
        if (site.Runtime == "Caddy") config = $$"""
            {
                admin off
                auto_https off
                persist_config off
            }
            http://127.0.0.1:{{port}} {
                bind 127.0.0.1
                root * "{{root}}"
                @private path_regexp hidden (?i)/(\.|node_modules/|vendor/)
                @asset path_regexp files (?i)^/$|\.(html?|css|m?js|png|jpg|jpeg|svg|webp|ico|woff2?|webmanifest|wasm)$
                route {
                    respond @private 404
                    file_server @asset
                    respond 404
                }
            }
            """;
        if (site.Runtime == "Apache")
        {
            var modules = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(site.RuntimePath)!, "..", "modules")).Replace('\\', '/');
            if (!Regex.IsMatch(modules, @"\A[A-Za-z]:/[\p{L}\p{N} _./()+&\-]+\z")) throw new IOException("Unsupported Apache module path.");
            config = $$"""
                Listen 127.0.0.1:{{port}}
                ServerName 127.0.0.1
                PidFile logs/stark.pid
                ErrorLog logs/error.log
                LoadModule authz_core_module "{{modules}}/mod_authz_core.so"
                LoadModule dir_module "{{modules}}/mod_dir.so"
                LoadModule mime_module "{{modules}}/mod_mime.so"
                TypesConfig stark.types
                DirectoryIndex index.html
                DocumentRoot "{{root}}"
                <Directory />
                    AllowOverride None
                    Options None
                    Require all denied
                </Directory>
                <Directory "{{root}}">
                    AllowOverride None
                    Options None
                    Require all granted
                    <FilesMatch "(?i)^(?!.*\.(html?|css|m?js|png|jpg|jpeg|svg|webp|ico|woff2?|webmanifest|wasm)$)">
                        Require all denied
                    </FilesMatch>
                </Directory>
                <LocationMatch "(?i)/(\.|node_modules/|vendor/)">
                    Require all denied
                </LocationMatch>
                """;
            File.WriteAllText(Path.Combine(prefix, "stark.types"), "text/html html htm\ntext/css css\napplication/javascript js mjs\nimage/png png\nimage/jpeg jpg jpeg\nimage/svg+xml svg\nfont/woff woff\nfont/woff2 woff2\napplication/wasm wasm\napplication/manifest+json webmanifest\n");
        }
        File.WriteAllText(Path.Combine(prefix, "stark.conf"), config);
        return prefix;
    }
}
