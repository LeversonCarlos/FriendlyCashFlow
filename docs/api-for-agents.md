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
| Change accounts, categories, budgets; end a recurrence | no | yes |
| People of the workspace, passwords, other tokens, import, audit log | never | never |

A refused call answers `403`. Calls are limited per token and per minute (`429` when over), and
every change is written to the audit log under the name of the token.

## A good first minute

| Call | Why |
| --- | --- |
| `GET /me` | who the token is and what it may do |
| `GET /accounts`, `GET /categories` | the ids every entry refers to |
| `GET /dashboard` | balance today, what is pending, the month so far, insights |
| `GET /entries/month?year=2026&month=12` | the statement of a month, with the running balance |
| `GET /entries?text=...` | search across months |
| `GET /patterns?type=expense&text=...` | how the workspace usually records that description: reuse its category and account |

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

## Reports

`GET /reports/cashflow`, `/reports/categories`, `/reports/net-worth` and
`/reports/commitments` return the numbers behind the screens of the same name, and
`GET /budgets` the ceiling and the spending of each category in a month.

## Errors and language

Errors are `application/problem+json` (RFC 9457): `status`, a stable `code` to branch on, a
`detail` for people and, for invalid input, `errors` per field. Messages follow
`Accept-Language` (`pt-BR` by default, `en-US`).
