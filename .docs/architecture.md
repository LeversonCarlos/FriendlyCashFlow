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
| [`e2e/`](../e2e) | Playwright: the journey of a new user, run by hand with `npm test` against the API and the frontend started from the sources, and the scripts that take the pictures, the animations and the icons of the README |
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
Angular Material supplies the controls; the look (tokens, the band of a screen, the lists by day)
is ours, and every screen follows the [design system](./design-system.md).
ECharts draws the charts, each with a legend, a tooltip and the same numbers as a table.

* **Languages**: pt-BR and en-US, in `public/i18n`. `npm run i18n:check` fails the build when
  the two dictionaries differ in keys or placeholders, or when a text is missing or unused.
  The API answers in the language of `Accept-Language`.
* **PWA**: installable, and the shell opens from cache. API answers are sent with
  `Cache-Control: no-store` and the service worker does not keep them: money figures are never
  shown from a cache, so the application needs the server to show data.
* **Keyboard**: `D`, `R` and `T` record an expense, an income or a transfer from any screen.

## Keeping the database of version 6

The first question of this rewrite was whether to keep the schema. It was kept.

* The `v6_*` tables (accounts, categories, entries, patterns, recurrences, balances, users) are
  mapped as they are, with their column types, soft-delete flag and precomputed balances.
  Version 7 writes what version 6 expects to read, including the balance rows and the hour the
  old version stores on a due date.
* Everything new is additive, in tables of its own (no prefix): workspaces and members, credentials in the new
  hash, refresh tokens, API tokens, category budgets, what is known of statements and the audit
  log. The old version does not know they exist.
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

## A currency per workspace

A workspace is kept in one currency. A new one starts in the currency of the language it was
created in, its owner can change it, and changing converts nothing: it only says how amounts read.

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
* Credit card invoices, paid as one payment, and checked against the statement of the bank (CSV,
  OFX, PDF or text). What a description of the statement means is learned from what was recorded
  and can be written as rules, by amount and day of the week. A statement of another month or
  card is told by the due date it prints, the days of its purchases, the digits of the card
  (learned as well) and what each card has recorded; the person is asked before it is compared.
* A budget ceiling per category, with a suggestion from the average of the last twelve months.
* Reports: cash flow, categories with drill-down, net worth, commitments ahead.
* Insights computed on the server: overdue bills, spending above the average.
* Suggestions while typing a description, from what was recorded before.
* Workspaces shared between people, API tokens, audit log.
* Two languages, light and dark appearance, a layout for the phone, installation as an app.

## What could come next

In rough order of value for a household:

1. Savings goals, shown next to the budget.
2. Attaching a receipt to an entry.
3. Reminders of bills about to fall due (e-mail or push through the PWA).
4. Two-factor sign-in and passkeys.
5. An MCP server in front of the API, so an AI assistant can use it without custom glue.
