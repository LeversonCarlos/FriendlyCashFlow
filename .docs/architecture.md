# Architecture and decisions
[GoBack](../README.md)

## Overview

```mermaid
flowchart LR
  person([Person]) --> spa[Angular 22 PWA]
  agent([Program or AI agent]) -->|personal access token| api
  spa -->|session token, refresh cookie| api[CashFlow.Api<br/>Minimal APIs /api/v1]
  api --> app[CashFlow.Application<br/>commands, queries, pipeline]
  app --> domain[CashFlow.Domain<br/>entities and rules]
  app --> infra[CashFlow.Infrastructure<br/>EF Core, hashing, tokens]
  infra --> db[(SQL Server<br/>v6_* tables kept, new tables added beside them)]
  legacy[Version 6, v6.* tags] -.-> db
```

## Folders
| Folder | Content |
| --- | --- |
| [`backend/`](../backend) | The API: `CashFlow.Domain`, `.Application`, `.Infrastructure`, `.Api`, and their tests |
| [`frontend/`](../frontend) | The Angular application (PWA, pt-BR and en-US) |
| [`e2e/`](../e2e) | Playwright: the end-to-end journey (`npm test`) and the scripts for pictures and icons |
| [`.docker/`](../.docker) | Dockerfile and docker compose |
| [`.github/`](../.github) | Workflows: pull request checks, release and security analysis |
| [`.docs/`](.) | Documentation |

## Backend

| Project | Holds | Depends on |
| --- | --- | --- |
| `CashFlow.Domain` | Entities, rules, domain errors | nothing |
| `CashFlow.Application` | One folder per subject (Entries, Accounts, Budgets, Insights...). Each use case is a command or a query with its handler and validator | Domain |
| `CashFlow.Infrastructure` | EF Core mapping, migrations, password hashing, tokens | Application |
| `CashFlow.Api` | Endpoints, authentication, rate limiting, security headers, OpenAPI | Application, Infrastructure |

Requests go through an in-house dispatcher with this pipeline:

1. **Authorization**: required role (`[RequireRole]`) and whether API tokens may call it
   (`[InteractiveOnly]`).
2. **Validation**: one message per field.
3. **Unit of work**: one transaction per command, including balances and audit log.

Errors are `application/problem+json` (RFC 9457) with a stable `code`.

## Frontend

Angular 22, standalone components, signals, zoneless, one lazy chunk per screen. Angular Material
for the controls, ECharts for the charts, and the [design system](./design-system.md) for the
screens.

* **Languages**: pt-BR and en-US, in `public/i18n`. `npm run i18n:check` fails the build on
  missing or unused keys. The API follows `Accept-Language`.
* **PWA**: installable, with the shell cached. API responses are never cached (`no-store`), so
  showing data requires the server.
* **Keyboard**: `D`, `R` and `T` open a new expense, income or transfer from any screen.

## Database of version 6

The schema was kept:

* The `v6_*` tables are mapped as they are, including soft delete, precomputed balances and the
  hour version 6 stores on due dates.
* New tables have no prefix and are unknown to version 6: workspaces and members, credentials,
  refresh tokens, API tokens, budgets, statement rules and audit log.
* Passwords are verified against the new hash or, on the first sign-in, against the legacy one,
  and then upgraded. `Compatibility:SyncLegacyPasswordHash` keeps the legacy hash in step, so the
  same password still opens version 6.

The mapping is covered by tests, but version 6 has not been run against a database written by
version 7.

## Workspaces

Version 6 separated data by `ResourceID`. That is now the workspace: a person can belong to
several and share them, by an invitation link, as owner, editor or viewer.

The database context filters every entity by the current workspace and refuses to save rows of
another one, so queries do not need their own `WHERE`. All workspaces share one database: a
database per tenant would only pay off with much larger tenants.

Each workspace has one currency. Changing it converts nothing, only the way amounts are displayed.

## Security

OWASP ASVS was used as the checklist.

* **Passwords**: PBKDF2-SHA256, 600,000 iterations, per-user salt, lockout after repeated
  failures.
* **Sessions**: 15-minute signed token kept in memory, renewed by a rotating refresh token in an
  `HttpOnly`, `SameSite=Strict` cookie scoped to the auth routes and stored hashed. Reusing a
  rotated token ends the session.
* **API tokens**: shown once, stored hashed, bound to one workspace, read-only or read-write,
  with an expiry. No access to people, passwords, tokens or imports.
* **Invitations**: valid only for the invited e-mail, once, for 7 days. The token goes after the
  `#` of the link, which browsers do not send to the server, and is stored encrypted so the owner
  can copy the link again. The invitations of an owner end when they leave the workspace or the
  role.
* **Transport and browser**: HSTS and HTTPS redirection outside development, Content Security
  Policy per area (API, application, API reference), no framing, `nosniff`, no referrer,
  restrictive permissions policy, CORS limited to the configured origins.
* **Abuse**: rate limiting per caller, stricter on the auth routes, and import size limits.
* **Traceability**: every change is in the audit log, with the person or token that made it.
* **Secrets**: none in the repository. The signing key and the connection string come from the
  environment.
* **Pipeline**: CodeQL on every change and weekly.

## Roadmap

1. Savings goals, beside the budget
2. Receipts attached to entries
3. Reminders of upcoming bills, by e-mail or push
4. Two-factor sign-in and passkeys
5. MCP server over the API
