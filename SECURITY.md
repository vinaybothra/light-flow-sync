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
| The test tooling in `tv/core.tests/`, including the mock bridge. It runs only on a developer's computer, on the loopback interface | Reports accepted |
| The Hue Bridge firmware, Samsung's TV firmware, and the third-party installer used to sideload the package | Out of scope. Report those to their makers |

## For people using the app

| Question | Answer |
| --- | --- |
| 🎬 **Is my viewing recorded?** | No. The app reads the average colour of a few small blocks near the screen edges, turns them into light colours and sends those to your bridge. No picture is stored or sent anywhere |
| 🌐 **What leaves my home network?** | Only a lookup of the bridge's address, described below. There are no accounts, analytics or ads |
| 🔐 **Is the connection encrypted?** | Yes. Setup and settings use HTTPS, and the live colours use DTLS 1.2 (AES-128-GCM), the encrypted streaming mode Hue requires |
| 🪪 **Could another device pretend to be my bridge?** | The bridge's certificate must name your bridge, and the app remembers that certificate when you pair. If a different one appears later, the app stops and asks you to pair again. Like every Hue app, it trusts the bridge it finds the first time you pair |
| 🔑 **Where is the Hue key kept?** | In the app's private storage on the TV, which other apps cannot read. It is never logged, shown or sent anywhere but the bridge. Anyone holding it could control your lights, as with any Hue app |
| 💡 **Does it change my Hue setup?** | It does not edit your rooms, scenes or automations. Pairing adds one app entry to the bridge. While syncing it drives the lights of the entertainment area you chose, and it puts them back the way they were when it stops |
| 📺 **Does it touch anything else on the TV?** | No. It does not read or change your other apps, settings or recordings. Uninstalling removes it and its settings |
| 🛠️ **Is Developer Mode a risk?** | Developer Mode accepts installs only from the one computer address you typed in. The app keeps working after you turn it off and restart, so you can switch it off after installing and back on to update. See the [install guide](docs/install.md) |
| 📦 **Why trust a package from outside the Samsung store?** | Samsung has not reviewed it, so you are trusting the publisher. The code is public, every change goes through a pull request with tests, and the repository runs CodeQL, secret scanning and Dependabot |

For the same questions answered side by side with the official Hue Sync TV app, see
[privacy and security compared](docs/privacy-comparison.md).

## What the TV app sends outside your home network

Only a lookup of the bridge's address. Setup looks for the bridge on your network first
(mDNS) and, if that finds nothing, asks Philips' public discovery service
`discovery.meethue.com`, which answers with the bridge's local address. Automatic
reconnect uses mDNS on each attempt and that public lookup at most once an hour. The
lookup carries no key or personal data, but Philips sees your home's public IP address.
Nothing else leaves the home network: the pairing key, the picture and the colours go
only to the bridge.
