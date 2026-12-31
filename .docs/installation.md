# Cash Flow - Installation
[GoBack](../README.md)  

## Requirements

| Tool | Needed for | Download | Check |
| --- | --- | --- | --- |
| Git | all | https://git-scm.com/downloads | `git --version` |
| Docker, with Compose | Docker | [Docker Desktop](https://docs.docker.com/get-started/get-docker/) on Windows and macOS; [Docker Engine](https://docs.docker.com/engine/install/) and its Compose plugin on Linux | `docker compose version` |
| .NET SDK 10 | running from the sources | https://dotnet.microsoft.com/download/dotnet/10.0 | `dotnet --version` |
| Node.js 22 | running from the sources | https://nodejs.org/en/download | `node --version` |
| SQL Server | running from the sources | [Express or Developer edition](https://www.microsoft.com/sql-server/sql-server-downloads), or LocalDB | |

## With Docker
Runs the application and a SQL Server Express.

1. **Get the sources.**
   ``` shell
   git clone https://github.com/LeversonCarlos/FriendlyCashFlow.git
   cd FriendlyCashFlow/.docker
   ```
2. **Create the settings file** (`Copy-Item .env.example .env` on PowerShell).
   ``` shell
   cp .env.example .env
   ```
3. **Set `FCF_DB_PASSWORD`** in `.env`: at least 8 characters, letters and digits only, with upper case, lower case and digits.
4. **Start it.** The first run takes a few minutes.
   ``` shell
   docker compose up -d
   ```
5. **Open http://localhost:8080** and choose **Create account**.

No e-mail is ever sent, so a forgotten password cannot be recovered yet.

From the same `.docker` folder:

| To | Run |
| --- | --- |
| stop, keeping the data | `docker compose down` |
| start again | `docker compose up -d` |
| update | `git pull`, then `docker compose up -d --build` |
| read the logs | `docker compose logs -f` |

Settings in `.env`:

| Variable | What it is |
| --- | --- |
| `FCF_DB_PASSWORD` | Database password. Required. |
| `ACCEPT_EULA` | `Y` accepts the SQL Server license. |
| `FCF_PORT` | Port of the application. Default `8080`. |
| `FCF_ALLOW_REGISTRATION` | `false` blocks new accounts. Default `true`. |
| `FCF_TIME_ZONE` | Time zone of the server. Default `America/Sao_Paulo`. |

Back up both volumes: `db-data` (database) and `app-data` (the key that signs sessions and encrypts AI provider keys).

The SQL Server image is x86-64 only. On ARM, use an external SQL Server.

### With an existing SQL Server
From the root of the repository:

``` shell
docker build -f .docker/Dockerfile -t friendly-cash-flow .
docker run -d --name friendly-cash-flow -p 8080:8080 -v fcf-data:/data \
  -e ConnectionStrings__Default="Server=your-server;Database=FriendlyCashFlow;User Id=...;Password=...;TrustServerCertificate=True" \
  -e TZ=America/Sao_Paulo \
  friendly-cash-flow
```

The container serves plain HTTP on 8080. To publish it, use a proxy that terminates TLS and set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`.

## From the sources
- **Clone the repository**
   ``` shell
   git clone https://github.com/LeversonCarlos/FriendlyCashFlow.git
   ```
- **Run the API** (http://localhost:5080)
   ``` shell
   cd backend
   dotnet run --project src/CashFlow.Api
   ```
   In Development it creates the `FriendlyCashFlow` database on `(localdb)\MSSQLLocalDB` and a signing key in the local application data folder (`FriendlyCashFlow/development.key`).
- **Run the frontend** (http://localhost:4200)
   ``` shell
   cd frontend
   npm ci
   npm start
   ```

The API reference is at http://localhost:4200/docs. Existing data can be imported from a CSV in **Settings → Import and export**.

## Settings
In [`backend/src/CashFlow.Api/appsettings.json`](../backend/src/CashFlow.Api/appsettings.json). Two are required outside Development:

| Setting | Environment variable |
| --- | --- |
| Connection string | `ConnectionStrings__Default` |
| Signing and encryption key (random, 32 characters or more) | `Auth__JwtSecret`, or `Auth__JwtSecretFile` with the path of a file where the application creates one (`/data/session.key` in the Docker image) |

Changing the key ends every session, and AI provider keys have to be registered again.

Optional:
- **Database**: run the migrations on startup
- **Auth**: session lifetimes, password length, lockout and `Auth__AllowRegistration`
- **Assistant**: language model for statements (see below)
- **Audit**: `Audit__RetentionMonths`, how long changes can be undone. Default `12`, `0` for no limit. The record of who changed what is always kept
- **Compatibility**: `LegacyPasswordSalt` of version 6, and whether the legacy hash is kept in step
- **RateLimiting**: requests per minute, per user or token and on the sign-in routes
- **Cors**: allowed origins, when the frontend is hosted elsewhere

## Closing the registration
With `Auth__AllowRegistration=false` nobody can create an account. Existing users keep signing in and can still be invited to workspaces. Create your own account first.

## Language model (optional)
Statements are read by rules. When the rules do not understand a file, the user can ask a language model to read it, and the screen shows the host the text is sent to.

Each workspace configures its own in **Settings → Artificial intelligence**: provider (Google Gemini, DeepSeek, OpenAI or Anthropic), key and model. The key is validated, stored encrypted and never returned by the API.

To configure it for the whole installation:

| Setting | Environment variable |
| --- | --- |
| Base address of an OpenAI-compatible service | `Assistant__Endpoint` |
| Key | `Assistant__ApiKey` |
| Model | `Assistant__Model` |
| Allow workspaces to use any address, such as a local model | `Assistant__AllowCustomEndpoint`, default `false` |

With `AllowCustomEndpoint` the server calls addresses typed by users. Enable it only if you trust every workspace owner.

## Upgrading from version 6
Point `ConnectionStrings__Default` at the existing database and set `Compatibility__LegacyPasswordSalt` to the salt used by version 6. The `v6_*` tables are unchanged and the new ones are created beside them. Users keep their passwords, and their data becomes a workspace on the first sign-in.

## Hosting without Docker
Publish the API and copy the frontend build (`frontend/dist/friendly-cash-flow/browser`) into its `wwwroot`, or use the package attached to each GitHub release.

## Tests
``` shell
cd backend  && dotnet test            # unit tests, and integration tests against SQL Server
cd frontend && npm run lint:format && npm run i18n:check && npm test && npm run build
cd e2e      && npm ci && npm test     # needs the API and the frontend running
```

Integration tests create and drop `Tests_*` databases on LocalDB, or on the server in `FCF_TEST_SQLSERVER`.

Other scripts in `e2e/`:

| Script | What it does |
| --- | --- |
| `npm run showcase` | updates the pictures and animations of `.docs/images` (needs `ffmpeg`) |
| `npm run icons` | generates the icon files from `frontend/public/icons/icon.svg`, which must match `shared/logo.ts` |
| `npm run evidence` | builds the user guide in PDF under `e2e/evidence/` (not versioned), with the account set in `e2e/.env.local` (`FCF_EVIDENCE_EMAIL`, `FCF_EVIDENCE_PASSWORD`) |

## Workflows
| Workflow | When | What |
| --- | --- | --- |
| `pull-request.yml` | pull requests | backend and frontend build and tests, and a container started with its database |
| `release.yml` | pushes to `releases/v7` | versions the build (`v7.0.x`), creates the GitHub release, deploys to Azure with the `AZURE_*` secrets and opens a pull request into `main` |
| `codeql.yml` | pushes, pull requests, weekly | security analysis of C# and TypeScript |

Opening the pull request requires Settings → Actions → General → Workflow permissions → "Allow GitHub Actions to create and approve pull requests". Checks do not start by themselves on it: close and reopen it to run them.
