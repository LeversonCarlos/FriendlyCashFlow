# Cash Flow - Installation
[GoBack](../README.md)  

## Get started
Requirements: .NET SDK 10, Node 22 and a SQL Server (LocalDB is enough).

- **Clone this repo** to your local machine using 
   ``` shell
   git clone https://github.com/LeversonCarlos/FriendlyCashFlow.git
   ```
- **Run the API** on http://localhost:5080 with 
   ``` shell
   cd backend
   dotnet run --project src/CashFlow.Api
   ```
   In Development it creates the `FriendlyCashFlowV8` database on `(localdb)\MSSQLLocalDB` and signs sessions with a key that lasts until the restart.
- **Run the frontend** on http://localhost:4200 with 
   ``` shell
   cd frontend
   npm ci
   npm start
   ```
   It forwards `/api`, `/docs` and `/openapi` to the API.

Open http://localhost:4200, create an account and, if you have a history to bring, use **Importar** with a CSV in the layout that screen describes. The API reference is at http://localhost:4200/docs.

## Customize application settings
The settings are in [`backend/src/CashFlow.Api/appsettings.json`](../backend/src/CashFlow.Api/appsettings.json). Outside Development, two of them are required and neither has a default:

| Setting | Environment variable |
| --- | --- |
| Connection string | `ConnectionStrings__Default` |
| Key that signs the sessions (32 bytes or more, random) | `Auth__JwtSecret` |

The others have defaults:
- **Database**: whether the migrations run when the API starts
- **Auth**: session and refresh lifetimes, password length, lockout after failed attempts, whether new accounts can be created
- **Compatibility**: the password salt of version 6 (`LegacyPasswordSalt`), needed for accounts created there to sign in, and whether the old hash is kept in step
- **RateLimiting**: requests per minute, per user or token and on the sign-in routes
- **Cors**: origins allowed to call the API from a browser, when the frontend is served from somewhere else

## Coming from version 6
Point `ConnectionStrings__Default` at the database of version 6 and set `Compatibility__LegacyPasswordSalt` to the salt that version used. The `v6_*` tables are kept as they are and the new ones (`v8_*`) are created beside them. Each user keeps their password; on the first sign-in their data becomes a workspace.

## Serving everything from one process
Publish the API and copy the frontend build (`frontend/dist/friendly-cash-flow/browser`) into its `wwwroot`. The release workflow does exactly that for every `v8.*` tag and attaches the package to a GitHub release.

## Checking it
``` shell
cd backend  && dotnet test            # unit tests, and integration tests against SQL Server
cd frontend && npm run lint:format && npm run i18n:check && npm test && npm run build
cd e2e      && npm ci && npm test     # needs the API and the frontend running
```

The integration tests create and drop their own `Tests_*` databases on LocalDB, or on the server given in `FCF_TEST_SQLSERVER`.

`npm run evidence` in `e2e/` signs in with the account written in `e2e/.env.local` (`FCF_EVIDENCE_EMAIL`, `FCF_EVIDENCE_PASSWORD`), takes a picture of every screen and builds the user guide as a PDF under `e2e/evidence/`. That folder is never committed: the pictures show the data of whoever ran the capture.

## Automation
| Workflow | When | What |
| --- | --- | --- |
| `ci.yml` | pull requests, and pushes to `master` and `v8` | backend build and tests, frontend formatting, dictionaries, tests and build, then the end-to-end journey |
| `release.yml` | a `v8.*` tag | packages the API with the frontend inside and attaches it to a GitHub release |
| `codeql.yml` | pushes, pull requests, weekly | security analysis of the C# and TypeScript |
| `dependabot.yml` | weekly | grouped updates for NuGet, npm and the actions |
