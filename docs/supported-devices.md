# Supported devices

The Samsung TVs, Hue Bridges and lights that Light Flow Sync supports.

> [!TIP]
> Your TV is not listed? It may still work: see [Is my TV supported?](#is-my-tv-supported).
> Then [send a compatibility report](https://github.com/vinaybothra/light-flow-sync/issues/new?template=tv_compatibility.yml),
> whether it works or not, and it is added here.

## Samsung TVs

| | Model | Year | Tizen |
| --- | --- | --- | --- |
| ✅ | Q60D | 2024 | 9.0 |
| ✅ | Q70B | 2022 | 6.5 |

## Hue Bridges

| | Bridge | Model number |
| --- | --- | --- |
| ✅ | Hue Bridge Pro | `BSB003` |
| ✅ | Hue Bridge (second generation, square) | `BSB002` |

The round first-generation bridge (`BSB001`) has no Entertainment API and cannot sync.

## Lights

Any light you can add to a Hue entertainment area: colour bulbs, lamps, light strips
and gradient lights. Gradient lights get one colour per zone along their length.
Entertainment areas are made in the Hue app.

## What a TV needs

| | Requirement |
| --- | --- |
| 📺 | A Samsung TV with Tizen 5.0 or newer |
| 🎨 | A video processor that exposes the colour sampler. This is what reads the picture, and it works for every source: built-in apps, HDMI inputs and protected streaming |
| 🛠️ | Developer Mode, to install the app. The app keeps working after Developer Mode is turned off; turn it on again to update |

## Is my TV supported?

1. Install Light Flow Sync with the [install guide](install.md).
2. Open the app and go to **Help → Diagnostics**. It shows whether the TV gives a
   picture to sync from, and the TV's model, year and Tizen version.
3. [Send a compatibility report](https://github.com/vinaybothra/light-flow-sync/issues/new?template=tv_compatibility.yml)
   with a photo of Diagnostics.

## Not supported

| | Device | Status |
| --- | --- | --- |
| 🌐 | LG (webOS) | Not supported, and no LG version is planned. On a rooted LG TV, the free [lg-hue-sync](https://github.com/adeze/lg-hue-sync) syncs Hue lights from HDMI inputs |
| 🌐 | Google TV and Android TV | Not supported. Whether the same idea can work there is on the [list of next ideas](../README.md#whats-next) |
| 📺 | Samsung TVs without Tizen | Not supported |
| 🌉 | Hue Bridge, first generation (`BSB001`) | Not supported |
