# The API for programs and AI agents

Everything the application does goes through `/api/v1`, and a program can use the same API
with a token instead of a password. It never needs access to the database.

The reference, with every route, field and example, is served by the API itself at `/docs`
(OpenAPI document at `/openapi/v1.json`). This page is the short version.

## Getting a token

A person signs in, opens **Configurações → Tokens de API**, names the token, and chooses:

* **permission**: read only, or read and write;
* **expiry**: 30, 90 or 365 days, or none.

The secret starts with `fcf_` and is shown once. It belongs to the workspace that was open
when it was created and can be revoked on the same screen at any time.

```shell
curl -H "Authorization: Bearer fcf_..." https://your-host/api/v1/dashboard
```

## What a token can and cannot do

| | Read-only token | Read-write token |
| --- | --- | --- |
| Read accounts, categories, entries, budgets, reports, dashboard | yes | yes |
| Record, change and delete entries and transfers; bulk changes | no | yes |
| Change accounts, categories, budgets; change or end a recurrence | no | yes |
| Read credit card invoices | yes | yes |
| Pay an invoice; read, reconcile and apply a statement | no | yes |
| Read which language model the workspace uses (`GET /assistant`: host and model, never the key) | yes | yes |
| People of the workspace, passwords, other tokens, import, audit log and undo, choosing the language model | never | never |

A refused call answers `403`. Calls are limited per token and per minute: over the limit the
answer is `429` with the code `too_many_requests` and a `Retry-After` header. Every change is
written to the audit log under the name of the token.

## Rounds of work: say what you are doing

Two optional request headers group everything a program does in one sitting, so the owner can
find it in **Configurações → Auditoria** and undo it as a whole:

| Header | Meaning |
| --- | --- |
| `X-Operation-Id` | 1 to 64 characters (`A-Z a-z 0-9 . _ -`). Every change sent with the same id is one round. Without it, each call is a round of its own; the id used comes back in the same response header. |
| `X-Operation-Note` | Up to 200 characters, percent-encoded when not ASCII: what the round is, in words a person will read. |

```shell
curl -X POST https://your-host/api/v1/entries \
  -H "Authorization: Bearer fcf_..." \
  -H "X-Operation-Id: fatura-2026-12" -H "X-Operation-Note: Fatura%20de%20dezembro" \
  -H "Content-Type: application/json" -d '{ "type": "expense", "text": "Mercado", "value": 182.40, "dueDate": "2026-12-27", "accountId": 12 }'
```

The audit trail keeps, for every change to an entry, a series or a budget, how it was before and
after. The owner (signed in, never a token) lists the rounds at `GET /workspace/audit/operations`,
filters `GET /workspace/audit` by `operationId`, `actor`, `tokenId`, `entity`, `entityId` or dates,
and reverts with `POST /workspace/audit/undo` (`{ "operationId": "..." }` or `{ "ids": [...] }`,
`dryRun: true` to see first). A change is not undone when the record was changed again afterwards:
it is reported as a conflict and left alone. Changes to accounts and categories are logged but
cannot be undone from the trail. The before and after are kept for the retention of the
installation (12 months unless it says otherwise): an older record stays in the trail with
`undoable: false`, and an undo reports it as `notUndoable`.

## A good first minute

| Call | Why |
| --- | --- |
| `GET /me` | who the token is, what it may do and the currency the workspace is kept in |
| `GET /accounts`, `GET /categories` | the ids every entry refers to |
| `GET /dashboard` | balance today and forecast for the end of the month per account, what is overdue, what is coming, the balance day by day for the next 30 days (`ahead`) and how the month stands against the budget (`budget`) |
| `GET /insights/month` | indicators of a month, top expenses, budget and written insights |
| `GET /entries/month?year=2026&month=12` | the statement of a month, with the running balance; repeat `accountIds=` to look at some accounts together. Without it every account is listed, the ones taken out of use included (`accountActive` false on their entries), and the totals and balances count the ones in use |
| `GET /entries?text=...` | search across months. `text` is words the description must contain; repeat `texts=` to keep whole descriptions, `accountIds=` and `categoryIds=` for accounts and categories (`0` is "no category") |
| `GET /entries/facets?text=...` | for the same filters, how many matches each account, each category and each description has (`texts`: the 200 most repeated), and how many are `paid` and `pending`. Each list is counted without its own filter, so it says what ticking another one would bring |
| `GET /patterns?type=expense&text=...` | how the workspace usually records that description: reuse its category and account; `usualValue` comes only when its latest three entries repeat the same value |

