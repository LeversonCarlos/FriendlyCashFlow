# Cash Flow - Changelog
[GoBack](../README.md)  

## v7.0.x
- Rewrite on .NET 10 and Angular 22 over the same database as version 6, whose tables are kept as they are
- Workspaces shared with people as viewers, editors or owners
- Search across the years with bulk change and bulk delete
- Credit cards as invoices, paid as one payment and checked against the statement of the bank
- The check of an invoice shows what changes, what is new, what leaves and what stays, each entry as it is today beside what it will be
- Rules per statement description, by amount and day of the week, for the shops where the same name on the statement is more than one kind of expense
- Statements read by a language model on request, with a provider and a key chosen per workspace
- A statement that holds the purchases of several cards says which card each line was made with, and the purchases of a card that is another account are left out of this one
- A statement that seems to be of another month or of another card, or that has little of the invoice, is asked about before it is compared
- Five reports over any period, with the balance carried from before: cash flow, categories, budget, net worth and commitments
- Cash flow and categories over more than a year read month by month, by year or as the average of each month of the year
- Budget per category, in a screen and in a report of its own: each category against its own ceiling, month by month, and what was spent outside every ceiling
- Categories open into subcategories and into the descriptions inside them
- Series can be repriced, extended, given an end or have their end removed
- API for programs and AI agents with tokens, rounds of work in the audit trail and undo
- The audit trail keeps what an undo needs for 12 months, a limit each installation can change
- An account taken out of use takes no new entry and leaves totals and charts; its entries stay on the lists
- The accounts taken out of use can be counted again in totals and charts, as a choice of the device or of one reading, without putting them back in use
- A series is reviewed as a whole, from the first entry still open: its description, value, day, category and account, and how long it goes on
- Every list of entries says with a mark how each line stands; paying is done in the form of the line, which suggests the due date once that day is gone
- The statement and the search filter by paid or open in the head of that column, and the statement says what was left open before its period
- The budget puts each ceiling beside the average of the last twelve months, and its lines, like the counts of accounts and categories, lead to their entries
- Import from CSV, pt-BR and en-US, light and dark, layouts for a phone
- A look of its own, the same on every screen: a yellow band with the title, the period and the figures, lists led by the number of the day, one typeface and one kind of selector
- The home screen says the balance each of the next thirty days will end on
- Registration can be closed for a published installation
- A currency per workspace
- Dockerfile and docker compose with a SQL Server of its own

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
