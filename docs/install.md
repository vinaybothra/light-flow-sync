# Install Light Flow Sync on a Samsung TV

Light Flow Sync is not in Samsung's app store (see the
[FAQ](../README.md#faq)). You install it once from a computer with
[Apps2Samsung](https://github.com/Apps2Samsung/Apps2Samsung), a free installer for Samsung
TVs. Apps2Samsung is a separate open-source project that we do not run or control.

It takes about 15 minutes the first time. After that, an update is one button.

```mermaid
flowchart LR
    A["1. Developer Mode<br/>on the TV"] --> B["2. Get<br/>Apps2Samsung"]
    B --> C["3. Add Light Flow Sync<br/>as a source"]
    C --> D["4. Install<br/>(Samsung sign-in once)"]
    D --> E["5. Open the app<br/>and pair the bridge"]
```

## Choose your route

| Route | For | How |
| --- | --- | --- |
| 🟢 **Simple** | Most people | The Apps2Samsung app on your computer, with the Light Flow Sync list. This guide, steps 1 to 5 |
| 🟡 **Command line** | People comfortable in a terminal | The same steps with `apps2samsung-cli`. See [Using the Apps2Samsung command line](#if-something-goes-wrong) at the end of this guide |
| 🔴 **Advanced** | When Apps2Samsung does not work for you | Samsung's own Tizen Studio. A large download and many more steps. See [Without Apps2Samsung](#if-something-goes-wrong) at the end of this guide |

Every route needs Developer Mode on (step 1) and installs the same signed package.

## What you need

| | Requirement |
| --- | --- |
| 📺 | A [supported Samsung TV](supported-devices.md). Other models: [tell us how it goes](https://github.com/vinaybothra/light-flow-sync/issues/new?template=tv_compatibility.yml) |
| 🌉 | A Hue Bridge with an entertainment area made in the Hue app |
| 💻 | A Mac, Windows or Linux computer on the same network as the TV |
| 👤 | A free Samsung account, used once to make the signing certificate for your TV |

## 1. Turn on Developer Mode on the TV

The Developer Mode window only opens when the code is typed inside **App Settings**, so
follow the steps in order.

1. Find your computer's IP address. Apps2Samsung shows it, or look in your computer's
   network settings. It looks like `192.168.1.20`.
2. On the TV, press **Home** and open **Apps**.
3. Press **Down** past all the app tiles until **App Settings**, at the very bottom of the
   screen, is highlighted. It can take a dozen or more presses, depending on how many
   apps you have.
4. Press **OK** on the remote to open **App Settings**.
5. Type **1 2 3 4 5**. If your remote has no number keys, as with the slim Solar remote
   of recent models, use the keypad of **Apps2Samsung's built-in remote** on your
   computer, which works without Developer Mode. The remote's own **123** button does
   not show a number pad on this screen.
6. In the **Developer mode** window, switch it **On**, type your computer's IP address in
   **Host PC IP**, and choose **OK**.
7. Restart the TV for real: hold the power button until the logo appears, or unplug it
   for 30 seconds. Standby is not enough, and installs are refused until the TV restarts.

```mermaid
flowchart LR
    A["Home"] --> B["Apps"] --> C["Down to<br/><b>App Settings</b>"] --> D["Open it<br/>(OK)"] --> E["1 2 3 4 5"] --> F["Developer mode <b>On</b><br/>+ Host PC IP, OK"] --> G["Full restart"]
```

> [!TIP]
> If nothing opens after the code, check that App Settings is open, wait a second, and
> type the code again. The first try straight after opening App Settings is sometimes
> ignored.

> [!NOTE]
> The IP address you typed must match your computer's address on the day you install or
> update. If your computer's address changes, type the new one in the same place.

## 2. Get Apps2Samsung

Download it from the
[Apps2Samsung releases](https://github.com/Apps2Samsung/Apps2Samsung/releases) for your
computer, and follow its own instructions to open it the first time.

## 3. Add the Light Flow Sync list

Light Flow Sync has its own signed list for Apps2Samsung. You add it once.

With Apps2Samsung installed, this button opens **Add source** with the list filled in:

<p><a href="https://apps2samsung.com/source/?url=https%3A%2F%2Fvinaybothra.github.io%2Flight-flow-sync%2Frepository.json.signed"><img alt="Add the Light Flow Sync list to Apps2Samsung" src="https://img.shields.io/badge/1.%20Add%20the%20list-Apps2Samsung-0f9d58?style=for-the-badge"></a></p>

Or add it by hand:

1. In Apps2Samsung, open **Settings**, then **Installing**, then **Your sources**.
2. Add this address:

   ```text
   https://vinaybothra.github.io/light-flow-sync/repository.json.signed
   ```

3. Apps2Samsung shows the list's key fingerprint. Check that it matches this one, then
   approve it:

   ```text
   546b 81b2 9989 4db8 13b3 18af 5872 da49 35fc 9fef 8771 975d 19ea 6072 08a3 9923
   ```

**Light Flow Sync** then appears with its icon, description and picture, under its own
name. The list is signed again every day and picks up each new release, so updates reach
you without doing anything.

<details>
<summary><b>The plain GitHub link also works</b></summary>

<br>

Adding `github.com/vinaybothra/light-flow-sync` as a source lists the newest release too,
but marked "Unverified" and without the icon, description or picture.

</details>

## 4. Install

This button opens Light Flow Sync's install sheet in Apps2Samsung:

<p><a href="https://apps2samsung.com/install/?app=LtFlowSync.ui"><img alt="Install Light Flow Sync with Apps2Samsung" src="https://img.shields.io/badge/2.%20Install-Light%20Flow%20Sync-7c3aed?style=for-the-badge"></a></p>

1. Pick your TV in Apps2Samsung.
2. Choose **Install**. (Or find **Light Flow Sync** in the list yourself.)
3. The first time, Apps2Samsung asks you to sign in to Samsung in your browser. It makes a
   signing certificate for your TV from that sign-in. This happens once per computer.

> [!IMPORTANT]
> **Back up the certificate** when Apps2Samsung offers it, or export it from its
> certificate settings. Every update must be signed with the same certificate. With a
> different one, the TV refuses the update, and the only way out is to remove the app,
> which also removes its pairing with the bridge.

## 5. Open the app

Find **Light Flow Sync** in the TV's Apps and open it. The
[How to use](../README.md#how-to-use) section of the README walks through pairing the
bridge and picking an area.

> [!TIP]
> Sync runs from 17:00 to 05:00 at first (**Help → Advanced → Active hours**). To try it
> during the day, set Active hours to **Always**.

## Updating

When a new version is out, Apps2Samsung shows it next to the installed one. Pick your TV,
then **Update**. Your pairing and settings are kept.

Developer Mode must be on, with your computer's current IP address, while you update.

## Can I turn Developer Mode off afterwards?

Yes. With Developer Mode off and after a full restart, the app still opens and syncs.
Turn it on again whenever you update. If the app ever disappears from your TV, turn
Developer Mode back on and install again.

To turn it off, follow the same steps as in [section 1](#1-turn-on-developer-mode-on-the-tv):
App Settings opened, the code, switch **Developer mode** to **Off**, and a full
restart.

## Removing the app

1. In Apps2Samsung, pick your TV, find Light Flow Sync in its list of installed apps and
   choose **Uninstall**. This removes the app, its settings and its copy of the bridge key
   from the TV. The lights are left as they are.
2. Remove its entry from your Hue Bridge too. Uninstalling does not tell the bridge, so
   the app's key stays listed there until you remove it. Sign in at
   [account.philips-hue.com](https://www.account.philips-hue.com/homes), open
   **My Philips Hue system**, and under **All applications → Network-based applications**
   remove **Light Flow Sync**.

> [!WARNING]
> Remove only the Light Flow Sync entries. Every app that talks to your bridge has an
> entry there, including the Hue app on your phone and other sync apps, and each one you
> remove has to be paired again.

## If something goes wrong

| What you see | What to do |
| --- | --- |
| Apps2Samsung does not find the TV | Check that the TV and computer are on the same network, that Developer Mode is on with the computer's current IP, and that the TV was restarted fully after switching it on |
| Install or update is refused with a certificate message | The certificate differs from the one the app was installed with. Import your backed-up certificate, or uninstall the app first (this removes its pairing) |
| The command line cannot reach the TV | The TV's debug port serves one client at a time. Close the Apps2Samsung desktop app and try again |
| Light Flow Sync is missing from the list | Check the address in **Your sources**, and that its status says it is signed. If the key fingerprint changed, do not approve it before checking this guide |
| The app installs but the lights never change | Your TV may not have the colour sampler. **Help → Diagnostics** in the app says what it sees. Please send a [compatibility report](https://github.com/vinaybothra/light-flow-sync/issues/new?template=tv_compatibility.yml) |

<details>
<summary><b>Using the Apps2Samsung command line instead</b></summary>

<br>

```bash
apps2samsung-cli scan
apps2samsung-cli sources add https://vinaybothra.github.io/light-flow-sync/repository.json.signed --fingerprint <fingerprint above>
apps2samsung-cli install "Light Flow Sync" --tv <tv-ip>
```

To update later, install it again. The newer version goes over the old one and your
pairing and settings are kept:

```bash
apps2samsung-cli install "Light Flow Sync" --tv <tv-ip>
```

`apps2samsung-cli update` does not offer updates for apps from a list you added, so it
answers "No update" for Light Flow Sync.

A package you [built yourself](../README.md#build-from-source) installs the same way:

```bash
apps2samsung-cli install dist/LightFlowSync-<version>.wgt --tv <tv-ip>
```

</details>

<details>
<summary><b>Without Apps2Samsung: Samsung's Tizen Studio</b></summary>

<br>

Samsung's own [Tizen Studio](https://developer.samsung.com/smarttv/develop/getting-started/setting-up-sdk/installing-tv-sdk.html)
can also make a Samsung certificate for your TV and install a `.wgt`. It is a large
download and many more steps. Use it only if Apps2Samsung does not work for you.

</details>
