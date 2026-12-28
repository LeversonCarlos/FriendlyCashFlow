# Friendly Cash Flow

<img src="./frontend/public/icons/icon.svg" title="Friendly Cash Flow" alt="The mark of Friendly Cash Flow: the lines of a ledger, the last one rising" width="112" align="right" />

A straightforward cash flow application for a household, or a very small business. Record what comes in and what goes out in a couple of keystrokes, and see where the month stands, what is due in the next thirty days and where the money went over the years.

It is open source and it is yours: it runs on your machine or your server, with a database of its own, and nobody else sees a line of it.

<!-- shields.io -->
[![License](https://img.shields.io/:License-MIT-blue.svg?style=flat)](http://badges.mit-license.org)
[![Backend](https://img.shields.io/:Backend-.NET%2010-yellow.svg?style=flat)](https://learn.microsoft.com/aspnet/core)
[![Frontend](https://img.shields.io/:Frontend-Angular%2022-yellow.svg?style=flat)](https://angular.dev)
[![CI](https://github.com/LeversonCarlos/FriendlyCashFlow/actions/workflows/ci.yml/badge.svg)](https://github.com/LeversonCarlos/FriendlyCashFlow/actions/workflows/ci.yml)

<a href="./resources/screenshots/home.png"><img src="./resources/screenshots/tour.gif" title="A walk through the screens" alt="A walk through the screens: the home with the month so far and the next thirty days, the entries of a month, the invoice of a credit card, the cash flow report and the budget report" /></a>

## What it does

The pictures show a made-up household, recorded by a script ([`e2e/showcase`](./e2e/showcase)); none of it is real data.

### The month, one line per entry
One key opens a new expense (`D`), income (`R`) or transfer (`T`). The switch of a line says it was paid. The balance of each day is at the end of the line, and the headings of description, category and account filter the lines the way a spreadsheet does, offering what that month has.

<a href="./resources/screenshots/entries.png"><img src="./resources/screenshots/entries.png" title="Entries" alt="The entries of a month with category, account, amount and the balance of each day" /></a>

### Reports that answer a question
Nine of them, over any period: cash flow with the balance carried from before, year by year in today's money (by the inflation of the currency the workspace is kept in), categories, two periods side by side, seasonality, fixed costs, budget, net worth and commitments.

<a href="./resources/screenshots/cashflow.png"><img src="./resources/screenshots/cashflow.png" title="Cash flow report" alt="Cash flow report: income and expenses per month, the result and the balance" width="49%" /></a>
<a href="./resources/screenshots/budget.png"><img src="./resources/screenshots/budget.png" title="Budget report" alt="Budget report: what was spent against the ceilings, month by month" width="49%" /></a>

### Credit cards as invoices
A card is an account with a closing and a due day. Its month is an invoice: paid as one payment, and checked line by line against the statement of the bank (CSV, OFX, PDF or pasted text) before anything is recorded.

<a href="./resources/screenshots/cards.png"><img src="./resources/screenshots/cards.png" title="Cards" alt="The invoice of a credit card with its purchases, total, due date and the buttons to check and to pay it" /></a>

### In the pocket
It installs as an application (PWA) and every screen has a layout for a phone.

<a href="./resources/screenshots/phone-home.png"><img src="./resources/screenshots/phone-home.png" title="Home on a phone" alt="Home on a phone" width="240" /></a>
<a href="./resources/screenshots/phone-entries.png"><img src="./resources/screenshots/phone-entries.png" title="Entries on a phone" alt="Entries on a phone" width="240" /></a>

### And also
- **Search and bulk editing**: find entries across the years, filter by account and category with the count of each, and change or delete many at once.
- **Recurrences**: installments and bills without an end; a series can be repriced, extended, given an end or have its end removed.
- **Budget**: a ceiling per category, followed on the home screen and in its own report.
- **Workspaces and people**: one account can keep several workspaces (home, a small business) and invite people as viewers, editors or owners. Each workspace is kept in its own currency.
- **An API for programs and AI agents**: everything the screens do, with a token that is read-only or read-write. What a token does is grouped in rounds that the owner can review and undo. See [the API for programs and AI agents](./docs/api-for-agents.md).
- **Statements read by a language model, if you want**: when the rules cannot read a bank's file, a model of the provider you choose, with your own key, can. Only on request, and the screen says where the text goes.
- **Import** from a CSV, **pt-BR and en-US**, light and dark.

## Try it

With Docker, the application and a SQL Server of its own:

``` shell
git clone https://github.com/LeversonCarlos/FriendlyCashFlow.git
cd FriendlyCashFlow/.docker
cp .env.example .env      # then choose the database password in it
docker compose up -d
```

Open http://localhost:8080 and create the first account, right on the sign-in screen: no mail is sent and nothing else has to be set up. To run it from the sources, to use a SQL Server you already have or to point it at a database of version 6, see the [Installation](./docs/installation.md) file.

## History goes like this

<img src="./resources/icon/icon.png" title="The icon it wore up to version 6" alt="The icon the application wore up to version 6: coins and a banknote" width="96" align="right" />

<a href="./resources/demo/10-mobile.gif">
   <img src="./resources/demo/10-mobile.gif" title="Version 6 on a phone" alt="Version 6 on a phone" align="left" width="175" height="292" style="margin-right:5px" />
</a>

This is my **particular** cash flow system. I'm always trying some of the market's application for cash flow. And, as a developer, i always come back to my own implementation.

This is the one app that give me exactly what i want from this kind of application. And if there something missing or broken, i can fix it. Besides that, i'm always using this project as my personal case for **study, learning and practicing** new technologies. 

My endeavour started back on early 2000 with `vb6`, passed through `vb.net` and then `c#`. Started as a desktop app, turned into web site (with `aspnet`) and then a progressive web application (with `aspnet core` and `angular`).

Ever since, my sources were on cloud drivers and **private repositories**. At some point i thought will be cool to **open the sources** on a public repository and, who knows, maybe somebody like-it, maybe somebody fix that anoying bug, or even somebody enhance something.

So, feel free to clone-it and make-it better.

<br clear="left" />

### What it was

Version 6 (`ASP.NET Core 6` and `Angular 14`) is the one that ran for years, and the one whose database holds more than a decade of my entries. It had accounts, categories, entries with recurrences and transfers, a month by month view, and a handful of analysis charts.

<a href="./resources/screenshots/desktop-light-home.png"><img src="./resources/screenshots/desktop-light-home.png" title="Version 6: home" alt="Version 6: home" width="32%" /></a>
<a href="./resources/screenshots/desktop-light-entries.png"><img src="./resources/screenshots/desktop-light-entries.png" title="Version 6: entries" alt="Version 6: entries" width="32%" /></a>
<a href="./resources/screenshots/desktop-light-results.png"><img src="./resources/screenshots/desktop-light-results.png" title="Version 6: results" alt="Version 6: results" width="32%" /></a>

The recordings of that version are still in [`resources/demo`](./resources/demo), and its changes in the [history of the changelog](./docs/historyChangeLog.md).

### What changed in version 7

A rewrite on `.NET 10` and `Angular 22` that **keeps reading and writing the same database** as version 6: its tables are left as they are and what is new lives beside them, so going back is always possible. The idea did not change: a family, or a very small business, that wants to know where the money goes without learning an accounting system. The mark changed with it, from the coins above to the lines of a ledger with the last one rising.

## What is where
| Folder | What it is |
| --- | --- |
| [`backend/`](backend) | The API: `CashFlow.Domain`, `.Application`, `.Infrastructure`, `.Api`, and their tests |
| [`frontend/`](frontend) | The Angular application (PWA, pt-BR and en-US) |
| [`e2e/`](e2e) | Playwright: the journey of a new user, the capture of the screens for the user guide, and the pictures, the animation and the icons of this page |
| [`.docker/`](.docker) | The Dockerfile and the docker compose that brings the application up with a database of its own |
| [`.github/`](.github) | The workflows: checks on every push, the release package, security analysis and dependency updates |
| [`docs/`](docs) | [Installation](./docs/installation.md), [architecture and decisions](./docs/architecture.md), [the API for programs and AI agents](./docs/api-for-agents.md) |

## Built with
- [ASP.NET Core](https://learn.microsoft.com/aspnet/core) on .NET 10, with [Entity Framework Core](https://learn.microsoft.com/ef/core) over SQL Server
- [Angular](https://angular.dev) 22, with [Angular Material](https://material.angular.dev) and [Apache ECharts](https://echarts.apache.org)
- [JSON Web Tokens](https://jwt.io/) for the sessions, and tokens of its own for the API
- [Progressive Web App](https://web.dev/explore/progressive-web-apps)

## Changelog
See the [ChangeLog](./docs/historyChangeLog.md) file for details

## Authors
- [Leverson Carlos](https://github.com/LeversonCarlos)
- [other contributors](https://github.com/LeversonCarlos/FriendlyCashFlow/graphs/contributors)

## License
MIT License - see the [LICENSE](LICENSE) file for details
