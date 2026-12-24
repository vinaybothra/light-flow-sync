# Changelog

All notable changes to Light Flow Sync are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.3.1] - 2026-12-24

### Changed

- **New icons.** The launcher's icons now come from [Lucide](https://lucide.dev), one of
  the most used open icon sets, in place of the hand-drawn ones: a palette for Colour, a
  gauge for Response, and matching house, sun, help, play, stop, check and arrow shapes.
  The arrows in the key hints, the tick on a finished setup step and the arrow keys named
  on the bridge address screen are icons too, where they were text characters that each
  TV drew in its own font, and the up and down marks on a bridge address number match
  them. The key hints show the remote's own return arrow in place of the word Back. All
  icons share three sizes and one line weight.
- **Roomier Home cards.** Area, Colour, Response, Brightness and Help have more space
  inside, and each icon sits in its own round badge, clear of the label and the card's
  edge. The five cards are always the same width, and a long area name is shortened with
  an ellipsis. On TVs from 2019 to 2021 the icon used to sit right against the label and
  a long name made the cards uneven; they now look the same as on newer TVs.

### Fixed

- **The layout draws correctly on 2022 and older TVs.** On Tizen 6.5 and older (Chromium
  before 87) text wrapped word by word and the screens overlapped, so settings in Help
  could not be reached. The full-screen layer was sized with an inline `inset`, which
  those engines ignore; it is now in the stylesheet, and the build fails if an inline
  `inset` comes back.
- **A crash while reading the picture no longer repeats on every start.** On TVs that read
  the whole picture (2019 to 2022 models), a fault inside the TV's own capture library
  ended the service, and it ended again each time the app was opened, so Start and Stop
  both seemed to crash. The service now notices that the capture ended it, leaves the
  capture alone for the next few starts and follows the picture through the TV's colour
  sampler instead; Help → Diagnostics says so. The capture is also given more room than
  it should need, in case an older TV writes back more than it was asked for.

## [0.3.0] - 2026-12-07

### Added

- **Hold, then fade**, a new Dark scenes choice. The lights follow the picture, but a
  fully black screen keeps the last colours for half a second, then fades them out over
  2 seconds, so a black frame between scenes doesn't blink the lights. Follow the
  picture, Go dark and Warm glow are unchanged.
- **Diagnostics on one screen.** A line at the top says whether sync works or what is
  wrong, then the TV (model, year, Tizen version, picture size, network), the Hue Bridge
  (model, software, updates), the area's lights with their signal and accessories,
  capture-to-light timings and the settings changed from a fresh install. A photo of it
  is enough for a report, and its QR code opens a new issue on a phone with the TV,
  bridge and versions filled in. It shows no addresses, serial numbers or ids.
- **Supported devices** (`docs/supported-devices.md`): the supported Samsung TVs (Q60D
  2024, Q70B 2022), Hue Bridges (Pro and second generation) and lights, what a TV needs,
  and how to check yours. The README and the install guide link to it.
- **Privacy and security compared** (`docs/privacy-comparison.md`): Light Flow Sync next
  to the official Hue Sync TV app on cost, accounts, usage data, the picture, the pairing
  key, updates and security reports, from Signify's published terms and data notice.

### Changed

- The code holds release code only. The test-only tools (the measurement reports sent
  to a computer, the effect probe, the test pictures and the test clock) are gone, and
  `build.sh` makes only release packages.
- The install guide gives the exact Developer Mode steps (open App Settings, then the
  code), sets out three install routes, updates from the command line with `install`,
  and explains removing the app's entry from the Hue Bridge when uninstalling.
- The README's "What's next" list now covers other TV brands (Google TV, Android TV,
  Philips) and other lights as open questions. LG is not planned: the FAQ and the
  supported devices page point owners of rooted LG TVs to lg-hue-sync. The installer idea is gone, since
  Apps2Samsung already installs in a few clicks.
- **Night comfort** can start from 18:00, 19:00, 20:00 or 21:00 as well as 22:00, 23:00
  and 00:00, and now also turns white and pale light warm (2700 K) while strong colours
  keep their hue. Coming on or going off during a film, it fades over a minute.
- **New defaults** for a fresh install: lights off when the TV turns off, Fireplace when
  the picture is still, Warm glow for dark scenes, the flash limiter on, the Full
  screen picture shape, active hours from 17:00 to 05:00, and night comfort from 18:00. Settings
  you already chose are kept.

### Fixed

- **The app opens on TVs from 2019 to 2021 again.** On Tizen 5.0, 5.5 and 6.0 the screen
  stayed blank: the launcher used JavaScript newer than those TVs' web engine. It is now
  built for the oldest one, the build fails if newer code slips in, and the spacing that
  those engines do not support is drawn another way.

### Removed

- The earlier Python implementation under `hue/` is gone from the repository. The mock
  bridge the engine tests use moved to `tv/core.tests/`, and the test fixtures it
  produced are kept as frozen data. The variable for the tests' Python is now
  `MOCK_BRIDGE_PYTHON`. Nothing on the TV changes.

## [0.2.1] - 2026-12-04

### Added

- **Install guide** (`docs/install.md`): install and update from Apps2Samsung, with
  Developer Mode steps, certificate backup, removal and troubleshooting.
