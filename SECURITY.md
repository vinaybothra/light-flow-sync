# Security policy

Light Flow Sync holds a Hue pairing key and talks to a bridge on your home network, so
security reports are taken seriously.

## Reporting a vulnerability

> [!IMPORTANT]
> Please do not open a public issue for a security problem.

Report it privately through
[GitHub's private vulnerability reporting](https://github.com/vinaybothra/light-flow-sync/security/advisories/new).
Include what an attacker could do, the steps to reproduce, and the version or commit.

You can expect an acknowledgement within a week. Once a fix is ready, it is released and
the advisory is published, with credit to you unless you prefer otherwise.

## Supported versions

| Version | Supported |
| --- | --- |
| Latest release and `main` | Yes |
| Anything older | No |

## Scope

| Part | Status |
| --- | --- |
| The TV app: the service and launcher in `tv/`, the engine in `tv/core/`, the packaging scripts, including how they store the pairing key and verify the bridge | In scope |
| The bridge probe in `tools/bridge-probe/` | In scope |
| `hue/`, an earlier desktop service kept as test tooling only. It generates the engine's test fixtures and runs the mock bridge in the tests; it has no command-line tool or web page and is not part of the TV app | Reports accepted; fixed as reference code |
| The Hue Bridge firmware, Samsung's TV firmware, and the third-party installer used to sideload the package | Out of scope. Report those to their makers |

## What the TV app sends outside your home network

Only a lookup of the bridge's address. Setup looks for the bridge on your network first
(mDNS) and, if that finds nothing, asks Philips' public discovery service
`discovery.meethue.com`, which answers with the bridge's local address. Automatic
reconnect uses mDNS on each attempt and that public lookup at most once an hour. Nothing
else leaves the home network: the pairing key, the picture and the colours go only to
the bridge.