## Recording

```http
POST /api/v1/entries
Content-Type: application/json

{
  "type": "expense",
  "text": "Mercado da semana",
  "value": 182.40,
  "dueDate": "2026-12-27",
  "accountId": 12,
  "categoryId": 34,
  "paid": true
}
```

* `value` is always positive; `type` (`expense` or `income`) gives the sign.
* Dates are calendar dates, `yyyy-MM-dd`.
* `POST /entries/batch` records several at once; `POST /entries/bulk-update` and
  `POST /entries/bulk-delete` change or remove many by id, all or nothing.
* `POST /transfers` moves money between two accounts.
* `recurrence` on an entry (`{ "type": "monthly", "count": 10, "splitTotal": true }`) records a
  series; `count: 0` is a series without an end, and needs a category. Entries of a series carry
  `recurrenceId` and `recurrenceItem`; `recurrenceTotal` is absent when the series has no end.
* `GET /recurrences` lists the series still running. `PUT /recurrences/{id}` with
  `{ "count": 12 }` gives it more or fewer entries (`0` removes its end) and `{ "value": 99.90 }`
  reprices what is still open; `text`, `categoryId` and `accountId` give what is still open, and what
  comes after, another description, category or account; `dueDate` is the new day of the first entry
  still open, and the ones after it follow. What was already paid is never touched. `POST /recurrences/{id}/end`
  removes what is unpaid from today on; what is overdue stays. A series that was over and loses its
  end goes on from the current month.
* `GET /recurrences/ended?skip=0&take=20&text=...` pages the series that are over, the latest to end first.
* `GET /recurrences/suggestions` lists the bills seen in at least 10 of the last 12 months, about
  once a month, that are not a series without end. `POST /recurrences/suggestions/{patternId}`
  makes one go on by itself from its latest entry, kept scheduled three months ahead with that entry's value.

## Credit cards: invoices and statements

A credit card is an account of type `creditCard` with a `dueDay` (and, ideally, a `closingDay`).
Its invoice of a month is everything due on the card in that month; paying it is a transfer from
another account, of any type. When that account is another card, the payment is charged on the
invoice of the card that paid: it comes among its `entries` and counts in its `total`.

| Call | What it does |
| --- | --- |
| `GET /accounts/{id}/invoices?year=2026` | the invoices of the year: total, paid, open, status |
| `GET /accounts/{id}/invoices/2026/12` | one invoice with its entries and payments |
| `POST /accounts/{id}/invoices/2026/12/pay` | `{ "fromAccountId": 3 }` pays what is open; `amount` and `date` are optional |

Reconciling a statement takes three calls. Only the last one writes.

1. **Read** it: `POST /statements/parse` with JSON `{ "text": "...", "year": 2026, "month": 12 }`
   (text copied from the PDF, or the content of a CSV/OFX), with `multipart/form-data` and a
   `file` (CSV, OFX, TXT or PDF, up to 5 MB), or with the file itself as the body and
   `?year=&month=`. The answer is a list of lines: `date`, `description`, `amount` (positive is a
   charge, negative a credit), `kind` (`purchase`, `refund`, `payment`), `installment` when
   the description says "PARCELA 03/10" and `card`, the last four digits of the card, when the
   statement prints them (one invoice may hold the purchases of several cards). `dueDate` is the
   one the invoice prints, when it does. `year`/`month` are the invoice: without a printed due
   date, they give the year to dates written as `dd/mm`. Add `"assisted": true` (or `?assisted=true` with a file) to have the
   language model of the workspace read it instead of the rules: the text of the statement is then
   sent to the host `GET /assistant` names, the answer says `format: "assistant"`, and the call
   fails with a validation error on `assisted` when no model is set. Use it when the rules return
   no lines, and tell the person where the text went.
2. **Compare**: `POST /statements/reconcile` with `{ accountId, year, month, lines, dueDate }`. Each
   line comes back as `matched` (with the entry and what applying would change), `new` (with a
   proposed description and category, and how confident the proposal is), `ambiguous` (several
   entries could be it: choose one), `elsewhere` (a purchase of another card that comes in the same
   invoice: `owner` is that card, and `entry` its entry when it is recorded there; do not create it
   here) or `ignored` (the payment of the previous invoice). `missing` lists what is recorded for
   that invoice and is not on the statement. Every line carries a `decision` ready to be sent back.

   `doubt` comes when the statement does not seem to be the one of that invoice. With `reason`
   `otherInvoice` it seems to be the one of the `accountId`, `year` and `month` given in it; with
   `fewFound` it has less than half of what the invoice has recorded. Do not apply: ask the person,
   then compare again with that account and month, or with `"confirmed": true` when it is this one
   after all.
