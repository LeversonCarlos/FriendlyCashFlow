# API for programs and AI agents
[GoBack](../README.md)

Friendly Cash Flow keeps the income, expenses, accounts and credit cards of a household or a small
business. With this API a program or an AI agent can answer questions about that data ("how much did
we spend on groceries this year?"), record entries, check a credit card statement and organize
categories, always on behalf of the owner of the token.

It is the same API used by the application, under `/api/v1`. This guide explains what each call is
for and when to use it. The fields of each call are listed at `/docs` (OpenAPI document at
`/openapi/v1.json`).

## How to work

1. Call `GET /me` to know the workspace, its currency and whether the token can write.
2. Call `GET /accounts` and `GET /categories`, and keep the ids: every other call refers to them.
3. To answer a question, use [Reading](#reading) for entries and balances, and [Reports](#reports)
   for totals over time. Do not add up pages of entries when a report has the total.
4. Before recording, look for the description in `GET /patterns` to reuse its category, and in
   `GET /entries` to avoid duplicates.
5. Before changing or deleting several records, show the user what will change and wait for an
   answer.
6. Send the headers of [Operations](#operations) in every call that writes, so the user can review
   and undo the work as a whole.

## Token

It identifies the program and limits what it can do. It is created by the user in **Settings → API tokens**, with a permission (read only, or read and write) and an
expiry (30, 90 or 365 days, or none). The secret starts with `fcf_`, is shown once, belongs to one
workspace and can be revoked at any time.

```shell
curl -H "Authorization: Bearer fcf_..." https://your-host/api/v1/dashboard
```

| | Read-only | Read-write |
| --- | --- | --- |
| Read accounts, categories, entries, budgets, reports, dashboard, invoices | yes | yes |
| Record, change and delete entries and transfers, including bulk changes | no | yes |
| Change accounts, categories, budgets and recurrences | no | yes |
| Pay an invoice; read, reconcile and apply a statement | no | yes |
| Read the language model in use (`GET /assistant`: host and model, never the key) | yes | yes |
| People, invitations, passwords, tokens, import, audit log, undo, language model settings | never | never |

A call the token cannot make returns `403`: tell the user, do not retry. Over the rate limit the API
returns `429` with the code `too_many_requests`: wait for the seconds in `Retry-After`. Changes are recorded in the audit log under the
name of the token.

## Operations

An operation groups all the calls of one task, such as "December invoice". The user finds it in
**Settings → Audit log** with its description and can undo everything at once. Use one id per task
and send these headers in every call that writes:

| Header | Value |
| --- | --- |
| `X-Operation-Id` | 1 to 64 characters (`A-Z a-z 0-9 . _ -`). Changes with the same id are one operation. Without it, each call is its own operation. The id is returned in the same response header. |
| `X-Operation-Note` | Description, up to 200 characters, percent-encoded when not ASCII. |

```shell
curl -X POST https://your-host/api/v1/entries \
  -H "Authorization: Bearer fcf_..." \
  -H "X-Operation-Id: invoice-2026-12" -H "X-Operation-Note: December%20invoice" \
  -H "Content-Type: application/json" -d '{ "type": "expense", "text": "Groceries", "value": 182.40, "dueDate": "2026-12-27", "accountId": 12 }'
```

Undo belongs to the signed-in owner, never to a token. If something went wrong, give the user the
operation id. The calls behind that screen are:

* `GET /workspace/audit/operations` lists the operations.
* `GET /workspace/audit` filters by `operationId`, `actor`, `tokenId`, `entity`, `entityId` or dates.
* `POST /workspace/audit/undo` reverts `{ "operationId": "..." }` or `{ "ids": [...] }`, with
  `dryRun: true` for a preview.

A record changed again afterwards is reported as a conflict and left as it is. Changes to accounts
and categories are logged but cannot be undone. Records older than the retention (12 months by
default) have `undoable: false` and are reported as `notUndoable`.

## Reading

| Call | What it is for |
| --- | --- |
| `GET /me` | Who the token acts for, its permissions and the currency of the workspace. First call of any session |
| `GET /accounts` | Wallets, bank accounts, cards and investments, with their current balance. Gives the `accountId` used everywhere |
| `GET /categories` | Category tree of income and expenses. Gives the `categoryId`. Prefer an existing category to creating one |
| `GET /dashboard` | Current situation: balances today and at the end of the month, overdue and upcoming entries, balance per day for the next 30 days (`ahead`) and `budget`. Use it for "how are we doing?" and "what is due?" |
| `GET /insights/month` | Summary of one month: indicators, top expenses, budget and insights. Use it to explain a month |
| `GET /entries/month?year=2026&month=12` | Statement of a month, entry by entry, with the running balance. Use it to list or review a month. Repeat `accountIds=` to filter by account. Entries of inactive accounts are listed (`accountActive` false) but not counted |
| `GET /entries?text=...` | Search across all months, paged. Use it to find an entry, check for duplicates or get the ids for a bulk change. `text` matches words; repeat `texts=` for exact descriptions, `accountIds=` and `categoryIds=` for accounts and categories (`0` is "no category") |
| `GET /entries/facets?text=...` | How the results of a search are distributed: counts per account, category and description (`texts`, up to 200), plus `paid` and `pending`. Use it to narrow a search that returns too much. Each list ignores its own filter |
| `GET /patterns?type=expense&text=...` | Category and account usually given to a description. Use it before recording, to follow the habits of the user. `usualValue` is present when the last three entries have the same value |

## Recording

An entry is one expense or income on one account. It is `paid` when the money has already moved, and
open when it is still due. Only the fields without a sensible default are required: ask the user for
what you do not know instead of guessing the account or the value.

```http
POST /api/v1/entries
Content-Type: application/json

{
  "type": "expense",
  "text": "Groceries",
  "value": 182.40,
  "dueDate": "2026-12-27",
  "accountId": 12,
  "categoryId": 34,
  "paid": true
}
```

* `value` is always positive; `type` (`expense` or `income`) defines the sign.
* Dates are `yyyy-MM-dd`.

| Call | What it is for |
| --- | --- |
| `POST /entries` | Records one expense or income |
| `POST /entries/batch` | Records several at once, such as a list sent by the user. If one is invalid, none is saved |
| `PUT /entries/{id}` | Corrects an entry. With `scope=future`, also the next open ones of its series |
| `DELETE /entries/{id}` | Deletes an entry recorded by mistake |
| `POST /entries/bulk-update`, `POST /entries/bulk-delete` | Change or delete many entries by id, such as moving a description to another category. All or nothing |
| `POST /transfers` | Moves money between two accounts of the workspace. Use it instead of an expense and an income, which would distort the reports |

### Recurrences

A series repeats an entry: installments of a purchase, with a number of occurrences, or a recurring
bill such as rent, without an end. The next entries are created open, so forecasts include them. Use
a series instead of recording the same bill every month.

* **Create**: `recurrence` on an entry (`{ "type": "monthly", "count": 10, "splitTotal": true }`) creates a
  series. `count: 0` is a series without an end and requires a category. Its entries have
  `recurrenceId`, `recurrenceItem` and, when the series has an end, `recurrenceTotal`.
* **Find**: `GET /recurrences` lists the active series, and `GET /recurrences/ended?skip=0&take=20&text=...`
  the ended ones.
* **Change** a price, a day or the number of installments: `PUT /recurrences/{id}` changes the open
  entries of a series: `count` (`0` removes the end),
  `value`, `text`, `categoryId`, `accountId` and `dueDate` (of the first open entry; the others
  follow). Paid entries are never changed. An ended series that loses its end continues from the
  current month.
* **End** a cancelled subscription: `POST /recurrences/{id}/end` deletes the unpaid entries from today on. Overdue ones are kept.
* **Suggest**: `GET /recurrences/suggestions` lists bills found in at least 10 of the last 12 months that are not
  a series without end. `POST /recurrences/suggestions/{patternId}` turns one into a series, kept
  scheduled three months ahead.

## Credit cards

A credit card is an account of type `creditCard` with a `dueDay` and, ideally, a `closingDay`. An
invoice is everything due on the card in a month, and paying it is a transfer from another account.
When that account is also a card, the payment becomes an entry on the invoice of the card that paid.

| Call | What it does |
| --- | --- |
| `GET /accounts/{id}/invoices?year=2026` | Invoices of a year: total, paid, open and status. Use it to find what is still to be paid |
| `GET /accounts/{id}/invoices/2026/12` | One invoice with its purchases and payments |
| `POST /accounts/{id}/invoices/2026/12/pay` | Records the payment, which no bank receives. `{ "fromAccountId": 3 }` pays the open amount; `amount` and `date` are optional |

### Reconciling a statement

Compares the statement issued by the bank with what is recorded on the invoice, to find missing
purchases, wrong amounts and entries that do not belong there. Use it when the user sends the
statement file or its text. There are three calls, and only the last one writes: show the user the
result of the second one before sending the third.

1. **Parse** turns the file into lines: `POST /statements/parse`, with JSON `{ "text": "...", "year": 2026, "month": 12 }`,
   `multipart/form-data` with a `file` (CSV, OFX, TXT or PDF, up to 5 MB), or the file as the body
   with `?year=&month=`. `year` and `month` identify the invoice, and give the year to `dd/mm`
   dates when no due date is printed.

   Each line has `date`, `description`, `amount` (positive for charges, negative for credits),
   `kind` (`purchase`, `refund`, `payment`), `installment` and `card` (last four digits), when
   printed. `dueDate` is the printed one.

   `"assisted": true` (or `?assisted=true` with a file) uses the language model of the workspace
   instead of the rules, and returns `format: "assistant"`. Use it when the rules return no lines,
   and tell the user that the text is sent to the host in `GET /assistant`. Without a model, it
   returns a validation error on `assisted`.

2. **Reconcile** compares the lines with the invoice and suggests what to do with each one:
   `POST /statements/reconcile` with `{ accountId, year, month, lines, dueDate }`.
   Every line returns a `decision`, ready to be sent back, and a status:

   | Status | Meaning |
   | --- | --- |
   | `matched` | the entry was found; includes what would change |
   | `new` | not recorded; includes a suggested description, category and confidence |
   | `ambiguous` | several entries match: choose one |
   | `elsewhere` | purchase of another card (`owner`), with its `entry` when recorded; do not create it here |
   | `ignored` | payment of the previous invoice |

   `missing` lists the entries of the invoice that are not on the statement.

   `doubt` means that the statement may not belong to that invoice. In `reason`, `otherInvoice` suggests
   another `accountId`, `year` and `month`, and `fewFound` means that less than half of the recorded entries
   were found. Ask the user before applying, then reconcile again with the right invoice or with
   `"confirmed": true`.

3. **Apply** records the decisions, after you change the ones the user disagrees with:
   `POST /statements/apply` with `{ accountId, year, month, decisions }`, all or nothing.
   The response has the `operationId` used to undo it.

   | Decision | Effect |
   | --- | --- |
   | `create` | creates the entry |
   | `settle` | marks it as paid |
   | `update` | changes value, description or category, and marks it as paid unless `paid` is false |
   | `remove` | deletes an entry that is not on the statement |
   | `ignore` | changes nothing. With an `entryId`, the match is learned |

   Keep `statementText`, `statementDate` and `card` in the decisions: they are used to learn
   descriptions and cards.

When in doubt, send `ignore` without an `entryId` and tell the user: a wrong match changes a real
entry. Ask before removing anything in `missing`.

### Statement rules

The same description can be different expenses, depending on the amount and the day of the week: a
bakery is bread on a weekday and dinner on a Saturday. A rule says which one it is, so the next
statements are filled in correctly. Write one when the user corrects the same description more than
once.

| Call | What it does |
| --- | --- |
| `GET /statements/rules?text=BAKERY&type=expense` | Rules of a description, or the ones learned from applied statements |
| `PUT /statements/rules` | Replaces all of them, so send the ones to keep: `{ "text": "BAKERY", "type": "expense", "rules": [{ "maxValue": 50, "days": [1,2,3,4,5], "text": "Bread", "categoryId": 12 }] }` |

`days` go from 0 (Sunday) to 6 (Saturday). Omitted limits mean no limit, two rules cannot overlap,
and an empty list deletes the rules. Entries already recorded do not change.

## Reports

Totals already calculated, for questions about a period. Transfers are never counted. `from` and
`to` are dates and whole months are used.

| Call | What it is for |
| --- | --- |
| `GET /reports/cashflow` | "Are we spending more than we earn?" Income, expense and balance per month. `openingBalance` is the balance before the period, `accumulated` starts at zero. `averageIncome` and `averageExpense` cover `averageFrom` to `averageTo` |
| `GET /reports/categories?from=&to=&type=expense` | "Where does the money go?" Value per category and month, with the previous period for comparison. `parentId=` opens a category, `by=description` groups by description |
| `GET /reports/net-worth` | "Are we saving?" Balance per account at the end of each month |
| `GET /reports/commitments` | "How much of the next months is already taken?" Expected `income`, `expense` and `net` per month |
| `GET /reports/yield?from=&to=` | "How much did the investments return?" Yearly return, in money and over the average balance |
| `GET /reports/budget?from=&to=` | "Do we respect the budget?" Spending per month against the current ceilings, and what has no ceiling (`unplanned`) |
| `GET /budgets` | Ceiling and spending per category in one month |

Inactive accounts are left out of totals and charts and accept no new entries (`400` on the account
field), except by import. Add `includeInactive=true` to `/dashboard`, `/insights/month`,
`/entries/month`, `/entries/period` and `/reports/...` to count them.

Amounts are plain numbers in the currency of the workspace (`workspace.currency` in `GET /me`).

## Errors and language

Branch on `code`, and show `detail` to the user. Errors are `application/problem+json` (RFC 9457), with `status`, a
stable `code`, a `detail` and `errors` per field. Messages follow `Accept-Language` (`pt-BR` by default, `en-US`).
