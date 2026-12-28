# Architecture and decisions

Friendly Cash Flow is a cash book for a family or a small business. Version 7 keeps that scope:
few concepts (accounts, categories, entries, transfers, what repeats), one screen per question
a person actually asks, and nothing that needs an accountant to operate.

## The picture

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

## What is where
| Folder | What it is |
| --- | --- |
| [`backend/`](../backend) | The API: `CashFlow.Domain`, `.Application`, `.Infrastructure`, `.Api`, and their tests |
| [`frontend/`](../frontend) | The Angular application (PWA, pt-BR and en-US) |
| [`e2e/`](../e2e) | Playwright: the journey of a new user, which every pull request runs against the API and the frontend started from the sources, and the scripts that take the pictures, the animations and the icons of the README |
| [`.docker/`](../.docker) | The Dockerfile and the docker compose that brings the application up with a database of its own |
| [`.github/`](../.github) | The workflows: checks on every push, the release package, security analysis and dependency updates |
| [`.docs/`](.) | [Installation](./installation.md), this page, [the API for programs and AI agents](./api-for-agents.md), the [history](./history.md), the [changelog](./changelog.md) and the pictures of the README |

## Backend

Four projects, with dependencies pointing inwards.

| Project | Holds | Depends on |
| --- | --- | --- |
| `CashFlow.Domain` | Entities, value rules, domain errors. No framework. | nothing |
| `CashFlow.Application` | One folder per subject (Entries, Accounts, Budgets, Insights...). Each use case is a command or a query with its handler and validator. | Domain |
| `CashFlow.Infrastructure` | EF Core mapping of the legacy schema, migrations of the new tables, password hashing, token issuing. | Application |
| `CashFlow.Api` | Endpoints, authentication, rate limiting, security headers, OpenAPI. Endpoints only translate HTTP to a command or query. | Application, Infrastructure |

A request goes through a small in-house dispatcher instead of a library. Its pipeline is the
place where the cross-cutting rules live, in this order:

1. **Authorization**: the role the use case requires (`[RequireRole]`) and whether a token may
   call it at all (`[InteractiveOnly]`).
2. **Validation**: the validator of the request, answering with one message per field.
3. **Unit of work**: one transaction per command; balances and the audit log are written with it.

Errors leave as `application/problem+json` (RFC 9457) with a stable `code`, so a client never
has to parse a sentence.

## Frontend

Angular 22 with standalone components, signals, no zone and one lazy chunk per screen.
Angular Material supplies the controls; the look (tokens, panels, the ledger) is ours.
ECharts draws the charts, each with a legend, a tooltip and the same numbers as a table.

* **Languages**: pt-BR and en-US, in `public/i18n`. `npm run i18n:check` fails the build when
  the two dictionaries differ in keys or placeholders, or when a text is missing or unused.
  The API answers in the language of `Accept-Language`.
* **PWA**: installable, and the shell opens from cache. API answers are sent with
  `Cache-Control: no-store` and the service worker does not keep them: money figures are never
  shown from a cache, so the application needs the server to show data.
* **Keyboard**: `N` records an entry from any screen.

## Keeping the database of version 6

The first question of this rewrite was whether to keep the schema. It was kept.

* The `v6_*` tables (accounts, categories, entries, patterns, recurrences, balances, users) are
  mapped as they are, with their column types, soft-delete flag and precomputed balances.
  Version 7 writes what version 6 expects to read, including the balance rows and the hour the
  old version stores on a due date.
* Everything new is additive, in tables of its own (no prefix): workspaces and members, credentials in the new
  hash, refresh tokens, API tokens, category budgets and the audit log. The old version does not
  know they exist.
* A password typed in version 7 is verified against the new hash or, the first time, against
  the legacy one, and then upgraded. `Compatibility:SyncLegacyPasswordHash` keeps the legacy
  hash in step so that the same password still opens version 6.

