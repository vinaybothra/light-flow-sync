# Development

Toolchain, conventions and how to run things.

**On this page:** [Layout](#layout) · [Engine](#engine) ·
[Launcher and package](#launcher-and-package) · [Bridge probe](#bridge-probe) ·
[What never goes in the repository](#what-never-goes-in-the-repository) ·
[Conventions](#conventions) · [Releases](#releases)

## Layout

| Path | What it holds |
| --- | --- |
| `docs/` | Design and development notes |
| `tools/bridge-probe/` | Command-line check of a bridge (Python) |
| `tv/core/` | Portable engine (`netstandard2.0`) |
| `tv/service/` | Background service for the TV (`tizen50`) |
| `tv/shared/` | Launcher and service protocol |
| `tv/core.tests/` | Engine tests (`net6.0`, run on a computer), fixtures and the mock bridge |
| `tv/build/` | Shared MSBuild targets |
| `tv/licenses/` | License texts that ship in the package |
| `tv/app/` | Web launcher (React, TypeScript, Vite) |
| `tv/packaging/` | Builds launcher and service into one `.wgt` |
| `.github/` | CI workflow, issue forms and pull request template |

Each tool and app keeps its own README next to its code. The top-level README stays
short and links down.

## Engine

| Tool | Version | Why |
| --- | --- | --- |
| .NET SDK | 6.0.4xx, pinned in `global.json` | The Tizen .NET SDK (`Tizen.NET.Sdk` 1.1.9, `tizen50`) builds the service only with .NET 6 |
| Python | 3.9.2 or later | Runs the mock bridge. `cryptography` 51 needs 3.9.2 or later |
| OpenSSL | 3, on the `PATH` | The independent DTLS peer in the integration tests. macOS's own `openssl` is LibreSSL and cannot do it |

```bash
python3 -m venv .venv
.venv/bin/pip install -r tv/core.tests/requirements.txt
export MOCK_BRIDGE_PYTHON="$PWD/.venv/bin/python"

dotnet test tv/core.tests/Core.Tests.csproj -c Release     # engine tests
dotnet build tv/service/Service.csproj -c Release           # service package
```

The first build downloads the Tizen .NET SDK and reference packages from NuGet. The
service builds to `tv/service/bin/Release/tizen50/` as a `.tpk`; `tv/packaging/build.sh`
combines it with the launcher into the installable `.wgt`.

The integration tests start the mock bridge (`tv/core.tests/mock_bridge.py`) with that
Python. It answers HTTPS itself and uses `openssl s_server` as an independent DTLS peer,
so without OpenSSL 3 those tests fail.

### Test fixtures

The engine tests compare against JSON fixtures in `tv/core.tests/fixtures/`. They are
frozen: recorded once from an earlier Python implementation that drove real lights, and
from a frozen copy of an earlier C# sampler for capture. Do not change expected values
to match the engine. CI checks the capture fixture against its reference. See [`tv/core.tests/fixtures/README.md`](../tv/core.tests/fixtures/README.md).

> [!IMPORTANT]
> Some files are third-party code under their own licenses. Keep `tv/licenses/` and
> [`tv/THIRD_PARTY_NOTICES.md`](../tv/THIRD_PARTY_NOTICES.md) in place.

## Launcher and package

Needs Node.js `^20.19.0 || >=22.12.0`, the range Vite 8 supports. CI uses Node 22.

```bash
cd tv/app && npm ci
npm run lint && npm test            # ESLint and Vitest
npm run build                       # release launcher in tv/app/dist, no mock
npm run build:demo                  # the same with the browser mock, for screenshots
tv/packaging/build.sh               # dist/LightFlowSync-<version>.wgt (run from the repository root)
```

`npm run dev` and `npm run build:demo` talk to a mock of the service, chosen with
`?state=`; the states are listed in [`tv/app/README.md`](../tv/app/README.md). The release
build has no mock: off a TV it shows "Not on a TV".

The launcher must run on the oldest supported TV: Tizen 5.0 (2019), whose web engine is
Chromium 63. TVs up to 2022 have Chromium 63, 69, 76 or 85. So:

| | How |
| --- | --- |
| Syntax | Vite builds for `chrome63`. Both builds then run `scripts/check-old-tv.mjs`, which fails if `dist/assets/app.js` needs anything newer than ECMAScript 2018 |
| Browser APIs | `tsconfig.json` lists only the ES2018 library, so TypeScript rejects newer calls such as `flatMap` or `Object.fromEntries` |
| Inline styles | The build lowers newer CSS only in stylesheets, not in React `style` props, which ship as written. Keep layout in the stylesheets. `check-old-tv.mjs` also fails the build on an inline `inset`, which Chromium before 87 ignores |
| Flex `gap` | Chromium before 84 ignores it in flex layouts. The build adds margin rules for those engines (`src/design/flexGap.ts`), and `main.tsx` switches them on only where `gap` does nothing. Put text that sits next to another element in its own `<span>` |
| Drawing | `tv/app/scripts/check-old-engines.mjs` opens every screen in real Chromium 63, 69, 76 and 85 and fails on script errors or a broken layout. GitHub runs it every Monday on `main` (`.github/workflows/old-engines.yml`); start it by hand from the Actions tab before merging a layout change |

The version comes from the top-level `VERSION` file. `build.sh` writes it into
`config.xml`, `tizen-manifest.xml` and `package.json`, passes it to the launcher and the
service, and `pack.py` refuses a package whose parts disagree.

### Measuring on the TV

A TV is much slower than a computer, so effects are measured on the TV, not judged on
a desk. Diagnostics shows the launcher's frame rate and the capture-to-light time while
sync runs.

> [!NOTE]
> The repository holds release code only. Every package `build.sh` makes is a release:
> it contains no address and asks for no network access, and `pack.py` refuses one that
> carries development-only code.

## Bridge probe

Needs Python 3.11 or later (its `hue-entertainment` dependency does).

```bash
cd tools/bridge-probe
python3 -m venv .venv
.venv/bin/pip install -r requirements.txt
.venv/bin/python bridge_probe.py --help
```

`discover` and `check` only read. `pair` needs the link button.

> [!WARNING]
> `stream` changes the lights for a few seconds and restores them. Do not run it while
> another app is streaming to the same area.

## What never goes in the repository

| Never commit | Do this instead |
| --- | --- |
| Pairing credentials (`.hue_credentials.json`), signing certificates and their passwords | Keep them in gitignored files |
| Addresses, ids or serial numbers of real devices | Take them from flags, environment variables or a gitignored file, and write placeholders such as `<ip>` in documents |
| Built packages and logs | They are build output; `dist/` is gitignored |

> [!CAUTION]
> `.gitignore` covers the usual file names. Check `git status` before each commit anyway.

Keep working notes with device details in `notes/`, which is gitignored.

## Conventions

- Branch from `main` (`feature/…`, `fix/…`, `chore/…`) and open a pull request. CI runs
  the capture fixture check, the engine tests, the launcher's checks
  and build, and the release package build on every pull request; the package is kept
  as a build artifact for 14 days.
- Small commits with a message that says what changed and why.
- Update the README or the relevant document in the same pull request when behaviour,
  setup or structure changes.
- Code that talks to a bridge checks its identity first and fails closed.
- Anything that changes the lights saves their state first and restores it afterwards,
  including on errors.

## Releases

Releases are built by GitHub Actions from a tag, never by hand.

```mermaid
flowchart LR
  V["<b>VERSION</b><br/>and CHANGELOG.md<br/>updated on main"] --> T["<b>Tag</b><br/>for example v0.2.0"]
  T --> W["<b>Release workflow</b><br/>tag must equal v + VERSION<br/>runs build.sh"]
  W --> D["<b>Draft release</b><br/>.wgt and .sha256"]
  D --> P["<b>Owner publishes</b>"]
```

The workflow (`.github/workflows/release.yml`) stops if the tag does not equal `v`
followed by the contents of `VERSION`. The draft's notes are the version's section of
[`CHANGELOG.md`](../CHANGELOG.md).

Publishing a release also runs `.github/workflows/apps2samsung.yml`, which rebuilds the
signed Apps2Samsung list from [`apps2samsung/repository.input.json`](../apps2samsung/repository.input.json)
and serves it on GitHub Pages; a daily run keeps its signature fresh. The list takes the
newest release with a `.wgt`, pre-releases included, so keep exactly one `.wgt` on each
release. The signing key is the `REPO_SIGNING_KEY` secret of the `github-pages`
environment, which only `main` and `v*` tags may deploy from, and its backup stays with
the owner, never in the repository. The generator is pinned to a commit of
`Apps2Samsung/tizen-community-packages`; read the changes before moving `TOOLS_REF`.

Before publishing, check what users will see:

```bash
apps2samsung-cli catalog light flow
```
