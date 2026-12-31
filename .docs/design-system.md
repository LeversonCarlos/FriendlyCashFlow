# Design system
[GoBack](../README.md)

How the screens of Friendly Cash Flow look, and why. **A new screen or feature follows this page**: it is put together from the pieces below, and what they do not cover is added here and to the shared code before it is used on a screen.

The idea is a wall calendar: a yellow field at the top with what the page is about, the day as the largest thing on the sheet, ink and thin rules for the rest. There are no cards, no gradients and no decoration: space and rules set things apart.

The pictures show a made-up household and are taken from the application by a script (`npm run showcase` in `e2e`), so they are renewed with it.

- [Before drawing](#before-drawing)
- [Colour](#colour)
- [Type](#type)
- [The frame of a screen](#the-frame-of-a-screen)
- [Sections](#sections)
- [Lists of entries](#lists-of-entries)
- [Choosing and filtering](#choosing-and-filtering)
- [Selecting](#selecting)
- [Buttons](#buttons)
- [Forms](#forms)
- [What floats](#what-floats)
- [Reports](#reports)
- [Empty, loading and failing](#empty-loading-and-failing)
- [Sizes](#sizes)
- [Words](#words)
- [Checklist](#checklist)

## Before drawing

1. **Look for the piece first.** Everything here is in `frontend/src/app/shared` or `frontend/src/styles`. Angular Material and the CDK come before anything written by hand.
2. **Think every state**: one month and ten years, no line and hundreds, a long name, a negative amount, something late, a filter on, no connection.
3. **One thing is said once.** A figure the screen already shows is not repeated, and no index is made up from the ones that are there.
4. **One call to action per screen.** The others are quieter.
5. **Nothing is cut.** A long name takes a second line; a column that does not fit leaves.

## Colour

Every colour is a role in [`_tokens.scss`](../frontend/src/styles/_tokens.scss), declared once for the dark and the light appearance. A screen uses the role (`var(--fcf-brand)`), never the value.

<p align="center"><img src="./images/design/palette.png" alt="The colour roles with their values, in the dark and in the light appearance" width="90%" /></p>

| Colour | Says | Never used for |
| --- | --- | --- |
| Yellow | what can be touched, what is chosen, and what was spent | decoration |
| Green | money that comes in | "success" next to an amount |
| Red | a warning: a negative balance, a ceiling gone past, something late, what cannot be undone | an ordinary expense |

- **On white, yellow is not text.** In the light appearance words and edges use its ochre (`brand`), and yellow stays for what is filled (`field`, `brand-fill`).
- **Text on the field** uses `field-ink`, and a warning there `field-critical`.
- **Contrast**: 4.5:1 for text and 3:1 for marks and large text, in both appearances.
- **Series of a chart** are taken in order, `series-1` to `series-8`. The order was validated for colour-vision deficiency: it is not changed, and a colour stays with its category when a filter takes others away.

<p align="center"><img src="./images/design/light.png" alt="The home screen in the light appearance" width="72%" /></p>

## Type

One family, [Archivo](https://github.com/Omnibus-Type/Archivo) (OFL), served with the application. It has two voices, in [`_display.scss`](../frontend/src/styles/_display.scss):

| Voice | For | How |
| --- | --- | --- |
| Display | what names or counts: a screen, a section, a day, a total | narrow and heavy: `display.face`, `section`, `group`, `day` |
| Text | what is read | 14px, width 94% |

Amounts carry the class `num`: figures of one width, which line up in a column and never break. Labels are written in sentence case, never in capitals.

## The frame of a screen

<p align="center"><img src="./images/design/band.png" alt="The band of a screen: its title, the period at the right end, and the figures under them" width="90%" /></p>

```html
<div class="screen">
  <header class="screen-head">
    <h1>…</h1>
    <div class="tools"><fcf-period-picker [(range)]="range" /></div>
  </header>
  <fcf-tab-line />        <!-- the parts of a screen, when it has them -->
  <fcf-flow-figures />    <!-- or any .screen-strip.figures -->
  <fcf-filter-line />     <!-- the filters, on the sheet -->
  <div class="screen-body">…</div>
  <footer class="screen-foot">…</footer>
</div>
```

- The band holds the title, **always on the left**, and what the screen is about, with **the period last on the right**. Its place does not change from screen to screen, nor with the size of the window.
- Up to four figures, each a name over its amount. Three that are read together fill the line, and the last one closes it on the right (`one-line`).
- Band and foot stay put and only the body scrolls. On a phone the screen scrolls whole and the title stays.
- Everything starts and ends at the same two edges (`--fcf-gutter`), from the band to the foot.

## Sections

<p align="center"><img src="./images/design/sections.png" alt="The accounts, a section per type: icon, name, total and the button that adds one" width="90%" /></p>

One heading for all of them, `section-head`: an icon if it helps to find it, the name, its total or count, and at most one action at the end, over a strong rule. A group of lines inside a section uses `group-head`, one size down. A long list with a search of its own is an `fcf-list-card`.

A line that opens something is clickable as a whole, and what it opens is its edit. What else can be done with it goes in `fcf-row-actions`: buttons on a wide window, one menu on a phone.

## Lists of entries

<p align="center"><img src="./images/design/days.png" alt="The entries of a month: the number of the day opens its lines, with category, account, amount and the balance of the day" width="90%" /></p>

- **The day is the largest thing.** Its number opens the lines of that day, under a strong rule; the lines after it have no rule of their own. Beside it comes the day of the week or, when the list crosses months, the month. Today sits on a yellow square.
- **How a line stands** is a round mark right before the description, the same on every list (`fcf-entry-state`): ticked is settled, empty is open. It is never a square, so that it is not taken for a selection.
- The amount is the last figure of the line, or the one before the balance of the day.
- An expense is written in ink with its sign, and income in green. A transfer has no sign and no colour: nothing was gained or lost.
- What is still to happen is lighter than what already did.

What is ahead uses the same line, with the balance each day will end on:

<p align="center"><img src="./images/design/home.png" alt="What is due in the next thirty days with the balance of each day, and the accounts beside it" width="90%" /></p>

## Choosing and filtering

Every control that chooses has the same height, the same chevron and a tick at the right of what is chosen. **The list of the browser (`<select>`) is not used**: it cannot be drawn like the others.

| To choose | Use |
| --- | --- |
| the period of a screen | `fcf-period-picker` |
| one of two or three, always in sight | `.segmented` |
| one out of a few | `fcf-choice` |
| several, with a search | `fcf-option-filter` (`fcf-category-filter`, `fcf-account-filter`) |
| one out of a list, in a form | `mat-select` |
| one by typing part of its name, in a form | `fcf-option-picker` |

<p align="center">
<img src="./images/design/period.png" alt="The period, open: walk to the one before or after, ready-made periods, and any two dates" width="38%" />
<img src="./images/design/choice.png" alt="A choice of one, open, beside a segmented control" width="50%" />
</p>

- **Filters take one line**, `fcf-filter-line`. What is used the most is always in sight; on a tablet standing up and on a phone the rest waits behind the button at the end of the line.
- **A list with columns filters by their headings**, as a spreadsheet does. The funnel opens what the list has in that column, with how many lines each option brings.

<p align="center"><img src="./images/design/column-filter.png" alt="The filter of the category column, open under its heading, with two options ticked" width="90%" /></p>

## Selecting

<p align="center"><img src="./images/design/selection.png" alt="Three entries ticked, and what can be done with them at the foot" width="90%" /></p>

A square ticked in yellow, the line on `brand-soft` and a mark at its left edge. The foot of the screen then says how many are selected and what can be done with them: one filled button for the usual action, the others as text, and the one that deletes in red.

## Buttons

| Button | For |
| --- | --- |
| `matButton="filled"`, yellow | the one thing to do on this screen or in this dialog |
| `matButton="outlined"` | the second one, when there is one |
| `matButton` | everything else, "Cancel" among them |
| filled in red (`critical-fill`) | only in the confirmation of what cannot be undone |

Two buttons in sight never share an icon. An icon says what the button does, in the drawing of [`icon.ts`](../frontend/src/app/shared/icon.ts); a new one is added to that list. On a phone, adding is the job of the **+** at the bottom.

## Forms

<p align="center">
<img src="./images/design/form.png" alt="A new expense that repeats, with the fields that the choice brings" width="44%" />
<img src="./images/design/form-required.png" alt="A new expense saved without what it needs: the fields are red and say what is missing" width="44%" />
</p>

- Outlined fields, one column, with two short ones side by side. A pick has a line of its own.
- **What a tick brings appears under it**, and leaves with it.
- A field that is missing something has a red edge and says what to do under itself.
- Dates use `fcf-date-field`, amounts `fcfMoney`, descriptions `fcf-description-field`. A new kind of field extends `SignalControl`.
- The filled button is the last one on the right, and "Cancel" comes before it.

<p align="center"><img src="./images/design/form-list.png" alt="The list of a field, open: a tick at the right of what is chosen" width="44%" /></p>

## What floats

Dialogs, menus, lists and calendars share one edge (`float-edge`) and one shadow (`shadow-float`), so that they stand out on the dark sheet too. A control opens its panel through `fcf-drop`: under it on a wide window, and as a sheet from the bottom on a phone.

<p align="center">
<img src="./images/design/confirm.png" alt="The confirmation of a deletion, with its button in red" width="52%" />
<img src="./images/design/menu.png" alt="The menu of the account, with the workspace in use ticked" width="26%" />
</p>

A question before something that cannot be undone says what will happen and names the action on its button, "Delete all" and not "OK" (`confirm.ts`).

## Reports

<p align="center"><img src="./images/design/report.png" alt="The categories report: a chart by month and the same numbers as a table" width="80%" /></p>

- The figures go on the band, the chart comes next, and **the same numbers follow as a table**.
- `fcf-chart` with the options of [`charts/options.ts`](../frontend/src/app/shared/charts/options.ts): a legend from two series on, one axis, slim columns, a quiet grid. Colours come from the tokens.
- Income is `flow-in` and what is spent is `flow-out`. Red is only what went past a limit.
- A long period does not squeeze the chart: it is grouped by year or as the average of each month (`fcf-grouping`).

## Empty, loading and failing

<p align="center"><img src="./images/design/empty.png" alt="A month with nothing recorded: what it means and the two ways to start" width="80%" /></p>

An empty screen says what is missing and offers the way to start. When it was a filter that left nothing, it offers to clear the filter. While data is on the way, and when it could not be fetched, `fcf-load-state` says so with a way to try again.

## Sizes

Four, in [`_viewport.scss`](../frontend/src/styles/_viewport.scss). A style asks for them by name and does not write a width of its own, except where one list has a need that no other has.

| Size | Window | What changes |
| --- | --- | --- |
| phone | under 600px | one column, the menu at the bottom, no headings of columns, dialogs fill the screen |
| medium | under 960px | secondary columns leave, and filters fold |
| strip | 600 to 1099px | the menu becomes a strip of icons |
| short | lower than 540px | the screen scrolls whole, as on a phone |

<p align="center">
<img src="./images/design/phone-form.png" alt="A new expense on a phone, filling the screen" width="22%" />
<img src="./images/design/phone-filters.png" alt="The filters of the search on a phone, in a sheet from the bottom" width="22%" />
<img src="./images/design/phone-record.png" alt="The button that adds, open on a phone" width="22%" />
<img src="./images/design/tablet.png" alt="The entries on a tablet standing up" width="28%" />
</p>

## Words

- A button says what it does, and the message after it uses the same verb.
- No explanation of what is already in sight. If a screen needs a paragraph to be understood, the screen changes.
- Two facts side by side are set apart by space, not by a dot or a dash.
- Every text is in both dictionaries (`public/i18n`), and `npm run i18n:check` watches over it.

## Checklist

Before a screen or a feature is delivered:

- [ ] It is made of the pieces on this page, and what is new was added to it.
- [ ] It was seen on a phone, on a tablet and on a wide window (1280px too), in the dark and in the light appearance.
- [ ] Everything that opens was seen open.
- [ ] Empty, very long, negative, late, filtered and without a connection were seen.
- [ ] Nothing is cut, nothing scrolls sideways, and both edges line up from the band to the foot.
- [ ] Text has 4.5:1 of contrast, and the keyboard reaches everything with its focus in sight.
- [ ] It has one call to action, and says nothing twice.
