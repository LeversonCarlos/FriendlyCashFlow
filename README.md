# Cash Flow

<img src="./resources/icon/icon.png" title="Application Icon" alt="Application Icon" align="right" />

A straightforward cash flow web application. Set your accounts and categories and then register your incomes and expenses. You will be able follow the flow of your cash through the months, see where it goes and where you could save.

## History goes like this

<a href="./resources/demo/10-mobile.gif">
   <img src="./resources/demo/10-mobile.gif" title="Mobile Demo" alt="Mobile Demo" align="left" width="175" height="292" style="margin-right:5px" />
</a>

This is my **particular** cash flow system. I'm always trying some of the market's application for cash flow. And, as a developer, i always come back to my own implementation.

This is the one app that give me exactly what i want from this kind of application. And if there something missing or broken, i can fix it. Besides that, i'm always using this project as my personal case for **study, learning and practicing** new technologies. 

My endeavour started back on early 2000 with `vb6`, passed through `vb.net` and then `c#`. Started as a desktop app, turned into web site (with `aspnet`) and now a progressive web application (with `aspnet core` and `angular`).

Ever since, my sources were on cloud drivers and **private repositories**. This time i thought will be cool to **open the sources** on a public repository and, who knows, maybe somebody like-it, maybe somebody fix that anoying bug, or even somebody enhance something.

So, feel free to clone-it and make-it better.

**Version 8** is a rewrite on `.NET 10` and `Angular 22`. It keeps reading and writing the same database as version 6, and adds workspaces, budgets, bulk editing, an import from CSV and an API that programs and AI agents can use with a token.

<!-- shields.io -->
[![License](https://img.shields.io/:License-MIT-blue.svg?style=flat)](http://badges.mit-license.org)
[![Backend](https://img.shields.io/:Backend-.NET%2010-yellow.svg?style=flat)](https://learn.microsoft.com/aspnet/core)
[![Frontend](https://img.shields.io/:Frontend-Angular%2022-yellow.svg?style=flat)](https://angular.dev)
[![CI](https://github.com/LeversonCarlos/FriendlyCashFlow/actions/workflows/ci.yml/badge.svg)](https://github.com/LeversonCarlos/FriendlyCashFlow/actions/workflows/ci.yml)  

## What is where
| Folder | What it is |
| --- | --- |
| [`backend/`](backend) | The API: `CashFlow.Domain`, `.Application`, `.Infrastructure`, `.Api`, and their tests |
| [`frontend/`](frontend) | The Angular application (PWA, pt-BR and en-US) |
| [`e2e/`](e2e) | Playwright: the journey of a new user, and the capture of the screens for the user guide |
| [`docs/`](docs) | [Installation](./docs/installation.md), [architecture and decisions](./docs/architecture.md), [the API for programs and AI agents](./docs/api-for-agents.md) |

## Installation
See the [Installation](./docs/installation.md) file for details

## Usage
The recordings below were made on version 6. The steps are the same on version 8; the screens are not.

### Register and access the application
<a href="./resources/demo/01-register.gif"><img src="./resources/demo/01-register.gif" title="Register" width="250" height="170" style="margin:5px" /></a>
<a href="./resources/demo/02-activate.gif"><img src="./resources/demo/02-activate.gif" title="Activate" width="250" height="170" style="margin:5px" /></a>
<a href="./resources/demo/03-login.gif"><img src="./resources/demo/03-login.gif" title="Login" width="250" height="170" style="margin:5px" /></a>

### Defining your domain data
<a href="./resources/demo/05-accounts.gif"><img src="./resources/demo/05-accounts.gif" title="Defining some accounts" width="250" height="170" style="margin:5px" /></a>
<a href="./resources/demo/06-categories.gif"><img src="./resources/demo/06-categories.gif" title="Defining some categories" width="250" height="170" style="margin:5px" /></a>

### Registering some entries (income, transfers, expense)
<a href="./resources/demo/07-income.gif"><img src="./resources/demo/07-income.gif" title="Income" width="250" height="170" style="margin:5px" /></a>
<a href="./resources/demo/08-transfer.gif"><img src="./resources/demo/08-transfer.gif" title="Transfers" width="250" height="170" style="margin:5px" /></a>
<a href="./resources/demo/09-expenses.gif"><img src="./resources/demo/09-expenses.gif" title="Expenses" width="250" height="170" style="margin:5px" /></a>

### You cant register entries without domain data
<a href="./resources/demo/04-empty-domains.gif"><img src="./resources/demo/04-empty-domains.gif" title="No domain data" width="250" height="170" style="margin:5px" /></a>


## Built with
- [ASP.NET Core](https://learn.microsoft.com/aspnet/core) on .NET 10
- [Angular](https://angular.dev) 22


## Topics and technologies covered
- [Material Design](https://material.angular.io)
- [Entity Framework Core](https://learn.microsoft.com/ef/core)
- [JSON Web Tokens](https://jwt.io/)
- [Progressive Web App](https://developers.google.com/web/progressive-web-apps)

## Changelog
See the [ChangeLog](./docs/historyChangeLog.md) file for details

## Authors
- [Leverson Carlos](https://github.com/LeversonCarlos)
- [other contributors](https://github.com/LeversonCarlos/FriendlyCashFlow/graphs/contributors)

## License
MIT License - see the [LICENSE](LICENSE) file for details
