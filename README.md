# <img src="./frontend/public/icons/icon.svg" alt="" width="40" align="top" /> Friendly Cash Flow

<a href="./.docs/images/phone-tour.gif"><img src="./.docs/images/phone-tour.gif" title="Friendly Cash Flow on a phone" alt="Friendly Cash Flow on a phone" width="30%" align="right" hspace="16" /></a>

**Know where the money of the house goes, without learning an accounting system.**

An open source cash flow application for a household or a very small business. Record what comes in and what goes out, and see how the month stands, what is due in the next thirty days and where the money went over the years.

- **Self-hosted**: it runs on your machine or your server, with its own database.
- **Simple**: accounts, categories and entries.
- **Desktop and phone**: installable (PWA), in English and Portuguese.
- **Open**: an API with tokens for programs and AI agents, whose changes can be reviewed and undone.

[![License](https://img.shields.io/:License-MIT-blue.svg?style=flat)](./LICENSE)
[![Backend](https://img.shields.io/:Backend-.NET%2010-yellow.svg?style=flat)](https://learn.microsoft.com/aspnet/core)
[![Frontend](https://img.shields.io/:Frontend-Angular%2022-yellow.svg?style=flat)](https://angular.dev)
[![Release](https://github.com/LeversonCarlos/FriendlyCashFlow/actions/workflows/release.yml/badge.svg)](https://github.com/LeversonCarlos/FriendlyCashFlow/actions/workflows/release.yml)

<br clear="right" />

## Install

You need [Git](https://git-scm.com/downloads) and [Docker](https://docs.docker.com/get-started/get-docker/). Then:

``` shell
git clone https://github.com/LeversonCarlos/FriendlyCashFlow.git
cd FriendlyCashFlow/.docker
cp .env.example .env      # set FCF_DB_PASSWORD
docker compose up -d
```

Open http://localhost:8080 and choose **Create account**.

The [installation guide](./.docs/installation.md) covers the required tools, running from the sources, using an existing SQL Server and upgrading from version 6.

## Features

<p align="center"><a href="./.docs/images/home.png"><img src="./.docs/images/tour.gif" title="Friendly Cash Flow on a desktop" alt="Friendly Cash Flow on a desktop" width="72%" /></a></p>

### Home
The result of the month, what is overdue, what is due in the next thirty days with the balance of each day, and each account today and at the end of the month.

### Entries
The month in one line per entry, with the balance of each day and filters in the column headings. `D`, `R` and `T` open a new expense, income or transfer.

### Credit cards
Each month of a card is an invoice, paid as a single payment. The bank statement (CSV, OFX, PDF or pasted text) can be checked against it: the differences are shown before anything is saved.

<p align="center">
<a href="./.docs/images/entries.png"><img src="./.docs/images/entries.png" title="Entries" alt="The entries of a month with category, account, amount and the balance of each day" width="48%" /></a>
<a href="./.docs/images/cards.png"><img src="./.docs/images/cards.png" title="Cards" alt="The invoice of a credit card with its purchases, total, due date and the buttons to check and to pay it" width="48%" /></a>
</p>

### Reports
Cash flow, categories, budget, net worth and commitments, over any period.

<p align="center">
<a href="./.docs/images/cashflow.png"><img src="./.docs/images/cashflow.png" title="Cash flow report" alt="Cash flow report: income and expenses per month, the result and the balance" width="48%" /></a>
<a href="./.docs/images/budget.png"><img src="./.docs/images/budget.png" title="Budget report" alt="Budget report: what was spent against the ceilings, month by month" width="48%" /></a>
</p>

### Phone

<p align="center">
<a href="./.docs/images/phone-home.png"><img src="./.docs/images/phone-home.png" title="Home on a phone" alt="Home on a phone" width="22%" /></a>
<a href="./.docs/images/phone-entries.png"><img src="./.docs/images/phone-entries.png" title="Entries on a phone" alt="Entries on a phone" width="22%" /></a>
</p>

### More
- **Search** across the years, with bulk edit and bulk delete
- **Recurring bills** and installments, reviewed as a series
- **Budget** with a ceiling per category
- **Workspaces** shared by invitation link with viewers, editors or owners, each in its own currency
- **[API](./.docs/api-for-agents.md)** for programs and AI agents
- **Statements read by a language model** (optional), with your own key
- **CSV import and export**, light and dark themes

## Documentation

- [Installation](./.docs/installation.md)
- [Architecture and decisions](./.docs/architecture.md)
- [Design system](./.docs/design-system.md): new screens and features must follow it
- [API for programs and AI agents](./.docs/api-for-agents.md)
- [Changelog](./.docs/changelog.md)

## History

This is my own cash flow system. It started in the early 2000s with `vb6`, went through `vb.net` and `c#`, was a desktop program, then a web site, then a progressive web application, and it is where I study and practice new technologies. One day I opened the sources, so that whoever likes it can use it, fix it and make it better. [Read the story](./.docs/history.md).

## License

MIT License: see the [LICENSE](LICENSE) file. Written by [Leverson Carlos](https://github.com/LeversonCarlos) and [other contributors](https://github.com/LeversonCarlos/FriendlyCashFlow/graphs/contributors).
