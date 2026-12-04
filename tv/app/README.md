# Launcher

The screen you see on the TV: pairing, start and stop, settings and diagnostics. A
React and TypeScript web app, driven by the remote, that ships in the same package as
the service and talks only to it.

## Run it

Needs Node.js 20 or later.

```bash
npm ci
npm run typecheck
npm run build        # writes dist/
```

Serve `dist/` with any static file server and open it in a browser. The canvas is
1920×1080 and scales to the window. Arrow keys move, Enter selects, Escape goes back.

Off a TV the launcher uses a mock of the service. Pick its state in the address:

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

Add `&bridge=pro` to draw the Bridge Pro in the setup screens, and `&sunset=none` for a
bridge without a location (After sunset can't be chosen).

> [!TIP]
> `http://localhost:<port>/index.html?state=setup&bridge=pro` walks through the whole
> first run without a TV or a bridge.

To build the installable package, run `tv/packaging/build.sh` from the repository root.

## Layout

| Path | What it is |
| --- | --- |
| `src/main.tsx`, `src/App.tsx` | Entry point; routes, remote keys, focus memory |
| `src/screens/` | Home, the pickers, setup, help, Advanced and diagnostics |
| `src/design/` | Tokens, styles, shared components, the 3D bridge and the setting preview |
| `src/focus/spatial.ts` | Moves focus to the nearest control in the pressed direction |
| `src/service/` | The protocol with the service, the TV transport and the mock |
| `src/dev/` | Development reporting, the effect probe and the test patterns; inert in release builds |

## Rules that come from the TV

| Rule | Why |
| --- | --- |
| **Remote only.** Every control is reachable with the arrows, and the focused one is always obvious: it grows, gets a ring and a glow | There is no pointer on a TV |
| **Animate `transform` and `opacity` only**, on small elements. No canvas or WebGL, no large moving layers | A full-screen shader ran at 3 to 4 frames a second; see [the measurements](../../docs/architecture.md#launcher-rendering-budget) |
| **Colours are tokens** in `src/design/tokens.css`. The light theme overrides them under `.theme-light`, so a new colour needs a value for both themes | One palette, two themes |
| **The bridge drawing's shape follows the model, its finish follows the theme**: white on dark, black on light | The device must stand out from the background |
| **Respect Reduce motion** (Help): looping animation stops and a still pose is shown | Some viewers need it |
| **No bridge state and no secrets in the launcher.** It renders what the service says | The service owns the session |

## Settings in the address or storage

| Name | Where | Meaning |
| --- | --- | --- |
| `VITE_REPORT_URL` | build time | Development only. Where to post measurements |
| `VITE_PROBE` | build time | Development only. Run the effect probe |
| `light-flow-sync.reduce-motion` | local storage | The Reduce motion choice |
| `light-flow-sync.theme` | local storage | Appearance: `auto` (light from 07:00 to 19:00, dark otherwise), `light` or `dark` |
| `light-flow-sync.bridge-model` | local storage | Model id of the chosen bridge, for the drawing |

Fonts and their licenses: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
