# Friendly Cash Flow: frontend

The Angular 22 application. How it fits with the rest is in
[the architecture notes](../.docs/architecture.md); how to run everything is in
[the README one level up](../README.md). What a screen is made of, and the rules it follows, is in
[the design system](../.docs/design-system.md): read it before drawing a new one.

```shell
npm ci
npm start            # http://localhost:4200, forwarding /api to the API on :5080
npm test             # unit tests (Vitest)
npm run i18n:check   # pt-BR and en-US must say the same things
npm run lint:format  # Prettier
npm run build        # production build, with the service worker
```

## Where things are

| Folder | Holds |
| --- | --- |
| `src/app/core` | What every screen relies on: the API clients, the session, preferences, formatting |
| `src/app/shared` | The pieces every screen is made of: period, selectors, filters, fields, lists, chart, confirmation |
| `src/app/features` | One folder per screen, loaded on demand |
| `src/styles` | Design tokens (colour roles for light and dark), type, layout blocks, Material theme |
| `public/i18n` | The two dictionaries |

A text shown to a person never lives in a template: it goes in both dictionaries, and the check
fails when one of them is missing it or when nothing uses it any more.
