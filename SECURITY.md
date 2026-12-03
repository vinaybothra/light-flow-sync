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

In scope: the TV service and launcher, the engine in `tv/core/`, the packaging scripts
and the bridge probe, including how they store the pairing key and verify the bridge.

Out of scope: the Hue Bridge firmware, Samsung's TV firmware, and the third-party
installer used to sideload the package. Report those to their makers.
