# Privacy and security compared with the official Hue Sync TV app

How Light Flow Sync and Philips' own Hue Sync TV app for Samsung TVs handle your data,
your pairing key and updates. The Light Flow Sync column describes this repository's
code. The other column uses only what Signify publishes about its app; where it publishes
nothing, the table says so rather than guessing.

> [!NOTE]
> Checked on 6 December 2026 against the
> [Philips Hue Sync TV App Terms](https://www.philips-hue.com/en-ae/support/legal/sync-tv-app-terms)
> (April 2024 version, written for the Samsung app) and the
> [Hue Data Notice](https://www.philips-hue.com/en-us/support/legal/data-notice)
> (September 2025 version, written for users in the European Union). Either may have
> changed since. Light Flow Sync is not affiliated with or endorsed by Signify, Philips or
> Samsung.

| | Light Flow Sync | Official Hue Sync TV app |
| --- | --- | --- |
| 💰 **Cost and licence** | Free and open source (MIT) | Paid through Samsung Checkout: a one-time plan (five years' right of use, possibly longer under Signify's End of Support policy) or a monthly subscription |
| 👤 **Accounts** | None in the app. Installing signs you in to Samsung once, in your browser, so Apps2Samsung can make a signing certificate for your TV | A Samsung account and a Philips Hue account are both required |
| 📊 **Usage data** | None: no analytics, crash reports or tracking | The app sends Signify data about how it is used. The data notice lists sync on or off, mode, duration, connection state and app settings; how much depends on whether you agree to optional analytics. Kept for up to two years on cloud servers |
| 🎬 **The picture** | The average colour of a few small blocks near the screen edges, worked out on the TV. Only light colours go to the bridge; no picture is stored or sent | The terms say the app reads colour points on the screen. They do not say whether that data stays on the TV |
| 📺 **About your TV** | Diagnostics reads the model, year, software version, picture size and network type, and shows them only on screen. Its QR code opens on your phone; the TV sends nothing | The terms say the app reads the TV's firmware version to check that the TV is compatible |
| 🌐 **What leaves your home network** | Only a lookup of the bridge's address at `discovery.meethue.com`, when the bridge cannot be found on your network, at most once an hour while reconnecting. It carries no key or personal data; Philips sees your public IP address | The usage data above, plus purchase details exchanged with Samsung. Other traffic is not published |
| 🔐 **Link to the bridge** | HTTPS for setup and settings; DTLS 1.2 (AES-128-GCM) for the live colours. The bridge's certificate is remembered at pairing, and the app stops if it changes | Live colours use the same encrypted streaming (DTLS 1.2), which Hue requires of every app. How the app checks the bridge's certificate is not published |
| 🔑 **The pairing key** | In the app's private storage on the TV, which other apps cannot read. Never logged, shown or sent anywhere but the bridge | Not published |
| 📦 **Install and trust** | Installed outside the Samsung store with Developer Mode and Apps2Samsung, a separate project we do not run. Samsung has not reviewed it. The code is public; every change goes through a pull request with tests; CodeQL, secret scanning and Dependabot run on the repository | From the Samsung store. Closed source; the terms forbid reverse engineering it |
| 🔄 **Updates** | You choose when: Apps2Samsung shows a new version and you install it, with Developer Mode on | Through the store. Updates, security fixes included, can install automatically; switching that off is at your own risk |
| 🛡️ **Reporting a security problem** | [Privately on GitHub](https://github.com/vinaybothra/light-flow-sync/security/advisories/new), acknowledged within a week. The latest release and `main` are supported | Signify's [coordinated vulnerability disclosure](https://www.signify.com/global/vulnerability-disclosure) |
| ⏳ **How long it is supported** | The latest release and `main`. The code stays public, so anyone can keep it going | Set by Signify's End of Support policy |

## What this does not cover

- How well each app syncs: speed, colour and which inputs work. Both read the picture on
  the TV; the README's FAQ covers Light Flow Sync's side.
- The official app on LG TVs, and Signify's privacy notice for other regions.
- Running both: a Hue entertainment area takes one stream at a time, so they cannot drive
  the same lights at once. Light Flow Sync steps aside while the other app streams.

See the [security policy](../SECURITY.md) for Light Flow Sync's full answers, and
[architecture](architecture.md) for how the parts fit together.
