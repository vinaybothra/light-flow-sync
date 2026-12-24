# Launcher

The screen you see on the TV: pairing, start and stop, settings and diagnostics. A
React and TypeScript web app, driven by the remote, that ships in the same package as
the service and talks only to it.

## Run it

Needs Node.js 20.19 or later (`^20.19.0 || >=22.12.0`).

```bash
npm ci
npm run dev          # development server with the mock service
npm run typecheck
npm run lint         # ESLint; fails on any warning
npm test             # Vitest unit tests, in a simulated browser page (jsdom)
npm run build        # the release build, written to dist/
npm run build:demo   # the same with the mock service, for a browser
```

The release build (`npm run build`) is what goes on the TV. It has no mock: off a TV it
only says it needs one. To look at it in a browser, use `npm run dev` or serve the output
of `npm run build:demo` with any static file server. The canvas is 1920×1080 and scales to
the window. Arrow keys move, Enter selects, Escape goes back, and the number keys type in
the bridge address.

TypeScript is held at 6.0 because the lint tooling (typescript-eslint) does not support
7 yet.

The mock of the service is picked with `?state=` in the address:

| `?state=` | Shows |
| --- | --- |
| `setup` | First run: find the bridge, press its button, choose the entertainment area |
| `idle` (default) | Paired, sync off |
| `syncing` | Sync on, light colours moving |
| `busy-area` | Another app is using the lights; sync waits |
| `resting` | The picture is still and the lights play an effect |
| `lost-light` | Sync on, one light not responding |
| `no-picture` | Sync on, nothing to read from the source |
| `error` | The service reports an error |
| `no-service` | The service does not answer |
| `scheduled` | Sync on, waiting for its active hours (from 19:00) |
| `advanced` | Sync on at night, with every Advanced setting away from its default |
| `many` | Sync on, with ten lights with long names, twenty accessories and forty scenes, to check that long lists scroll |

Add `&bridge=pro` to draw the Bridge Pro in the setup screens, `&bridge=none` for a
search that finds nothing (then Enter its IP address: only `192.0.2.x` addresses answer
in the mock), and `&sunset=none` for a bridge without a location (After sunset can't be
chosen).

> [!TIP]
> `http://localhost:<port>/index.html?state=setup&bridge=pro` walks through the whole
> first run without a TV or a bridge.

To build the installable package, run `tv/packaging/build.sh` from the repository root.

## Layout

| Path | What it is |
| --- | --- |
| `src/main.tsx`, `src/App.tsx` | Entry point; routes, remote keys, focus memory |
| `src/ErrorBoundary.tsx` | The screen shown if the launcher fails, with Close, and the one shown off a TV |
| `src/storage.ts` | Reads and writes the launcher's own choices in local storage |
| `src/platform.ts` | The Tizen API: keys, closing the app, versions |
| `src/screens/` | Home, the pickers, setup (with the IP address entry), help, Advanced, diagnostics and the boot and lost-service screens |
| `src/design/` | Tokens, styles, shared components, the 3D bridge and the setting preview |
| `src/focus/spatial.ts` | Moves focus to the nearest control in the pressed direction |
| `src/service/` | The protocol with the service, the TV transport and the mock |
| `*.test.ts(x)` | Unit tests next to the code they test |
| `eslint.config.js`, `vitest.config.ts` | Lint and test settings |

## Rules that come from the TV

| Rule | Why |
| --- | --- |
| **Remote only.** Every control is reachable with the arrows, and the focused one is always obvious: it grows, gets a ring and a glow | There is no pointer on a TV |
| **Animate `transform` and `opacity` only**, on small elements. No canvas or WebGL, no large moving layers | A full-screen shader ran at 3 to 4 frames a second; see [the measurements](../../docs/architecture.md#launcher-rendering-budget) |
| **Colours are tokens** in `src/design/tokens.css`. The light theme overrides them under `.theme-light`, so a new colour needs a value for both themes | One palette, two themes |
| **The bridge drawing's shape follows the model, its finish follows the theme**: white on dark, black on light | The device must stand out from the background |
| **Respect Reduce motion** (Help, Advanced): looping animation stops and a still pose is shown | Some viewers need it |
| **Long lists scroll** inside `Options`, keeping the focused row in view | The stage is a fixed canvas that never scrolls |
| **No bridge state and no secrets in the launcher.** It renders what the service says | The service owns the session |

## Settings in the address or storage

| Name | Where | Meaning |
| --- | --- | --- |
| `light-flow-sync.reduce-motion` | local storage | The Reduce motion choice |
| `light-flow-sync.theme` | local storage | Appearance: `auto` (light from 07:00 to 19:00, dark otherwise), `light` or `dark` |
| `light-flow-sync.bridge-model` | local storage | Model id of the chosen bridge, for the drawing |

## Icons

Every icon is drawn by `Icon` in `src/design/icons.tsx`: inline SVG from
[Lucide](https://lucide.dev), with only the shapes the launcher uses copied in. Sizes
(`s` 24 px, `m` 30 px, `l` 34 px) and the line weight are the `--icon-*` tokens in
`src/design/tokens.css`. To add an icon, copy its shapes from Lucide into `icons.tsx`
under a name that says what it means here.

Fonts, icons and their licenses: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
