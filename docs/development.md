# Development

Toolchain, conventions and how to run things.

**On this page:** [Layout](#layout) · [Engine](#engine) ·
[Launcher and package](#launcher-and-package) · [Bridge probe](#bridge-probe) ·
[What never goes in the repository](#what-never-goes-in-the-repository) ·
[Conventions](#conventions)

## Layout

| Path | What it holds |
| --- | --- |
| `docs/` | Design and development notes |
| `hue/` | Python reference of the protocol; mock bridge for the tests |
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

Needs the .NET SDK 6.0.4xx (`global.json` pins it), Python 3.9 or later and OpenSSL 3
on the `PATH`.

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

> [!IMPORTANT]
> Some files are third-party code under their own licenses. Keep `tv/licenses/` and
> [`tv/THIRD_PARTY_NOTICES.md`](../tv/THIRD_PARTY_NOTICES.md) in place.

## Launcher and package

Needs Node.js 20 or later.

```bash
cd tv/app && npm ci
npm run typecheck
npm run build                       # tv/app/dist, served by any static file server
tv/packaging/build.sh               # dist/LightFlowSync-<version>.wgt (run from the repository root)
```

Off the TV the launcher talks to a mock of the service, chosen with `?state=`; the
states are listed in [`tv/app/README.md`](../tv/app/README.md).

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
  the engine tests, the service build and the launcher build on every pull request.
- Small commits with a message that says what changed and why.
- Update the README or the relevant document in the same pull request when behaviour,
  setup or structure changes.
- Code that talks to a bridge checks its identity first and fails closed.
- Anything that changes the lights saves their state first and restores it afterwards,
  including on errors.
