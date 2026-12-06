<div align="center">

<img src="tv/service/shared/res/light-flow-sync.png" alt="Light Flow Sync icon: a TV in a full field of glowing colour" width="112">

<h1>Light Flow Sync</h1>

<p><b>Philips Hue lights that follow the picture on a Samsung TV.</b><br>
An app that runs on the TV itself. No HDMI sync box, no camera, no subscription.</p>

<p>
<a href="https://github.com/vinaybothra/light-flow-sync/actions/workflows/ci.yml"><img alt="CI status" src="https://img.shields.io/github/actions/workflow/status/vinaybothra/light-flow-sync/ci.yml?branch=main&label=CI"></a>
<a href="LICENSE"><img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-22c55e"></a>
<img alt="Status: early development" src="https://img.shields.io/badge/status-early%20development-f59e0b">
<a href="docs/supported-devices.md"><img alt="Supported devices" src="https://img.shields.io/badge/Samsung%20TV-supported%20devices-1428a0"></a>
<img alt="Hue Entertainment API" src="https://img.shields.io/badge/Hue-Entertainment%20API-7c3aed">
<a href="#support-the-project"><img alt="Buy me a coffee" src="https://img.shields.io/badge/%E2%98%95%20Buy%20me%20a%20coffee-support-ffdd00"></a>
</p>

<p>
<a href="#why-light-flow-sync">Why</a> ·
<a href="#how-it-works">How it works</a> ·
<a href="#install-on-a-tv">Install</a> ·
<a href="#how-to-use">How to use</a> ·
<a href="#build-from-source">Build</a> ·
<a href="#faq">FAQ</a> ·
<a href="CONTRIBUTING.md">Contribute</a> ·
<a href="#support-the-project">Support</a>
</p>

<p>
<a href="https://github.com/sponsors/vinaybothra"><img alt="Sponsor on GitHub" src="https://img.shields.io/badge/Sponsor%20on%20GitHub-%E2%9D%A4-db61a2?logo=githubsponsors&logoColor=white&style=for-the-badge"></a>
<a href="https://buy.polar.sh/polar_cl_RYFwBrxlDU47v4LEdUtZPtacWpb6weADnyRZl0MqRwI"><img alt="Buy me a coffee on Polar" src="https://img.shields.io/badge/%E2%98%95%20Buy%20me%20a%20coffee-Polar-0062ff?style=for-the-badge"></a>
</p>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/images/home-syncing-light.jpg">
  <img src="docs/images/home-syncing.jpg" alt="The launcher on the TV while sync is on: the TV with each light of the area drawn as it is, a strip around the screen and two floor lamps with their colour zones, in the colours being sent now, and tiles for Area, Colour, Response, Brightness and Help" width="880">
</picture>

</div>