Going back to version 6 therefore loses only what version 6 never had (budgets, tokens,
audit). This was designed and is covered by tests of the mapping; version 6 itself (its
sources are in the history of this repository, under the `v6.*` tags) has not been run against
a database written by version 7 yet.

For starting from a history kept elsewhere there is the CSV import, with a dry run that reports
what would be created before anything is written, and the export in the same layout.

## One database, many workspaces

Version 6 already separated data by `ResourceID`. Version 7 gives that a name, the workspace,
and lets a person belong to several (the home, the shop) and share one with other people as
owner, editor or viewer.

Separation does not depend on each query remembering a `WHERE`: the database context filters
every entity by the workspace of the caller, and refuses to save a row that belongs to another.
One database for everyone is the right size for this product: simple to host and to back up.
A separate database per tenant would only pay off with tenants large enough to need it.

## A currency per workspace, and the indices that come with it

A workspace is kept in one currency. A new one starts in the currency of the language it was
created in, its owner can change it, and changing converts nothing: it only says how amounts read
and which indices the reports compare them with.

Inflation and the reference rate are not tied to a country in the code. `IEconomicIndexSource`
(Application) is the contract: a source says which currency it speaks of, names the index it has
for prices and for the reference rate (either may be missing), and fetches the monthly readings.
Infrastructure brings two, `BrazilIndexSource` (IPCA and CDI, from the Banco Central do Brasil) and
`UnitedStatesIndexSource` (CPI-U from the Bureau of Labor Statistics and the average rate of the
Treasury bills), both public and without a key. Only the sources of currencies some workspace uses
are ever asked, once a day, and what they answer is kept in `IndexRates`. To cover another
currency, write a class for it and register it beside those two in `DependencyInjection`; the
reports, the API and the screens take its name from there. Without a source the reports simply
come without the corrected amounts.

## Security

Built to the usual secure-development practice (OWASP ASVS as the checklist):

* **Passwords**: PBKDF2-SHA256, 600,000 iterations, per-user salt. Lockout after repeated
  failures.
* **Sessions**: a 15-minute signed token held in memory by the page, renewed through a rotating
  refresh token that lives in an `HttpOnly`, `SameSite=Strict` cookie scoped to the auth routes
  and stored hashed. Reusing a rotated token ends the session.
* **API tokens**: shown once, stored hashed, bound to one workspace, read-only or read-write,
  with an expiry. They can never manage people, passwords, tokens or imports, nor list the
  members of the workspace.
* **Transport and browser**: HSTS and HTTPS redirection outside development, a Content
  Security Policy for each area (API, application, API reference), no framing, `nosniff`, no
  referrer, a closed permissions policy, CORS limited to the configured origins.
* **Abuse**: rate limiting per caller, tighter on the auth routes; limits on the size of an
  import.
* **Traceability**: every change is written to the audit log with who (person or token) and what.
* **Secrets**: none in the repository. The signing key and the connection string come from the
  environment; development generates a key that lasts until the restart.
* **Pipeline**: CodeQL on every change and weekly, Dependabot for the three package sets.

## What was added to the product

* Bulk editing: select entries, change category, account, date, description or value in one
  transaction, with a preview.
* A month statement with a running balance, and a search across months.
* A budget ceiling per category, with a suggestion from the average of the last six months.
* Reports: cash flow, categories with drill-down, net worth, commitments ahead.
* Insights computed on the server: overdue bills, spending above the average, savings rate.
* Suggestions while typing a description, from what was recorded before.
* Workspaces shared between people, API tokens, audit log.
* Two languages, light and dark appearance, a layout for the phone, installation as an app.

## What could come next

In rough order of value for a household:

1. Bank statement import (OFX and the CSV of the main banks) with matching against what is
   already recorded.
2. Credit card invoices as a first-class thing: closing day, invoice total, paying the invoice.
3. Savings goals, shown next to the budget.
4. Attaching a receipt to an entry.
5. Reminders of bills about to fall due (e-mail or push through the PWA).
6. Two-factor sign-in and passkeys.
7. An MCP server in front of the API, so an AI assistant can use it without custom glue.