- **A signed Apps2Samsung list**, published on this repository's GitHub Pages. Added once,
  it shows Light Flow Sync under its own name with the publisher's shield and its icon, and
  updates it within a day of each release, or at once when a release is published.
- **One-click buttons** in the README and the guide: one adds the list in Apps2Samsung,
  the other opens Light Flow Sync's install sheet.

### Changed

- The README's install section is three steps, two buttons and a link to the guide. The
  roadmap's installer item is now a one-click installer of our own.
- Releases are titled "Light Flow Sync", without the version.

### Fixed

- Apps2Samsung's licence is listed as GPL-3.0, not MIT.
- The package asks for Tizen 5.0, which the service needs, instead of 2.3.
- The package carries its icon where installers that list it look for it.
- The README linked to a "latest release" that GitHub does not show for pre-releases; it
  now links to the releases page.

## [0.2.0] - 2026-12-04

### Added

- **Advanced settings** under Help → Advanced: what happens when the TV turns off
  (restore, off, a 30-minute sunset or a scene), an effect when the picture is still,
  brightness limits per light, dark scenes, a flash limiter, picture shape (full screen,
  cinema, 4:3 or automatic), active hours, night comfort, and Appearance and Reduce motion,
  which moved here from Help. Every default matches how 0.1.0 behaved.
- **Find a light or area**: moving to an area or a light makes it flash, in setup too.
- **Light health**: each light's connection and firmware state, and accessory batteries.
- **Latency** in Diagnostics: capture to light time, pictures and packets a second, and
  dropped frames. Diagnostics messages can be opened and read in full.
- **Enter the bridge's address** with the remote when the search finds nothing.
- **Sharing the lights**: when another app takes the area, sync waits and starts again by
  itself.
- **Reconnect**: when the bridge stops answering or moves to a new address, it is found
  again and sync carries on, then restores the lights to how they were before sync.
- Long lists of lights, accessories and scenes scroll, keeping the focused row in view.
- A screen that says when the service stops answering, and comes back by itself.
- The Back hint names where Back goes.

### Changed

- Capture backs off after repeated failures, and stops retrying on a TV that has no
  capture source.
- Automatic reconnect looks for the bridge on the home network each time and asks Philips'
  discovery service at most once an hour. Setup asks it only when you search.
- A key the bridge refuses, or a deleted room, stops sync with a plain message instead of
  retrying forever.
- Settings saved by a newer version keep the pairing after a downgrade.
- The version lives in one `VERSION` file; development builds show `-dev`.
- DTLS now uses BouncyCastle.Cryptography 2.7.0; .NET and npm packages are locked.
- The Python reference code under `hue/` is labelled legacy and listens on loopback only
  by default.

### Fixed

- The colour sampler can no longer lock itself out after the service stops at the wrong
  moment.
- The lights' first snapshot is kept when giving the lights back fails, so a later try
  restores the right colours.
- A room changed while idle now uses its own TV-off and still-picture choices.
- A picture that stops arriving is no longer taken for a still picture.
- Focus stays on Start or Stop while sync changes state; closing the app no longer takes
  the lights back; Reset no longer flashes Home.
- The flash limiter now acts on the flash itself; the end of active hours stops a
  still-picture effect.

### Security

- The launcher has a content security policy, and a caller that is not the launcher gets
  only an error.
- Release packages are refused when they contain development settings or lack a licence
  notice; React's licence and the project licence now ship in the package.
- CI actions are pinned to commit hashes, and every release is built from its tag.

## [0.1.0] - 2026-12-04

First public pre-release. Tested on one 2024 TV (Tizen 9.0) with a Hue Bridge Pro.

### Added

- An app that runs on a Samsung Tizen TV and makes the lights of a Hue entertainment
  area follow the picture, with no HDMI sync box and no camera.
- Capture from the TV's video processor colour sampler, which works for built-in apps,
  HDMI inputs and protected streaming video.
- Mapping of the screen-edge colours to the area's channels by position, streamed to the
  bridge with the Hue Entertainment API: DTLS 1.2 with a pre-shared key, HueStream v2,
  25 frames a second.
- Setup driven by the remote: find the bridge, pair with the link button, choose the
  entertainment area.
- Settings for Area, Colour (Average or Dominant), Response and Brightness, with a
  preview before saving.
- Start and Stop sync. Stopping restores the lights to how they were, and colours hold
  still while the menu is open.
- Help: Diagnostics, Appearance (Auto, Light or Dark), Reduce motion and Reset pairing.
- Bridge identity checks before the pairing key is sent: the certificate must name the
  bridge id, and its fingerprint is pinned.
- One installable package, `LightFlowSync-0.1.0.wgt`, for sideloading in Developer Mode.
- Engine tests against a mock bridge with real HTTPS and DTLS, and a command-line bridge
  probe for checking a bridge from a computer.

[Unreleased]: https://github.com/vinaybothra/light-flow-sync/compare/v0.3.1...HEAD
[0.3.1]: https://github.com/vinaybothra/light-flow-sync/compare/v0.3.0...v0.3.1
[0.3.0]: https://github.com/vinaybothra/light-flow-sync/compare/v0.2.1...v0.3.0
[0.2.1]: https://github.com/vinaybothra/light-flow-sync/compare/v0.2.0...v0.2.1
[0.2.0]: https://github.com/vinaybothra/light-flow-sync/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/vinaybothra/light-flow-sync/releases/tag/v0.1.0