> [!NOTE]
> **Early development.** Expect rough edges. See the
> [supported devices](docs/supported-devices.md), and
> [tell us how it goes on yours](https://github.com/vinaybothra/light-flow-sync/issues/new?template=tv_compatibility.yml).

> [!IMPORTANT]
> **Light Flow Sync is free and open source,** with no ads, no account and no tracking,
> and it can only grow with your support: every new TV it
> works on has to be bought or borrowed and set up by hand. If it saved you a sync box,
> **[❤ sponsor it on GitHub](https://github.com/sponsors/vinaybothra)** or **[☕ buy me a coffee](https://buy.polar.sh/polar_cl_RYFwBrxlDU47v4LEdUtZPtacWpb6weADnyRZl0MqRwI)** and help fund
> [what comes next](#whats-next).

## Why Light Flow Sync

| Feature | What it means for you |
| --- | --- |
| 📺 **Runs on the TV** | No HDMI sync box between your sources and the TV, and no camera pointed at the screen |
| 🎮 **Every source** | Built-in apps, HDMI inputs and protected streaming video all drive the lights |
| 🏠 **Stays at home** | The TV streams to the bridge on your network. No account and no subscription. Only a lookup of the bridge's address can go outside ([FAQ](#faq)) |
| 🔐 **Careful with your bridge** | Checks the bridge's identity before it sends the pairing key, and restores your lights when sync stops |
| 🎛️ **Made for the remote** | Setup, settings and diagnostics are all driven with the arrows, **OK** and **Back** |
| 🔓 **Open source** | MIT licensed, with tests that run against a mock bridge on any computer |

## How it works

The TV measures its own picture and streams the colours to a Hue Bridge over your home
network. The picture and the colours never leave your home.

```mermaid
flowchart LR
  subgraph TV["On your Samsung TV"]
    direction LR
    C["<b>1. Capture</b><br/>The video processor reports<br/>the colours at the screen edges"]
    M["<b>2. Map</b><br/>Each colour is matched<br/>to a light by its position"]
    C --> M
  end
  M -->|"<b>3. Stream</b><br/>25 times a second"| B["<b>Hue Bridge</b>"]
  B --> L["<b>Your lights</b>"]
```

| Step | What happens |
| --- | --- |
| **1. Capture** | Recent Samsung TVs can report the average colour of small blocks of the picture straight from the video processor. This works for every source, including HDMI inputs and protected streaming video |
| **2. Map** | Samples around the screen edge are matched to the channels of a Hue entertainment area by position, then shaped by your Colour, Response and Brightness settings |
| **3. Stream** | Colours go to the bridge with the Hue Entertainment API: DTLS 1.2 with a pre-shared key, HueStream v2 frames, 25 times a second |

> [!TIP]
> **Want the full picture?** [docs/architecture.md](docs/architecture.md) has the diagrams:
> [the parts and how they talk](docs/architecture.md#at-a-glance),
> [a session step by step](docs/architecture.md#a-session-step-by-step),
> [what happens when you press Start](docs/architecture.md#the-menu-holds-the-lights) and
> [how pairing keys are protected](docs/architecture.md#trust-and-secrets).

## Install on a TV

### You need

| | Requirement |
| --- | --- |
| 📺 | A supported Samsung TV, with Developer Mode on |
| 🌉 | A Hue Bridge Pro or Hue Bridge (second generation), with an entertainment area created in the Hue app |
| 💻 | A Mac, Windows or Linux computer on the same network, to install the package |

The TVs, bridges and lights are listed in [supported devices](docs/supported-devices.md).

### Install

Install it once with [Apps2Samsung](https://github.com/Apps2Samsung/Apps2Samsung), a free
installer for Samsung TVs. The [install guide](docs/install.md) walks through each step:

1. Turn on Developer Mode on the TV: in **Apps**, open **App Settings** at the very bottom, type **1 2 3 4 5**, switch it on with your computer's IP address, and restart the TV.
2. Get Apps2Samsung for Mac, Windows or Linux.
3. With Apps2Samsung installed, use these two buttons. The first adds the signed Light Flow
   Sync list (check the key fingerprint in the [guide](docs/install.md#3-add-the-light-flow-sync-list)
   and approve it). The second opens Light Flow Sync's install sheet: pick your TV and choose
   **Install**. The first time, you sign in to Samsung once so Apps2Samsung can make the
   signing certificate for your TV.

<p>
<a href="https://apps2samsung.com/source/?url=https%3A%2F%2Fvinaybothra.github.io%2Flight-flow-sync%2Frepository.json.signed"><img alt="Add the Light Flow Sync list to Apps2Samsung" src="https://img.shields.io/badge/1.%20Add%20the%20list-Apps2Samsung-0f9d58?style=for-the-badge"></a>
<a href="https://apps2samsung.com/install/?app=LtFlowSync.ui"><img alt="Install Light Flow Sync with Apps2Samsung" src="https://img.shields.io/badge/2.%20Install-Light%20Flow%20Sync-7c3aed?style=for-the-badge"></a>
</p>

Updates appear in Apps2Samsung next to the installed version. Packages are also on the
[releases page](https://github.com/vinaybothra/light-flow-sync/releases), or you can
[build one yourself](#build-from-source).

## How to use

You drive the app with the TV remote: the arrows move, **OK** selects, **Back** goes back
or closes.

### 1. Set up once

Choose **Find my bridge**, pick your bridge from the list, choose **Pair**, and press the
round button on top of the bridge when the screen asks. Then pick the entertainment area
around the TV. Moving to an area makes its lights flash, so you can tell them apart.
If the search finds no bridge, choose **Enter its IP address** and type the address
shown in the Hue app with the remote (Up and Down, or the number keys).

<img src="docs/images/setup-link-button.jpg" alt="Setup, Link step: the screen asks you to press the button on the bridge, next to a 3D drawing of the bridge" width="720">

### 2. Choose how it looks

| Setting | What it changes |
| --- | --- |
| **Area** | Which entertainment area follows the TV |
| **Colour** | Average is calm, Dominant is bolder |
| **Response** | How quickly the lights react |
| **Brightness** | How far dark scenes are lifted |

Moving through the options shows a preview. For Response, a small graph under the TV shows
the picture cutting between two scenes and how the light follows each cut. Nothing is
saved until you press **OK**, and **Back** leaves the setting as it was. While sync is
running, the Brightness screen shows each level on your lights.

<img src="docs/images/settings-brightness.jpg" alt="Brightness picker with a live preview of the highlighted level" width="720">

### 3. Start sync

Choose **Start sync**. When the TV confirms, the menu closes and the lights follow the
picture. Colours hold still while the menu is open. Out of the box sync runs from 17:00
to 05:00; before 17:00, Home says when it starts. Set **Help → Advanced → Active hours**
to **Always** to sync at any time.

<img src="docs/images/home-idle.jpg" alt="Home screen when sync is off, with Start sync selected" width="720">

### 4. Stop sync

Open the app again and choose **Stop sync**. The lights return to how they were before.
**Back to the picture** closes the menu and leaves sync running.

If you turn the TV off while sync is on, the lights follow your choice under
**Help → Advanced → When the TV turns off**:

| Choice | What the lights do |
| --- | --- |
| **Restore my lights** | Go back to how they were before sync |
| **Turn lights off** (default) | Switch off with the TV |
| **Sunset** | Go back to how they were, then fade to off over 30 minutes, like a sunset |
| **A scene** | Show a Hue scene you pick. A scene sets every light in its room |

This happens about five seconds after the screen goes dark, and sync picks up again when
the TV is back on.

### 5. Pauses and other apps

- **When the picture is still.** Choose a light effect under **Help → Advanced → When the
  picture is still** (Candle, Fireplace, Underwater, Cosmos or Enchant). After 30 seconds of a paused or
  unchanging picture, sync rests and the lights play that effect. They follow the picture
  again within a few seconds of it moving. The default is **Fireplace**; **Keep the colours** holds the last colours instead.
- **When another app takes the lights.** If the Hue app or another sync app starts on the
  same lights, this app steps aside without touching them. Home says another app is
  using your lights, and sync carries on by itself once they are free.

### 6. Help

| Item | What it does |
| --- | --- |
| **Diagnostics** | One screen to photograph for a report: whether sync is working, the TV (model, year, Tizen), the bridge (model, software), the area's lights and switches, capture-to-light timings, the settings you changed, and messages that open in full. A QR code opens a new issue on your phone with these details filled in. It shows no addresses, serial numbers or ids |
| **Lights and accessories** | Each light of the area and whether it answers, your dimmer switches, and the battery of your accessories. Moving to a light makes it blink, so you can see which one it is |
| **Advanced** | The settings below, each already set for an evening at home |
| **Reset pairing** | Forget the bridge and set up again. Your lights and the Hue app are not changed |

<img src="docs/images/help.jpg" alt="Help screen with Diagnostics, Lights and accessories, Advanced and Reset pairing" width="720">

If a light stops answering, Home shows a note such as "1 light not responding", and the
room map draws that light dashed and grey. The note opens **Lights and accessories**.
If the background service stops answering, the launcher says so, and carries on by itself
once it is back.
Moving through the areas in setup or in the Area picker makes that area's lights flash,
too.

**Dimmer switches.** While sync runs, a Hue dimmer switch steers it: **brighten** and
**dim** step sync's brightness (100, 80, 60, 45, 30, 20 or 10 %, kept for next time), and
**Off** (or the power button) stops sync and turns the lights off. When sync is off, the
switch works as usual. Every dimmer switch on the bridge does this, except one the Hue app
set up only for rooms without a synced light. Each switch has its own row under **Lights
and accessories**, where OK turns it on or off for sync.

<img src="docs/images/lights.jpg" alt="Lights and accessories: three lights marked Connected, one with a firmware update ready, a dimmer switch at 100 percent battery, and a room map with the focused lamp highlighted" width="720">

### 7. Advanced

Ten settings on one screen. Each starts at the choice that suits most evenings at home, so
a new install already sleeps through the day, softens flashes and dims at night. Back on any
screen names where it goes.

| Setting | Default | Choices |
| --- | --- | --- |
| **When the TV turns off** | Turn lights off | Turn off, restore, fade out over 30 minutes, or recall a scene |
| **When the picture is still** | Fireplace | Keep the colours, or play Candle, Fireplace, Underwater, Cosmos or Enchant |
| **Brightness per light** | Full range | For each light, a most (100, 80, 60, 40 or 20 %) and a least (off, 5, 10 or 20 %). The least keeps the light in the colour it last showed. Moving through the values shows them on that light |
| **Dark scenes** | Warm glow | **Follow the picture**. **Go dark**: a light switches off when its part of the picture is nearly black. **Warm glow**: when the whole picture is dark, every light keeps a soft 2700 K glow |
| **Flash limiter** | On | **On**: a sudden full-screen flash brightens over about 400 ms instead of at once. Colour still changes at once, and nothing slows a fall to dark |
| **Picture shape** | Full screen | **Full screen** reads the whole picture. **Cinema** reads inside bars above and below (up to 2.76:1). **4:3** reads inside bars at the sides. **Auto** finds the bars itself, and a dark scene is never taken for bars |
| **Active hours** | From 17:00 until 05:00 | **Always**, **after sunset** (from the bridge's location) or **from 17:00, 18:00, 19:00 or 20:00**, until 05:00. Outside them, sync waits and leaves your lights alone, and Home says when it starts. At 05:00 the lights are restored, even while a still-picture effect plays |
| **Night comfort** | From 18:00 | **Off**, or **from 18:00, 19:00, 20:00, 21:00, 22:00, 23:00 or 00:00** until 06:00: 40 % dimmer, white and pale light turned warm (2700 K) while strong colours keep their hue, and the flash limiter on. It fades in and out over a minute |
| **Appearance** | Auto | Auto, Light or Dark. Auto is light from 07:00 to 19:00 |
| **Reduce motion** | Off | **On**: screens change without animation |

<img src="docs/images/advanced.jpg" alt="Advanced screen: ten cards, each with its current value, for when the TV turns off, when the picture is still, brightness per light, dark scenes, flash limiter, picture shape, active hours, night comfort, appearance and reduce motion" width="720">

After sunset needs the bridge to know where it is: set the location in the Hue app. If the
bridge drops off the network while sync runs (a reboot, a new address, Wi-Fi gone), sync
ends the session after 20 seconds, finds the bridge again, and carries on by itself.

<sub>The pictures come from the launcher running in a browser against its built-in mock of
the service, so the lights and area names are made up.</sub>

## Build from source

| To build | You need |
| --- | --- |
| The package | .NET SDK 6.0.4xx (pinned in `global.json`; the Tizen .NET SDK needs 6.0), Node.js `^20.19.0 \|\| >=22.12.0` (Vite 8; CI uses 22), Python 3.9 or later |
| The engine tests | The above, Python 3.9.2 or later with the packages in `tv/core.tests/requirements.txt` for the mock bridge, and OpenSSL 3 on the `PATH` |
| The bridge probe | Python 3.11 or later |

### The package

```bash
tv/packaging/build.sh        # writes dist/LightFlowSync-<version>.wgt
```

The version comes from the [`VERSION`](VERSION) file, and `build.sh` writes it into every
manifest. A release build always runs a clean `npm ci`, ignores `VITE_*` settings, and
is refused if it contains development code or lacks a licence notice. Releases are built
by CI from a version tag.

The launcher also runs in a desktop browser against a built-in mock of the service; see
[tv/app/README.md](tv/app/README.md).

### The engine and its tests

```bash
python3 -m venv .venv && .venv/bin/pip install -r tv/core.tests/requirements.txt
export MOCK_BRIDGE_PYTHON="$PWD/.venv/bin/python"
dotnet test tv/core.tests/Core.Tests.csproj -c Release
dotnet build tv/service/Service.csproj -c Release
```

The tests start a mock bridge with real HTTPS and DTLS on the loopback interface. They
do not look for a bridge on the network and never touch real lights. More in
[docs/development.md](docs/development.md).

<details>
<summary><b>Check your bridge from a computer, without a TV</b></summary>

<br>

```bash
cd tools/bridge-probe
python3 -m venv .venv && .venv/bin/pip install -r requirements.txt
.venv/bin/python bridge_probe.py discover
.venv/bin/python bridge_probe.py --host <ip> check
.venv/bin/python bridge_probe.py --host <ip> --bridge-id <id> pair
.venv/bin/python bridge_probe.py stream --area "<area name>" --seconds 10
```

`stream` saves the state of the lights, shows a ten-second test pattern, and restores
them. Every command and safety check is described in
[tools/bridge-probe/README.md](tools/bridge-probe/README.md).

</details>

## Repository layout

| Path | What it is |
| --- | --- |
| [`tv/app/`](tv/app) | The launcher: setup, start and stop, settings and diagnostics. React and TypeScript, driven by the remote |
| [`tv/service/`](tv/service) | The background service on the TV: colour sampler, settings, bridge session |
| [`tv/core/`](tv/core) | Portable engine: mapping, colour, HueStream, DTLS, pairing, bridge trust. No TV dependencies |
| [`tv/shared/`](tv/shared) | The key and value protocol between the launcher and the service |
| [`tv/core.tests/`](tv/core.tests) | Tests for the engine, with a mock bridge. They run on a computer |
| [`tv/packaging/`](tv/packaging) | Builds the launcher and the service into one `.wgt` package |
| [`tools/bridge-probe/`](tools/bridge-probe) | Command-line check of a bridge's Entertainment API: pairing, areas, a test stream |
| [`docs/install.md`](docs/install.md) | Installing, updating and removing the app |
| [`docs/supported-devices.md`](docs/supported-devices.md) | The supported TVs, Hue Bridges and lights |
| [`docs/architecture.md`](docs/architecture.md) | How the system is designed and why |
| [`docs/development.md`](docs/development.md) | Toolchain, conventions and how to run things |
| [`tv/THIRD_PARTY_NOTICES.md`](tv/THIRD_PARTY_NOTICES.md) | Third-party code in the engine and its licenses |
| [`VERSION`](VERSION), [`CHANGELOG.md`](CHANGELOG.md) | The version every part is built with, and what changed in each release |
| [`.github/`](.github) | CI, the release workflow, Dependabot, issue forms and the pull request template |

## Configuration

| Name | Used by | Meaning |
| --- | --- | --- |
| `HUE_BRIDGE_HOST` | bridge probe | Bridge address, instead of `--host` |
| `HUE_BRIDGE_ID` | bridge probe | Bridge id, instead of `--bridge-id` |
| `MOCK_BRIDGE_PYTHON` | engine tests | Python that runs the mock bridge. Defaults to `python3` |

> [!IMPORTANT]
> Pairing credentials are written to a gitignored file with owner-only permissions. Never
> commit credentials, signing certificates or device addresses.

## Limitations

- **Several colours a second, not one per frame.** The sampler reads two small blocks at
  a time and needs tens of milliseconds per read. Smoothing fills the gaps.
- **One app at a time.** Only one client can stream to an entertainment area. When
  another app takes the lights, this one waits and starts again once they are free.
- **The sampler is not a public interface.** A TV firmware update could remove it.
- **Sideloading only.** Installing needs Developer Mode, a one-time Samsung sign-in, and a
  signing certificate bound to that TV. Updates need Developer Mode on again.

## FAQ

<details>
<summary><b>Does it work with Netflix, HDMI inputs and game consoles?</b></summary>

<br>

The colours come from the TV's video processor after the picture is decoded, so built-in
apps, HDMI inputs and protected streaming video all work. With Game Mode on, the TV
settles more slowly and the app waits a little longer between readings.

</details>

<details>
<summary><b>Can I use it at the same time as the official Hue Sync app?</b></summary>

<br>

Not on the same lights at the same moment: a Hue entertainment area takes one stream at
a time. If you start the other app, this one steps aside, leaves the lights alone and
starts again by itself when the other app stops.

For how the two apps compare on accounts, data, the pairing key and updates, see
[privacy and security compared](docs/privacy-comparison.md).

</details>

<details>
<summary><b>Does anything leave my home network?</b></summary>

<br>

Only a lookup of the bridge's address. Everything else stays between the TV and your Hue
Bridge on your local network.

| When | What the TV does |
| --- | --- |
| Setup searches for the bridge | Looks on your network first (mDNS). If that finds nothing, asks Philips' public discovery service, `discovery.meethue.com`, which answers with the bridge's address on your network |
| The bridge has gone missing | Looks on your network each time it tries again, and asks the public service at most once an hour |

That lookup is an ordinary HTTPS request, so Philips sees your home's public IP address.
Nothing else leaves your home network: not the picture, the colours, the pairing key or
your settings. The app also talks to the TV's own device interface to notice when the TV
turns off. There is no account and no analytics.

</details>

<details>
<summary><b>Can my lights turn off when I turn the TV off?</b></summary>

<br>

Yes. Choose **Help → Advanced → When the TV turns off → Turn lights off**, or **Sunset** to let them dim
over 30 minutes. The TV reports standby a few seconds after the power button, and the
lights in the entertainment area follow then. **Stop sync** always puts your lights back
instead.

</details>

<details>
<summary><b>Will it work on my TV?</b></summary>

<br>

If it is in the [supported devices](docs/supported-devices.md), yes. If not, it may
still work: a Samsung TV with Tizen 5.0 or newer whose video processor exposes the colour
sampler should. Try it and
[file a compatibility report](https://github.com/vinaybothra/light-flow-sync/issues/new?template=tv_compatibility.yml),
whether it works or not.

</details>

<details>
<summary><b>Why is it not in the Samsung app store?</b></summary>

<br>

It relies on a TV interface that is not public, so for now it is installed in Developer
Mode instead.

</details>

## Contributing

Bug reports, TV compatibility reports and pull requests are welcome.

| If you have | Go here |
| --- | --- |
| 🐞 Something broken | [Open a bug report](https://github.com/vinaybothra/light-flow-sync/issues/new?template=bug_report.yml) |
| 📺 Tried it on your TV | [Send a compatibility report](https://github.com/vinaybothra/light-flow-sync/issues/new?template=tv_compatibility.yml) |
| 💡 An idea | [Suggest a feature](https://github.com/vinaybothra/light-flow-sync/issues/new?template=feature_request.yml) |
| 💬 A question | [Start a discussion](https://github.com/vinaybothra/light-flow-sync/discussions) |
| 🔒 A security problem | [Report it privately](SECURITY.md) |

Read [CONTRIBUTING.md](CONTRIBUTING.md) before your first pull request. Everyone taking
part follows the [Code of Conduct](CODE_OF_CONDUCT.md).

## Support the project

Light Flow Sync is free and stays free, with no ads, no account and no tracking. The next
steps cost real money: TVs to test on, and the time to make it work on each of them. If it saved you a sync box or a subscription, your support
is what decides how far it goes.

<p>
<a href="https://github.com/sponsors/vinaybothra"><img alt="Sponsor on GitHub" src="https://img.shields.io/badge/Sponsor%20on%20GitHub-%E2%9D%A4-db61a2?logo=githubsponsors&logoColor=white&style=for-the-badge"></a>
<a href="https://buy.polar.sh/polar_cl_RYFwBrxlDU47v4LEdUtZPtacWpb6weADnyRZl0MqRwI"><img alt="Buy me a coffee on Polar" src="https://img.shields.io/badge/%E2%98%95%20Buy%20me%20a%20coffee-Polar-0062ff?style=for-the-badge"></a>
</p>

| Option | Best for |
| --- | --- |
| **GitHub Sponsors** | You have a GitHub account. One-off or monthly, and all of it reaches the project |
| **Polar** | No GitHub account needed. Pay by card, any amount |

### What's next

Ideas for what comes next. Support decides how soon each one arrives; a 👍 on its issue
helps decide which comes first.

| | Idea | What it would add |
| --- | --- | --- |
| 📺 | **More Samsung TVs** | Support for more models and years, starting with 2022 to 2025 TVs. Each one has to be bought or borrowed |
| ⚡ | **Smoother colours** | More readings a second on TVs that allow it, and better tuning for Game Mode |
| 🌐 | **Other TV brands** | Sync on LG (webOS), Google TV, Android TV and Philips TVs, which people keep asking for |
| 💡 | **More lights** | Other light strips and lamps besides Hue, such as WLED |

> [!NOTE]
> **Other TV brands** and **More lights** are open questions. Each platform decides what an
> app may see of the picture, and nobody knows yet whether these can work. They will be
> looked into, with no promise that they will happen.

Not in a position to give? A ⭐ on the repository, or a
[compatibility report](https://github.com/vinaybothra/light-flow-sync/issues/new?template=tv_compatibility.yml)
for your TV, helps just as much.

## License

Light Flow Sync is released under the [MIT License](LICENSE). Third-party components keep
their own licenses, listed in [tv/THIRD_PARTY_NOTICES.md](tv/THIRD_PARTY_NOTICES.md).

## Acknowledgements

Third-party notices are in [tv/THIRD_PARTY_NOTICES.md](tv/THIRD_PARTY_NOTICES.md), and the
license texts ship inside the package.

| Project | License | What it gave this one |
| --- | --- | --- |
| [Apps2Samsung](https://github.com/Apps2Samsung/Apps2Samsung) | GPL-3.0 | Signs and installs packages on a TV in Developer Mode |
| [tizen-os-ambilight](https://github.com/exzos28/tizen-os-ambilight) | MIT | Documents the sampler interface |
| [hue-entertainment](https://pypi.org/project/hue-entertainment/) | Apache-2.0 | The Python client the bridge probe uses |

---

<sub>This project is not affiliated with or endorsed by Signify, Philips or Samsung.
Philips Hue is a trademark of its owner.</sub>
