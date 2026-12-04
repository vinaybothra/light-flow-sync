# Changelog

All notable changes to Light Flow Sync are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

### Changed

### Fixed

### Security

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

[Unreleased]: https://github.com/vinaybothra/light-flow-sync/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/vinaybothra/light-flow-sync/releases/tag/v0.1.0
