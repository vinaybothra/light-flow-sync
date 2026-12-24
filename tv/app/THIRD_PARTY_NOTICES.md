# Third-party notices: launcher

## Fonts (shipped in the package)

| Font | License | Text |
| --- | --- | --- |
| Sora | SIL Open Font License 1.1 | [licenses/Sora-OFL.txt](licenses/Sora-OFL.txt) |
| Instrument Sans | SIL Open Font License 1.1 | [licenses/InstrumentSans-OFL.txt](licenses/InstrumentSans-OFL.txt) |

## Icons (copied into the script)

| Icons | Version | License | Text |
| --- | --- | --- | --- |
| Lucide (14 icons in `src/design/icons.tsx`) | 1.96.0 | ISC, and MIT for the shapes that come from Feather | [licenses/Lucide-ISC.txt](licenses/Lucide-ISC.txt) |

Only the shapes the launcher draws are copied in, so Lucide is not an npm dependency and
nothing is loaded at run time.

## Libraries (bundled into the script)

| Library | Version | License | Text |
| --- | --- | --- | --- |
| React, React DOM | 19.3.1 | MIT | [licenses/React-MIT.txt](licenses/React-MIT.txt) |
| Scheduler (used by React DOM) | 0.28.0 | MIT | [licenses/React-MIT.txt](licenses/React-MIT.txt) |
| uqr (QR code on Diagnostics) | 0.1.3 | MIT | [licenses/uqr-MIT.txt](licenses/uqr-MIT.txt) |

The three React packages carry the same license text and copyright line. Every production
dependency in `package-lock.json` needs a text in [licenses/](licenses) that names it
on its `Packages:` line; `tv/packaging/pack.py` refuses a release without one.

Vite and TypeScript are build tools and are not shipped. The bridge drawings are
original and are not vendor artwork. Philips Hue is a trademark of Signify; this project
is not affiliated with or endorsed by Signify or Samsung.
