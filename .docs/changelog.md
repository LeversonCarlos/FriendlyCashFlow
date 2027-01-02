# Cash Flow - Changelog
[GoBack](../README.md)  

## v7.0.x
- Rewrite on .NET 10 and Angular 22, over the same database as version 6
- New visual identity and design system
- Home with the balance of each of the next thirty days
- Entries with the balance of each day, filters in the column headings and what was left open before the period
- Search across the years, with bulk edit and bulk delete
- Credit card invoices, paid as a single payment
- Bank statement check (CSV, OFX, PDF or text), with rules per description, amount and day of the week
- Warning when a statement belongs to another month or card
- Statements with several cards: purchases of the other cards are left out
- Statements read by a language model (optional), with a provider and key per workspace
- Reports: cash flow, categories, budget, net worth and commitments, by month, year or monthly average
- Budget with a ceiling per category and the average of the last twelve months
- Recurring series reviewed as a whole: description, value, day, category, account and end
- Inactive accounts leave totals and charts, with an option to count them
- Workspaces shared by invitation link, as viewer, editor or owner, each in its own currency
- API tokens for programs and AI agents
- Audit trail with undo, kept for 12 months by default
- CSV import and export
- PWA with phone layouts, pt-BR and en-US, light and dark themes
- Option to close the registration of new accounts
- Dockerfile and docker compose

## v6.4.x
- fix: Standard deviation on analysis reports
- chores: Upgrade angular version to v14
- fix: Avoid clearing the relatedValue preventing raise duplicated focus event
- feature: Implement new analysis report based on a yearly budget

## v6.3.197
- Refactor the monthly target chart to show details of the income data on each month
- Upgrade packages (backend and frontend) version to the latest patchs
- Review tooltip size on chart so it doesnt break on small screens
- Use inputMode for the valueEntry input to properly resolve the virtual keyboard
- Adjust on the applications yield chart to distribute gains from account into months that it had negative gains
- Review some properties on manifest to publish the pwa on app stores

## v6.3.187
- Review the instructions files to keep track of history change logs
- Review the release workflow to define preRelease properly based on the branch name
- Upgrade dotnet to 6.0 version

## v6.3.178
- Rename api to monthlyResult as the previously name analytics was raising
- Fix analytics screen sizes for print
- Implement light and dark modes based on the browser settings
- Review the action workflow to create a tag and realease