3. **Apply**: `POST /statements/apply` with `{ accountId, year, month, decisions }`. A decision is
   `create`, `settle` (mark as paid), `update` (fix value, description or category, and mark as
   paid unless `paid` is false), `remove` (delete an entry of the invoice that the statement does
   not have) or `ignore`. Review the suggested decisions, change what you know better, keep
   `statementText`, `statementDate` and `card` so the workspace learns how it calls that
   description and whose digits those are, and send them all at once: it is one round, all or nothing, and the answer has the `operationId`
   that undoes it. An `ignore` with an `entryId` changes nothing in the entry and is learned from
   too: it says the line and the entry are the same thing.

The same description on the statement can be more than one kind of expense: a bakery is bread on a
weekday morning and dinner on a Saturday. What tells one from the other is the amount and the day
of the week, and that is what a rule says.

| Call | What it does |
| --- | --- |
| `GET /statements/rules?text=BAKERY&type=expense` | the rules of a description; when nobody wrote any, what follows from the statements already applied |
| `PUT /statements/rules` | `{ "text": "BAKERY", "type": "expense", "rules": [{ "maxValue": 50, "days": [1,2,3,4,5], "text": "Bread", "categoryId": 12 }] }` writes them in place of the ones it has |

`days` go from 0 (Sunday) to 6 (Saturday), and a limit left out is no limit. Two rules cannot be for
the same day and amount. Rules are used from the next `reconcile` on and change nothing already
recorded; an empty list forgets the description.

Send `X-Operation-Id` and `X-Operation-Note` on the apply call, and when in doubt leave a line as
`ignore`, without an `entryId`, and tell the person: a wrong match changes the value of a real entry.
Nothing in `missing` is removed unless you ask for it: ask the person first.

## Reports

`GET /reports/cashflow`, `/reports/categories`, `/reports/net-worth` and
`/reports/commitments` return the numbers behind the screens of the same name, and
`GET /budgets` the ceiling and the spending of each category in a month. Each month of
`/reports/commitments` has the `income` and the `expense` still to happen, and the `net` of the two.

Every figure, here and on the dashboard, counts the accounts in use. An account taken out of use
keeps its entries on the statement and in the search, and leaves totals and charts. It takes no
new entry either: creating one there, transferring to or from it, or moving an entry to it answers
400 on the account field. An import still brings its history.

To look at the numbers with those accounts counted, add `includeInactive=true` to the reading
(`GET /dashboard?includeInactive=true`, and the same on `/insights/month`, `/entries/month`,
`/entries/period` and every `/reports/...`). It is asked for by each reading and changes nothing
that is kept: the account stays out of use.

In the cash flow, `openingBalance` is what the accounts in use held before the period and each
month has its `balance` at the end, counting what is still to be paid or received, besides
`accumulated`, which starts from zero at the first month.

`averageIncome` and `averageExpense` are per month, over the months between `averageFrom` and
`averageTo`: neither the ones before the first entry nor the ones still to come.

`GET /reports/categories?from=&to=&type=expense` answers with one item per category and its value in
each month, beside the same period before. `parentId=` opens a category into its subcategories, and
`by=description` lists the descriptions instead, the smaller ones added up in the last item. The
months are there to be put together as you need: by year, or as the average of each month of the
year.

Two more take `from` and `to`, use whole months and never count transfers:

| Call | Answers |
| --- | --- |
| `GET /reports/yield` | what the investment accounts paid each year, in money and over the average balance they held |
| `GET /reports/budget` | spending against today's ceilings month by month: which categories go over, how often and by how much, and in `unplanned` what was spent in categories that no ceiling covers |

A workspace is kept in one currency (`workspace.currency` in `GET /me`, an ISO 4217 code), and
amounts are plain numbers in it: nothing is ever converted.

## Errors and language

Errors are `application/problem+json` (RFC 9457): `status`, a stable `code` to branch on, a
`detail` for people and, for invalid input, `errors` per field. Messages follow
`Accept-Language` (`pt-BR` by default, `en-US`).
