# Design system
[GoBack](../README.md)

Rules and components for the screens of Friendly Cash Flow. **New screens and features must follow this page.** When a component is missing, add it to the shared code and to this page first.

- [Principles](#principles)
- [Colour](#colour)
- [Typography](#typography)
- [Screen layout](#screen-layout)
- [Sections](#sections)
- [Entry lists](#entry-lists)
- [Selectors and filters](#selectors-and-filters)
- [Selection](#selection)
- [Buttons](#buttons)
- [Forms](#forms)
- [Overlays](#overlays)
- [Reports](#reports)
- [Empty, loading and error](#empty-loading-and-error)
- [Breakpoints](#breakpoints)
- [Text](#text)
- [Checklist](#checklist)

## Principles

- Reuse first: `frontend/src/app/shared`, `frontend/src/styles`, then Angular Material and the CDK. Custom code is the last option.
- No cards, gradients or decoration. Space and rules separate content.
- One call to action per screen.
- Do not repeat a figure the screen already shows.
- Never truncate: long names wrap, and columns that do not fit are hidden.

## Colour

Colours are roles defined in [`_tokens.scss`](../frontend/src/styles/_tokens.scss) for both themes. Always use the role (`var(--fcf-brand)`), never the value.

<p align="center"><img src="./images/design/palette.png" alt="Colour roles and values in the dark and light themes" width="90%" /></p>

| Colour | Use | Do not use for |
| --- | --- | --- |
| Yellow | interactive elements, selection, expenses in charts | decoration |
| Green | income | success messages |
| Red | negative balance, over the ceiling, overdue, destructive actions | regular expenses |

- Light theme: text and borders use `brand` (ochre). Yellow is only for fills (`field`, `brand-fill`).
- On the header band, text uses `field-ink` and warnings use `field-critical`.
- Minimum contrast: 4.5:1 for text, 3:1 for icons and large text.
- Chart series follow the order `series-1` to `series-8`, validated for colour-vision deficiency. A category keeps its colour when filters change.

<p align="center"><img src="./images/design/light.png" alt="Home in the light theme" width="72%" /></p>

## Typography

[Archivo](https://github.com/Omnibus-Type/Archivo) (OFL), served with the application.

| Style | Use | Definition |
| --- | --- | --- |
| Display | titles, day numbers, totals | `face`, `section`, `group` and `day` in [`_display.scss`](../frontend/src/styles/_display.scss) |
| Text | everything else | 14px, width 94% |

Amounts use the class `num` (tabular figures, no wrapping). Labels are in sentence case.

## Screen layout

<p align="center"><img src="./images/design/band.png" alt="Header band with the title, the period and the figures" width="90%" /></p>

```html
<div class="screen">
  <header class="screen-head">
    <h1>…</h1>
    <div class="tools"><fcf-period-picker [(range)]="range" /></div>
  </header>
  <fcf-tab-line />
  <fcf-flow-figures />
  <fcf-filter-line />
  <div class="screen-body">…</div>
  <footer class="screen-foot">…</footer>
</div>
```

- Title on the left and period on the right, on every screen and size.
- Up to four figures in the band. With `one-line`, the last one is aligned to the right.
- Only the body scrolls. On a phone the whole screen scrolls and the title stays.
- Content is aligned to `--fcf-gutter` on both sides.

## Sections

<p align="center"><img src="./images/design/sections.png" alt="Accounts grouped by type, each section with icon, name, total and button" width="90%" /></p>

- `section-head`: icon (optional), name, total or count, and at most one action.
- `group-head`: a group inside a section.
- `fcf-list-card`: long list with its own search.
- Clicking a line opens its edit form. Other actions go in `fcf-row-actions`.

## Entry lists

<p align="center"><img src="./images/design/days.png" alt="Entries grouped by day, with category, account, amount and balance of the day" width="90%" /></p>

- The day number opens each group, followed by the weekday or, in lists of several months, the month. Today has a yellow background.
- `fcf-entry-state` shows the status before the description: ticked circle for paid, empty circle for open. Squares are only for selection.
- Expenses use the text colour, income is green, transfers have no sign.
- Open entries are lighter than paid ones.

<p align="center"><img src="./images/design/home.png" alt="Upcoming entries with the balance of each day, beside the accounts" width="90%" /></p>

## Selectors and filters

Native `<select>` is not allowed.

| To choose | Component |
| --- | --- |
| period | `fcf-period-picker` |
| one of two or three, always visible | `.segmented` |
| one of a few | `fcf-choice` |
| several, with search | `fcf-option-filter` (`fcf-category-filter`, `fcf-account-filter`) |
| one, in a form | `mat-select` |
| one by typing, in a form | `fcf-option-picker` |

<p align="center">
<img src="./images/design/period.png" alt="Period selector open" width="38%" />
<img src="./images/design/choice.png" alt="Choice open beside a segmented control" width="50%" />
</p>

- Filters take a single line, `fcf-filter-line`. On tablets and phones the secondary ones move behind its menu button.
- Lists with columns are filtered in the column headings, with the count of each option.

<p align="center"><img src="./images/design/column-filter.png" alt="Category filter open under its column heading" width="90%" /></p>

## Selection

<p align="center"><img src="./images/design/selection.png" alt="Three selected entries and the actions in the footer" width="90%" /></p>

Selected lines use `brand-soft` and a mark on the left edge. The footer shows the count and the actions: the main one filled, the others as text, delete in red.

## Buttons

| Button | Use |
| --- | --- |
| `matButton="filled"` | main action of the screen or dialog |
| `matButton="outlined"` | second action |
| `matButton` | other actions, including Cancel |
| `critical-fill` | confirming a destructive action |

- Two visible buttons never share an icon. Icons are in [`icon.ts`](../frontend/src/app/shared/icon.ts).
- On a phone, new records are created from the **+** in the bottom bar.

## Forms

<p align="center">
<img src="./images/design/form.png" alt="New recurring expense" width="44%" />
<img src="./images/design/form-required.png" alt="Required fields not filled in" width="44%" />
</p>

- Outlined fields in one column. Two short fields can share a line.
- Fields that depend on a checkbox appear below it.
- Errors are shown under the field.
- Dates use `fcf-date-field`, amounts `fcfMoney` and descriptions `fcf-description-field`. New fields extend `SignalControl`.
- The main button is the last one on the right.

<p align="center"><img src="./images/design/form-list.png" alt="List of a field open, with the current option ticked" width="44%" /></p>

## Overlays

Dialogs, menus, lists and calendars use the border `float-edge` and the shadow `shadow-float`. `fcf-drop` opens as a panel under the control and, on a phone, as a bottom sheet.

<p align="center">
<img src="./images/design/confirm.png" alt="Delete confirmation" width="52%" />
<img src="./images/design/menu.png" alt="Account menu" width="26%" />
</p>

Destructive actions ask for confirmation (`confirm.ts`), and the button names the action: "Delete all", not "OK".

## Reports

<p align="center"><img src="./images/design/report.png" alt="Categories report: chart by month and table" width="80%" /></p>

- Figures in the band, then the chart, then a table with the same numbers.
- Charts use `fcf-chart` and [`charts/options.ts`](../frontend/src/app/shared/charts/options.ts): one axis, and a legend from two series on.
- Income is `flow-in`, expense is `flow-out`. Red only for what is over a limit.
- Long periods are grouped by year or monthly average (`fcf-grouping`).

## Empty, loading and error

<p align="center"><img src="./images/design/empty.png" alt="Month without entries" width="80%" /></p>

- Empty: what is missing and the action to start. When a filter returns nothing, offer to clear it.
- Loading and error: `fcf-load-state`, with a retry button.

## Breakpoints

Defined in [`_viewport.scss`](../frontend/src/styles/_viewport.scss).

| Name | Window | Changes |
| --- | --- | --- |
| phone | under 600px | one column, bottom bar, full-screen dialogs |
| medium | under 960px | fewer columns, folded filters |
| strip | 600 to 1099px | side menu with icons only |
| short | height under 540px | the whole screen scrolls |

<p align="center">
<img src="./images/design/phone-form.png" alt="New expense on a phone" width="22%" />
<img src="./images/design/phone-filters.png" alt="Search filters on a phone" width="22%" />
<img src="./images/design/phone-record.png" alt="Add menu on a phone" width="22%" />
<img src="./images/design/tablet.png" alt="Entries on a tablet" width="28%" />
</p>

## Text

- Buttons say what they do, and the message that follows uses the same verb.
- No explanatory paragraphs on screen.
- Every text goes in both dictionaries (`public/i18n`), checked by `npm run i18n:check`.

## Checklist

- [ ] Built with the components of this page
- [ ] Checked on phone, tablet and desktop (including 1280px), in both themes
- [ ] Everything that opens was checked open
- [ ] Checked empty, long, negative, overdue, filtered and offline
- [ ] Nothing truncated or scrolling sideways, edges aligned
- [ ] Contrast and keyboard focus
- [ ] One call to action, nothing repeated
- [ ] Pictures of this page updated (`npm run showcase` in `e2e`)
