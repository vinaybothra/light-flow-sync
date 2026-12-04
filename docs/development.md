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
| `hue/` | Legacy Python reference (an earlier desktop service): generates the engine's test fixtures and runs the mock bridge for the tests |
| `tools/bridge-probe/` | Command-line check of a bridge (Python) |
| `tv/core/` | Portable engine (`netstandard2.0`) |
| `tv/service/` | Background service for the TV (`tizen50`) |
| `tv/shared/` | Launcher and service protocol |
| `tv/core.tests/` | Engine tests (`net6.0`, run on a computer) |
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
| Python | 3.9.2 or later; 3.11 to regenerate fixtures (3.9 and 3.10 also match) | `cryptography` 51 needs 3.9.2 or later. Python 3.12 changed floating-point summation and can change a fixture packet at a rounding boundary |
| OpenSSL | 3, on the `PATH` | The independent DTLS peer in the integration tests. macOS's own `openssl` is LibreSSL and cannot do it |

```bash
python3 -m venv .venv
.venv/bin/pip install -r hue/requirements-dev.txt
export HUESYNC_PYTHON="$PWD/.venv/bin/python"

dotnet test tv/core.tests/Core.Tests.csproj -c Release     # engine tests
(cd hue && "$HUESYNC_PYTHON" -m unittest discover -s tests -t .)   # reference tests
dotnet build tv/service/Service.csproj -c Release           # service package
```

The first build downloads the Tizen .NET SDK and reference packages from NuGet. The
service builds to `tv/service/bin/Release/tizen50/` as a `.tpk`; `tv/packaging/build.sh`
combines it with the launcher into the installable `.wgt`.

Without OpenSSL 3 the Python integration tests are skipped. Set
`HUESYNC_REQUIRE_OPENSSL=1`, as CI does, to make that a failure instead.

### Test fixtures

The engine tests compare against JSON fixtures in `tv/core.tests/fixtures/`, made by
running the Python reference (and, for capture, a frozen copy of an earlier C# sampler).
After changing anything in `hue/huesync/`, regenerate them and review the diff:

```bash
for g in tv/core.tests/generate_*_fixtures.py; do "$HUESYNC_PYTHON" "$g"; done
for g in tv/core.tests/generate_*_fixtures.py; do "$HUESYNC_PYTHON" "$g" --check; done
```

CI runs every generator with `--check`, so a fixture that no longer matches its source
fails the build. See [`tv/core.tests/fixtures/README.md`](../tv/core.tests/fixtures/README.md).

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

The version comes from the top-level `VERSION` file. `build.sh` writes it into
`config.xml`, `tizen-manifest.xml` and `package.json`, passes it to the launcher and the
service, and `pack.py` refuses a package whose parts disagree. A development build
(`REPORT_URL=… tv/packaging/build.sh`) is named `-dev.wgt` and shows `<version>-dev` in
Help, so its reports can be told apart from a release.

### Measuring on the TV

A TV is much slower than a computer, so effects are measured on the TV, not judged on
a desk. A development build reports what it measures to a listener on your computer:

```bash
REPORT_URL=http://<computer-ip>:<port>/report tv/packaging/build.sh           # screen, focus, frame rate, service state
PROBE=1 REPORT_URL=http://<computer-ip>:<port>/report tv/packaging/build.sh   # also switches effects off one at a time
```

Any small HTTP server that logs POST bodies will do as the listener.

> [!NOTE]
> Release builds contain no address and ask for no network access.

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
  the Python reference tests, the fixture checks, the engine tests, the launcher's checks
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
