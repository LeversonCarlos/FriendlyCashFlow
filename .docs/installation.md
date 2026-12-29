# Cash Flow - Installation
[GoBack](../README.md)  

## What you need
Which tools depends on how you want to run it. With Docker, the first two are enough.

| Tool | Needed for | Where to get it | To check it is there |
| --- | --- | --- | --- |
| Git | getting the sources | https://git-scm.com/downloads | `git --version` |
| Docker, with Compose | running with Docker | [Docker Desktop](https://docs.docker.com/get-started/get-docker/) on Windows and macOS (Compose comes with it); on Linux, [Docker Engine](https://docs.docker.com/engine/install/) and its Compose plugin | `docker compose version` |
| .NET SDK 10 | running from the sources | https://dotnet.microsoft.com/download/dotnet/10.0 | `dotnet --version` |
| Node.js 22 | running from the sources | https://nodejs.org/en/download | `node --version` |
| SQL Server | running from the sources | [Express or Developer edition](https://www.microsoft.com/sql-server/sql-server-downloads), both free; LocalDB, which comes with Visual Studio, is enough | |

Without Git, the sources can also be downloaded as a zip from the **Code** button of the repository on GitHub.

## With Docker
The application and a SQL Server of its own (Express edition) come up together.

1. **Get the sources.**
   ``` shell
   git clone https://github.com/LeversonCarlos/FriendlyCashFlow.git
   cd FriendlyCashFlow/.docker
   ```
2. **Make your settings file** from the example. On Windows PowerShell the command is `Copy-Item .env.example .env`.
   ``` shell
   cp .env.example .env
   ```
3. **Choose the database password**: open `.env` in any editor and fill in `FCF_DB_PASSWORD`. SQL Server asks for at least 8 characters with upper case, lower case and digits; use letters and digits only. Nothing else in the file has to change.
4. **Bring it up**, with Docker running. The first time takes a few minutes: the image is built and SQL Server is downloaded.
   ``` shell
   docker compose up -d
   ```
5. **Open http://localhost:8080 and create the first account**: **Create account** on the sign-in screen asks for a name, an e-mail and a password, and you are in.

There is no account that comes with the installation and no mail is sent (the e-mail is only the name you sign in with), so there is no mail server to set up; for the same reason a forgotten password cannot be recovered by mail yet. The workspace starts with a wallet and a checking account, in the currency of your language.

Later on, from the same `.docker` folder:

| To | Run |
| --- | --- |
| stop it, keeping the data | `docker compose down` |
| start it again | `docker compose up -d` |
| update to the newest version | `git pull`, then `docker compose up -d --build` |
| see what the application is saying | `docker compose logs -f` |

What `.env` holds:

| Variable | What it is |
| --- | --- |
| `FCF_DB_PASSWORD` | Password of the database, used only between the two containers. Required. |
| `ACCEPT_EULA` | `Y` accepts the license of SQL Server, which the database container asks for. |
| `FCF_PORT` | Port of the machine where the application answers. Default `8080`. |
| `FCF_ALLOW_REGISTRATION` | `false` closes the creation of new accounts. Default `true`. |
| `FCF_TIME_ZONE` | Where "today" is decided. Default `America/Sao_Paulo`. |

Two volumes keep what must survive: `db-data` (the database) and `app-data` (the key the application made for itself on the first start, which signs the sessions and protects the keys of AI providers it stores). Back up both.

The SQL Server image is built for x86-64 only. On an ARM machine, use a SQL Server you have somewhere else, as below.

### The image alone, with a SQL Server you already have
From the root of the repository, because the image is made of `backend` and `frontend`:

``` shell
docker build -f .docker/Dockerfile -t friendly-cash-flow .
docker run -d --name friendly-cash-flow -p 8080:8080 -v fcf-data:/data \
  -e ConnectionStrings__Default="Server=your-server;Database=FriendlyCashFlow;User Id=...;Password=...;TrustServerCertificate=True" \
  -e TZ=America/Sao_Paulo \
  friendly-cash-flow
```

What stays out of the build is listed in `.docker/Dockerfile.dockerignore`, which BuildKit reads (the builder of Docker since version 23).

The container speaks plain HTTP on 8080. To publish it, put it behind a proxy that terminates TLS and set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, so that the application knows the original request was HTTPS.

## From the sources
You need the .NET SDK 10, Node.js 22 and a SQL Server from [the table above](#what-you-need).

- **Clone this repo** to your local machine using 
   ``` shell
   git clone https://github.com/LeversonCarlos/FriendlyCashFlow.git
   ```
- **Run the API** on http://localhost:5080 with 
   ``` shell
   cd backend
   dotnet run --project src/CashFlow.Api
   ```
   In Development it creates the `FriendlyCashFlow` database on `(localdb)\MSSQLLocalDB` and signs sessions with a key it makes on the first start and keeps in the profile of whoever runs it (`FriendlyCashFlow/development.key` under the local application data folder).
- **Run the frontend** on http://localhost:4200 with 
   ``` shell
   cd frontend
   npm ci
   npm start
   ```
   It forwards `/api`, `/docs` and `/openapi` to the API.

Open http://localhost:4200, create an account (it is ready at once: nothing is mailed) and, if you have a history to bring, use **Importar** with a CSV in the layout that screen describes. The API reference is at http://localhost:4200/docs.

## Customize application settings
The settings are in [`backend/src/CashFlow.Api/appsettings.json`](../backend/src/CashFlow.Api/appsettings.json). Outside Development, two of them are required and neither has a default:

| Setting | Environment variable |
| --- | --- |
| Connection string | `ConnectionStrings__Default` |
| Key that signs the sessions and protects what is stored encrypted (32 characters or more, random) | `Auth__JwtSecret`, or `Auth__JwtSecretFile` with the path of a file where the installation keeps a key it makes for itself (the Docker image sets it to `/data/session.key`) |

Changing that key ends every session and makes the stored keys of AI providers unreadable: they have to be registered again.

The others have defaults:
- **Database**: whether the migrations run when the API starts
- **Auth**: session and refresh lifetimes, password length, lockout after failed attempts, and `Auth__AllowRegistration`
- **Assistant**: the language model that reads statements on request (see below)
- **Audit**: for how many months the audit trail keeps what an undo needs, `Audit__RetentionMonths`, default `12`; `0` keeps it forever. Who did what and when is never removed. Once a day the before and after of what is older are deleted, and a longer limit set later does not bring them back
- **Compatibility**: the password salt of version 6 (`LegacyPasswordSalt`), needed for accounts created there to sign in, and whether the old hash is kept in step
- **RateLimiting**: requests per minute, per user or token and on the sign-in routes
- **Cors**: origins allowed to call the API from a browser, when the frontend is served from somewhere else

## Keeping an installation to yourself
The sources are open and whoever hosts them has everything. A published installation does not have to be open to the world, though: with `Auth__AllowRegistration=false` nobody can create an account, the sign-in screen says so and points to this repository, and the people who already have an account keep signing in. Create your account first, then close the door. Inviting someone into a workspace still works for people who already have an account.

## A language model, optional
The application reads card statements by rules. When the rules do not understand a bank's file, a language model can read it instead, and only when the person asks for it on the screen, which names the host the text is sent to.

Each workspace sets its own in **Settings → Artificial intelligence**: the owner chooses a provider (Google Gemini, DeepSeek, OpenAI or Anthropic), pastes a key created at that provider and picks a model. The key is checked with the provider before it is stored, kept encrypted in the database, and never returned by the API: the screen shows only the host, the model, the last characters of the key and the day it was registered.

For the whole installation instead of per workspace:

| Setting | Environment variable |
| --- | --- |
| Base address of a service that speaks OpenAI's chat protocol | `Assistant__Endpoint` |
| Its key | `Assistant__ApiKey` |
| The model | `Assistant__Model` |
| Let owners point their workspace at any address (a local model, for instance) | `Assistant__AllowCustomEndpoint`, default `false` |

`AllowCustomEndpoint` makes the server call an address a person typed. Turn it on only where every owner is someone you trust, such as your own machine or home server.

## Coming from version 6
Point `ConnectionStrings__Default` at the database of version 6 and set `Compatibility__LegacyPasswordSalt` to the salt that version used. The `v6_*` tables are kept as they are and the new ones, which carry no prefix, are created beside them. Each user keeps their password; on the first sign-in their data becomes a workspace.

## Serving everything from one process
Publish the API and copy the frontend build (`frontend/dist/friendly-cash-flow/browser`) into its `wwwroot`. The release workflow does exactly that for every version tag (`v7.0.0`) and attaches the package to a GitHub release.

## Checking it
``` shell
cd backend  && dotnet test            # unit tests, and integration tests against SQL Server
cd frontend && npm run lint:format && npm run i18n:check && npm test && npm run build
cd e2e      && npm ci && npm test     # needs the API and the frontend running
```

The integration tests create and drop their own `Tests_*` databases on LocalDB, or on the server given in `FCF_TEST_SQLSERVER`.

`npm run showcase` in `e2e/` records a made-up household through the API, takes the pictures of the README, films a minute of use on a phone (`phone-tour.gif`, the animation at the top) and joins the pictures into `tour.gif`; the two animations need `ffmpeg` on the PATH. All of it goes to `.docs/images` and is committed: nothing in it is real.

`npm run icons` in `e2e/` draws every icon file (the favicon, the icons of the installed application and the one Apple devices use) from the one drawing, `frontend/public/icons/icon.svg`. Run it after changing that drawing, and keep `shared/logo.ts` equal to it: the script refuses to go on when they differ.

`npm run evidence` in `e2e/` signs in with the account written in `e2e/.env.local` (`FCF_EVIDENCE_EMAIL`, `FCF_EVIDENCE_PASSWORD`), takes a picture of every screen and builds the user guide as a PDF under `e2e/evidence/`. That folder is never committed: the pictures show the data of whoever ran the capture.

## Automation
| Workflow | When | What |
| --- | --- | --- |
| `pull-request.yml` | every pull request | backend build and tests, frontend formatting, dictionaries, tests and build, the container built and started with its database |
| `release.yml` | every push to the release branch (`releases/v7`) | numbers the version by the run (`v7.0.x`), packages the API with the frontend inside, attaches it to a GitHub release and publishes it to the web app on Azure with the `AZURE_*` secrets of the repository; once the web app answers, opens the pull request of the branch into `main`, which waits for a person to approve and merge it |
| `codeql.yml` | pushes, pull requests, weekly | security analysis of the C# and TypeScript |

For the release to open that pull request, the repository has to let workflows create one:
Settings → Actions → General → Workflow permissions → "Allow GitHub Actions to create and approve
pull requests". The workflow only creates it; it never approves or merges. A pull request opened
this way does not start `pull-request.yml` or `codeql.yml` by itself: closing and reopening it does.

GitHub reads workflows only from `.github/workflows`, so they stay there; the files of the container live in `.docker`.
