using System.Text;
namespace Stark;

internal static class ComposeTemplates
{
    internal const string IgnorePatterns = ".git\n.env*\n**/.env*\n**/*.pfx\n**/*.key\n**/*.pem\n**/*.dpapi\n**/node_modules\n**/.venv\n**/bin/Debug\n**/bin/Release\n**/obj\ndocker-compose.yml\n";
    internal static string ComposeKey(string folder, string? store = null)
    {
        var identity = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).ToUpperInvariant();
        var id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        var directory = store ?? Path.Combine(Inventory.Home, "compose-keys");
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, id + ".dpapi");
        if (File.Exists(file)) return ProjectSecrets.Open(File.ReadAllText(file));
        var value = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));
        using var output = new StreamWriter(File.Open(file, FileMode.CreateNew, FileAccess.Write, FileShare.None));
        output.Write(ProjectSecrets.Seal(value));
        return value;
    }

    internal static Task<string> ComposeCommand(string file, params string[] command)
    {
        var managed = File.ReadLines(file).FirstOrDefault() == "# Stark Control managed Compose v1";
        return ContainerEngine.Invoke(["compose", "-f", file, ..command], default,
            managed ? "STARK_DB_PASSWORD" : null, managed ? ComposeKey(Path.GetDirectoryName(file)!) : null);
    }

    internal static (string Dockerfile, string Compose) BuildDockerFiles(string provider, string framework, string name, int appPort, bool addPg, bool addMysql, bool addRedis, bool addPma, bool addMailpit, Project? node = null)
    {
        var dockerfile = provider switch
        {
            "PHP" => """
                FROM php:8.4-cli
                RUN apt-get update && apt-get install -y libpq-dev && docker-php-ext-install pdo_mysql pdo_pgsql
                COPY --from=composer:2 /usr/bin/composer /usr/bin/composer
                WORKDIR /app
                COPY . .
                EXPOSE 8000
                CMD ["php", "-S", "0.0.0.0:8000", "-t", "public"]
                """,
            "Python" => """
                FROM python:3.13-slim
                WORKDIR /app
                COPY . .
                RUN if [ -f requirements.txt ]; then pip install --no-cache-dir -r requirements.txt; fi
                EXPOSE 8000
                CMD ["python", "server.py"]
                """,
            "Go" => """
                FROM golang:1.24-alpine
                WORKDIR /app
                COPY go.mod* go.sum* ./
                RUN if [ -f go.mod ]; then go mod download; fi
                COPY . .
                EXPOSE 8080
                CMD ["go", "run", "."]
                """,
            "Rust" => """
                FROM rust:1.85-slim
                WORKDIR /app
                COPY . .
                EXPOSE 8080
                CMD ["cargo", "run"]
                """,
            "Ruby" => """
                FROM ruby:3.4-slim
                WORKDIR /app
                COPY Gemfile* ./
                RUN if [ -f Gemfile ]; then bundle install; fi
                COPY . .
                EXPOSE 3000
                CMD ["ruby", "app.rb"]
                """,
            ".NET" => """
                FROM mcr.microsoft.com/dotnet/sdk:8.0
                WORKDIR /app
                COPY . .
                EXPOSE 5000
                CMD ["dotnet", "run", "--urls", "http://0.0.0.0:5000"]
                """,
            "Java" => """
                FROM eclipse-temurin:21-jdk-alpine
                WORKDIR /app
                COPY . .
                EXPOSE 8080
                CMD ["java", "Main.java"]
                """,
            "Deno" => """
                FROM denoland/deno:2.2.12
                WORKDIR /app
                COPY . .
                EXPOSE 8000
                CMD ["deno", "run", "--allow-net", "--allow-env", "main.ts"]
                """,
            "Bun" => """
                FROM oven/bun:1-alpine
                WORKDIR /app
                COPY . .
                RUN if [ -f package.json ]; then bun install; fi
                COPY . .
                EXPOSE 3000
                CMD ["bun", "run", "index.ts"]
                """,
            "Static" => """
                FROM nginx:stable-alpine
                COPY . /usr/share/nginx/html
                EXPOSE 80
                """,
            _ => """
                FROM node:22-alpine
                WORKDIR /app
                COPY package*.json ./
                RUN if [ -f package.json ]; then npm install; fi
                COPY . .
                EXPOSE 3000
                CMD ["npm", "run", "dev", "--", "--host", "0.0.0.0"]
                """
        };

        if (framework == "PHP") dockerfile = "FROM php:8.4-cli\nWORKDIR /app\nCOPY index.php .\nEXPOSE 8000\nCMD php";
        string? entry = framework switch
        {
            "PHP" => "php -S 0.0.0.0:8000 -t .",
            "Java Native" => "java Main.java",
            "Spring Boot" => "sh mvnw package -DskipTests && java -jar target/app-*.jar",
            "FastAPI" => "python -m uvicorn main:app --host 0.0.0.0 --port 8000",
            "Flask" => "python -m flask --app app run --host 0.0.0.0 --port 8000",
            "Streamlit" => "python -m streamlit run app.py --server.address 0.0.0.0 --server.port 8000",
            "Laravel Go" => "go run . serve --host 0.0.0.0 --port 8080",
            "Laravel Rust" => "cargo run -- serve --host=0.0.0.0 --port=8080",
            "Django" => "pip install django && python manage.py runserver 0.0.0.0:8000",
            "Python Native" => "python server.py",
            "Rails" => "bundle exec rails server -b 0.0.0.0 -p 3000",
            "Hanami" => "bundle exec hanami server --host=0.0.0.0 --port=3000",
            "Sinatra" or "Ruby Native" => "ruby app.rb",
            "express" or "@nestjs/core" => "npm run start",
            "next" => "npm run dev -- --hostname 0.0.0.0 --port 3000",
            "@angular/core" => "npm run start -- --host 0.0.0.0 --port 3000",
            "react" or "vue" or "svelte" or "@sveltejs/kit" or "astro" or "nuxt" => "npm run dev -- --host 0.0.0.0 --port 3000",
            _ => null
        };
        if (provider == "Node.js" && node != null)
        {
            if (node.Manager is not ("npm" or "pnpm" or "yarn" or "bun") || !Project.IsServerScript(node.Script))
                throw new IOException("Select an installed package manager and a server script before generating Docker files.");
            var install = node.Manager switch {
                "npm" => "npm install",
                "bun" => "npm install -g bun && bun install",
                _ => $"corepack enable && {node.Manager} install"
            };
            dockerfile = dockerfile.Replace("COPY package*.json ./", "COPY . .").Replace("npm install", install);
            var flags = entry?.Contains(" -- ") == true ? entry[(entry.IndexOf(" -- ",StringComparison.Ordinal)+4)..] : "";
            entry = $"{node.Manager} run {node.Script}" + (flags.Length == 0 ? "" : (node.Manager == "npm" ? " -- " : " ") + flags);
        }
        if (entry != null) dockerfile = dockerfile[..dockerfile.LastIndexOf("CMD ", StringComparison.Ordinal)] + "CMD " + entry;
        int containerPort = provider switch
        {
            "PHP" or "Python" or "Deno" => 8000,
            "Go" or "Rust" or "Java" => 8080,
            ".NET" => 5000,
            "Static" => 80,
            _ => 3000
        };
        if (appPort is < 1024 or > 65535) appPort = containerPort < 1024 ? 8080 : containerPort;

        var sb = new StringBuilder();
        if (addPg || addMysql) sb.AppendLine("# Stark Control managed Compose v1");
        sb.AppendLine("services:");
        sb.AppendLine($"  app:");
        sb.AppendLine("    build: .");
        sb.AppendLine($"    container_name: stark-{name}-app");
        sb.AppendLine("    ports:");
        sb.AppendLine($"      - \"127.0.0.1:{appPort}:{containerPort}\"");
        if (framework == "Rocket") sb.AppendLine("    restart: \"no\"");
        sb.AppendLine("    environment:");
        sb.AppendLine("      - HOST=0.0.0.0");
        if (framework == "Rocket") sb.AppendLine("      - ROCKET_ADDRESS=0.0.0.0");
        sb.AppendLine($"      - PORT={containerPort}");
        if (addPg) sb.AppendLine("      - DATABASE_URL=postgres://postgres:${STARK_DB_PASSWORD:?Set STARK_DB_PASSWORD}@postgres:5432/app");
        if (addMysql) sb.AppendLine("      - MYSQL_URL=mysql://root:${STARK_DB_PASSWORD:?Set STARK_DB_PASSWORD}@mysql:3306/app");
        if (addRedis) sb.AppendLine("      - REDIS_URL=redis://redis:6379");
        if (addMailpit) sb.AppendLine("      - MAIL_HOST=mailpit\n      - MAIL_PORT=1025");

        var volumes = new List<string>();
        if (addPg)
        {
            sb.AppendLine("  postgres:");
            sb.AppendLine("    image: postgres:17");
            sb.AppendLine($"    container_name: stark-{name}-pg");
            sb.AppendLine("    environment:");
            sb.AppendLine("      POSTGRES_PASSWORD: ${STARK_DB_PASSWORD:?Set STARK_DB_PASSWORD}");
            sb.AppendLine("      POSTGRES_DB: app");
            sb.AppendLine("    ports:");
            sb.AppendLine("      - \"127.0.0.1:5432:5432\"");
            sb.AppendLine("    volumes:");
            sb.AppendLine("      - pg_data:/var/lib/postgresql/data");
            volumes.Add("pg_data");
        }
        if (addMysql)
        {
            sb.AppendLine("  mysql:");
            sb.AppendLine("    image: mysql:8.4");
            sb.AppendLine($"    container_name: stark-{name}-mysql");
            sb.AppendLine("    environment:");
            sb.AppendLine("      MYSQL_ROOT_PASSWORD: ${STARK_DB_PASSWORD:?Set STARK_DB_PASSWORD}");
            sb.AppendLine("      MYSQL_DATABASE: app");
            sb.AppendLine("    ports:");
            sb.AppendLine("      - \"127.0.0.1:3306:3306\"");
            sb.AppendLine("    volumes:");
            sb.AppendLine("      - mysql_data:/var/lib/mysql");
            volumes.Add("mysql_data");
        }
        if (addRedis)
        {
            sb.AppendLine("  redis:");
            sb.AppendLine("    image: redis:7-alpine");
            sb.AppendLine($"    container_name: stark-{name}-redis");
            sb.AppendLine("    ports:");
            sb.AppendLine("      - \"127.0.0.1:6379:6379\"");
        }
        if (addPma)
        {
            sb.AppendLine("  phpmyadmin:");
            sb.AppendLine("    image: phpmyadmin:5.2.2");
            sb.AppendLine($"    container_name: stark-{name}-pma");
            sb.AppendLine("    extra_hosts:");
            sb.AppendLine("      - \"host.docker.internal:host-gateway\"");
            sb.AppendLine("    environment:");
            sb.AppendLine("      PMA_ARBITRARY: 1");
            sb.AppendLine(addMysql ? "      PMA_HOST: mysql" : "      PMA_HOST: host.docker.internal");
            sb.AppendLine("    ports:");
            sb.AppendLine("      - \"127.0.0.1:8081:80\"");
        }
        if (addMailpit)
        {
            sb.AppendLine("  mailpit:");
            sb.AppendLine("    image: axllent/mailpit:v1.35.1");
            sb.AppendLine($"    container_name: stark-{name}-mailpit");
            sb.AppendLine("    ports:");
            sb.AppendLine("      - \"127.0.0.1:1025:1025\"");
            sb.AppendLine("      - \"127.0.0.1:8025:8025\"");
        }
        if (volumes.Count > 0)
        {
            sb.AppendLine("volumes:");
            foreach (var v in volumes) sb.AppendLine($"  {v}:");
        }
        var occupied = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(x => x.Port).ToHashSet();
        var compose = Regex.Replace(sb.ToString(), @"127\.0\.0\.1:(\d+):", match =>
        {
            int preferred = int.Parse(match.Groups[1].Value);
            int chosen = Enumerable.Range(20000, 20000).Prepend(preferred).First(n => occupied.Add(n));
            return $"127.0.0.1:{chosen}:";
        });
        return (dockerfile.Trim() + "\n", compose);
    }
}
