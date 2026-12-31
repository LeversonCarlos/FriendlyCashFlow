# <img src="./frontend/public/icons/icon.svg" alt="" width="40" align="top" /> Friendly Cash Flow

<a href="./.docs/images/phone-tour.gif"><img src="./.docs/images/phone-tour.gif" title="A minute of use on a phone" alt="A minute of use on a phone: the home screen with the month so far and what is due each day, a new expense recorded in a few taps, the entries of the month, the invoice of the credit card and the cash flow report" width="30%" align="right" hspace="16" /></a>

**Know where the money of the house goes, without learning an accounting system.**

Friendly Cash Flow is an open source cash flow application for a household, or a very small business. You record what comes in and what goes out in a few taps, and it answers what matters: how this month stands, what is due in the next thirty days, and where the money went over the years.

- **Yours**: it runs on your machine or your server, with a database of its own. Nobody else sees a line of it.
- **Simple**: accounts, categories and entries. One key or one tap starts a new entry.
- **Everywhere**: a wide window at the desk, an installed application on the phone, in English and Portuguese.
- **Open**: an API with tokens lets a program or an AI agent do what the screens do, and you can review and undo its work.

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
cp .env.example .env      # then choose the database password in it
docker compose up -d
```

Open http://localhost:8080 and choose **Create account** on the sign-in screen. That is all: no account comes with the installation and no mail is sent.

The [installation guide](./.docs/installation.md) goes step by step: where to get each tool, how to run it from the sources, how to use a SQL Server you already have and how to point it at a database of version 6.

## What it does

The pictures show a made-up household, recorded by a script; none of it is real data.

<p align="center"><a href="./.docs/images/home.png"><img src="./.docs/images/tour.gif" title="A walk through the screens on a wide window" alt="A walk through the screens on a wide window: home, the entries of a month, the invoice of a credit card, the cash flow report and the budget report" width="72%" /></a></p>

### What is ahead, day by day
The home screen is always today: how the month stands, what is late, what is due in the next thirty days with the balance each day will end on, and how much is in each account now and at the end of the month.

### The month, one line per entry
One key opens a new expense (`D`), income (`R`) or transfer (`T`). A mark on each line says whether it was paid; paying is done in the form the line opens, where the day is asked. The balance of each day is at the end of the line, and the headings filter the lines the way a spreadsheet does: paid or open, description, category and account, offering what that month has. The same screen shows any other period, and says what was left open before it.

### Credit cards as invoices
A card is an account with a closing and a due day. Its month is an invoice: paid as one payment, and checked against the statement of the bank (CSV, OFX, PDF or pasted text). The check shows what changes, what is new, what leaves and what stays, with the entry as it is today beside the entry as it will be, before anything is recorded. A statement of another month or of another card is noticed, and asked about, before that. What a description of the statement means can depend on the amount and on the day of the week.

<p align="center">
<a href="./.docs/images/entries.png"><img src="./.docs/images/entries.png" title="Entries" alt="The entries of a month with category, account, amount and the balance of each day" width="48%" /></a>
<a href="./.docs/images/cards.png"><img src="./.docs/images/cards.png" title="Cards" alt="The invoice of a credit card with its purchases, total, due date and the buttons to check and to pay it" width="48%" /></a>
</p>

### Reports that answer a question
Five of them, over any period: cash flow with the balance carried from before, categories down to each description, budget, net worth and commitments. Past one year, cash flow and categories are read month by month, by year or as the average of each month of the year.

<p align="center">
<a href="./.docs/images/cashflow.png"><img src="./.docs/images/cashflow.png" title="Cash flow report" alt="Cash flow report: income and expenses per month, the result and the balance" width="48%" /></a>
<a href="./.docs/images/budget.png"><img src="./.docs/images/budget.png" title="Budget report" alt="Budget report: what was spent against the ceilings, month by month" width="48%" /></a>
</p>

### On the phone
It installs as an application (PWA) and every screen has a layout for a phone.

<p align="center">
<a href="./.docs/images/phone-home.png"><img src="./.docs/images/phone-home.png" title="Home on a phone" alt="Home on a phone" width="22%" /></a>
<a href="./.docs/images/phone-entries.png"><img src="./.docs/images/phone-entries.png" title="Entries on a phone" alt="Entries on a phone" width="22%" /></a>
</p>

### And also
- **Search and bulk editing**: find entries across the years, filter by paid or open, description, category and account with the count of each, and change or delete many at once.
- **Recurrences**: installments and bills without an end; a series is reviewed as a whole, from the first entry still open (description, value, day, category and account), and can be extended, given an end or have its end removed.
- **Budget**: a ceiling per category in a screen of its own, each beside what the last twelve months averaged, and a report month by month. A line leads to its entries.
- **Accounts out of use**: an account you no longer use takes no new entry and leaves totals and charts, while its entries stay on the lists.
- **Workspaces and people**: one account can keep several workspaces (home, a small business) and invite people as viewers, editors or owners. Each workspace is kept in its own currency.
- **An API for programs and AI agents**: everything the screens do, with a token that is read-only or read-write. What a token does is grouped in rounds that the owner can review and undo. See [the API for programs and AI agents](./.docs/api-for-agents.md).
- **Statements read by a language model, if you want**: when the rules cannot read a bank's file, a model of the provider you choose, with your own key, can. Only on request, and the screen says where the text goes.
- **Import** from a CSV, **pt-BR and en-US**, light and dark.

How it is built, and why, is in [architecture and decisions](./.docs/architecture.md).

## Design system

The screens are made of a few pieces, put together the same way everywhere: the band with the title and the period, the sections, the lists by day, the controls that choose, the forms. They are described, with a picture of each, in the [design system](./.docs/design-system.md).

**A new screen or feature follows it.** What it does not cover yet is added to it and to the shared code first, and only then used on a screen. It ends with a checklist to go through before a change is delivered.

## History

This is my own cash flow system. It started in the early 2000s with `vb6`, went through `vb.net` and `c#`, was a desktop program, then a web site, then a progressive web application, and it is where I study and practice new technologies. One day I opened the sources, so that whoever likes it can use it, fix it and make it better. [The story, with the pictures of the previous version](./.docs/history.md).

## Changelog

What changed in each version is in the [changelog](./.docs/changelog.md).

## License

MIT License: see the [LICENSE](LICENSE) file. Written by [Leverson Carlos](https://github.com/LeversonCarlos) and [other contributors](https://github.com/LeversonCarlos/FriendlyCashFlow/graphs/contributors).
