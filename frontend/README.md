# Friendly Cash Flow: frontend

Angular 22 application. See also the [architecture](../.docs/architecture.md) and the
[design system](../.docs/design-system.md), which every new screen must follow.

```shell
npm ci
npm start            # http://localhost:4200, with /api forwarded to :5080
npm test             # unit tests (Vitest)
npm run i18n:check   # compares the pt-BR and en-US dictionaries
npm run lint:format  # Prettier
npm run build        # production build, with the service worker
```

| Folder | Content |
| --- | --- |
| `src/app/core` | API clients, session, preferences, formatting |
| `src/app/shared` | Components used by more than one screen |
| `src/app/features` | One folder per screen, lazy loaded |
| `src/styles` | Design tokens, typography, layout and Material theme |
| `public/i18n` | Dictionaries |

Every text on screen must be in both dictionaries: `i18n:check` fails on missing and unused keys.
