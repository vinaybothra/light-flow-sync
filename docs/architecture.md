# Architecture

How Light Flow Sync is put together, and why.

**On this page:** [Goals](#goals) · [At a glance](#at-a-glance) ·
[Components](#components) · [A session, step by step](#a-session-step-by-step) ·
[Capture](#capture) · [Launcher and service](#launcher-and-service) ·
[Trust and secrets](#trust-and-secrets) · [When things go wrong](#when-things-go-wrong)

## Goals

| Goal | What it means in practice |
| --- | --- |
| **The TV does everything** | No computer, sync box or cloud service runs during playback |
| **Every source works** | HDMI inputs and protected video included |
| **Secrets stay put** | Pairing keys never leave the device that created them |
| **Lights come back** | Stopping always leaves the lights as they were found |

## At a glance

```mermaid
flowchart LR
  subgraph TV["Samsung TV"]
    direction TB
    L["<b>Launcher</b><br/>web app, driven by the remote"]
    S["<b>Service</b><br/>.NET, keeps running in the background"]
    V["<b>Video processor</b><br/>full-frame capture<br/>or colour sampler"]
    L <-->|"commands and status"| S
    V -->|"colours at the screen edges"| S
  end
  B["<b>Hue Bridge</b>"]
  H["Lights"]
  S -->|"HTTPS 443<br/>pair, start, stop"| B
  S -->|"DTLS, UDP 2100<br/>25 frames a second"| B
  B --> H
```

The launcher is only a remote control for the service. Close it and the lights keep
following the picture.

## Components

| Component | Runs on | Role | State |
| --- | --- | --- | --- |
| **Launcher** (`tv/app`) | TV, web runtime | Setup, start and stop, settings, diagnostics. React and TypeScript, driven by the remote | Done |
| **Service** (`tv/service`) | TV, .NET | Capture, mapping, bridge session. Keeps running when the launcher closes | Done |
| **Core** (`tv/core`) | TV and host tests | Portable logic with no TV dependencies: mapping, colour, protocol, pairing, trust | Done |
| **Bridge probe** (`tools/bridge-probe`) | Computer | Runs the bridge-side steps without a TV | Done |

The launcher and the service ship in one hybrid package and share a package id, so one
install and one signature cover both. The service and core include MIT-licensed
third-party code; the notices are in
[`tv/THIRD_PARTY_NOTICES.md`](../tv/THIRD_PARTY_NOTICES.md).

## A session, step by step

```mermaid
sequenceDiagram
  autonumber
  participant S as Service on the TV
  participant B as Hue Bridge
  participant H as Lights

  rect rgba(127, 127, 127, 0.12)
    Note over S,B: Once, during setup
    S->>B: Discover (mDNS, then the public lookup)
    S->>B: Read the certificate
    Note over S: Certificate must name the bridge id.<br/>Its fingerprint is pinned
    S->>B: Pair, after the link button is pressed
    B-->>S: Application key and stream key
    S->>B: Read the entertainment areas
  end

  rect rgba(127, 127, 127, 0.12)
    Note over S,H: Every time sync starts
    S->>B: Save the lights' state, then start the area
    S->>B: Open DTLS on UDP 2100
    loop 25 times a second
      Note over S: Sample the screen edges,<br/>map to channels, smooth
      S->>B: HueStream frame
      B->>H: Colours
    end
    S->>B: Close DTLS, stop the area
    S->>B: Restore the saved state
  end
```

| Step | Detail |
| --- | --- |
| **Discover** | mDNS `_hue._tcp.local` first. If that finds nothing, Philips' public discovery service `discovery.meethue.com`, which answers with the bridge's local address; see [What leaves the home network](#what-leaves-the-home-network). The engine also accepts a typed address; the launcher does not offer that yet |
| **Trust** | The bridge certificate's subject CN must equal the bridge id. Its SHA-256 fingerprint is pinned at pairing; a later change fails closed |
| **Pair** | Link button, then `POST /api` with `generateclientkey`. The bridge returns an application key and a stream key |
| **Area** | `GET /clip/v2/resource/entertainment_configuration` gives each channel's id and position, and which segment of which light each channel colours. The launcher gets the positions and, per light, the channel of each segment, with no ids, so it can draw every light whole |
| **Start** | The lights' state is saved, then `PUT …/entertainment_configuration/<id>` with `{"action":"start"}` |
| **Connect** | DTLS 1.2, `TLS_PSK_WITH_AES_128_GCM_SHA256`, UDP 2100. Identity is the application key, the key is the stream key |
| **Capture** | With full-frame capture, read a 640×360 frame and measure its edges. With the colour sampler, point a slot at a screen position, wait for it to settle, read the block's mean RGB. See [Capture](#capture) |
| **Map** | Edge samples are fitted to the area's channels by position, then smoothed and scaled |
| **Send** | HueStream v2 frames at 25 Hz |
| **Stop** | Close DTLS, `{"action":"stop"}`, restore the saved state |
| **TV off** | The service reads `PowerState` from the TV's own device API (`http://127.0.0.1:8001/api/v2/`) once a second. On `standby` it stops as above, then applies the owner's choice (`tv.when_tv_off`): `restore`; `off`; `sunset`, which restores and then sends `timed_effects {effect: sunset, duration: 1800000}` to each light that was on; or `scene`, which sends `recall {action: active}` to `tv.tv_off_scene`. A scene that no longer exists falls back to `restore` with a warning. No new session starts until the TV reports `on` |
| **Still picture** | The sampler keeps reporting while the picture is paused, so stillness is read from the colours: no channel moves more than 2/255 for 30 s. Time the launcher holds the lights does not count. With `tv.when_still` set to an effect, the session ends with the reason `still`, stops the area and sends `effects_v2` to each light. The saved state is kept and the state becomes `resting`. Movement starts a new session that reuses that saved state. Stop sync or an area change restores it, with `no_effect`, so an effect never outlives sync. TV off applies the TV-off choice |
| **Takeover** | Every 5 s during a session the service reads the area's `status` and `active_streamer`. If another streamer owns the area, or it went inactive while another area is active, the session ends with the reason `taken`: no stop and no restore, because the lights now belong to the other app. The state is `busy`, and starting retries quietly every 10 s. An area that simply went inactive restores as usual |
| **Find** | `identify` asks the service to show which light or area is meant. An idle area gets `signaling alternating` in the app's two accent colours for 6 s; a light gets `identify`, repeated every 2 s while focused. CLIP writes are ignored while an area streams, so for the streaming area the sender flashes those channels white over the held colours instead |
| **Output passes** | After the Response smoothing and before packing, in linear light: dark scenes (`tv.dark_scenes`: `dark` sends a channel below 2 % as black until it is back above 3 %; `glow` fades every channel to 2700 K at 8 % after 0.5 s of a mean peak under 3 %, both judged on the picture before the Brightness lift), the flash limiter (`tv.flash_limit`: a mean rise of more than 0.45 within 120 ms is spread over 400 ms; falls pass at once), night comfort's dimming (× 0.6, flash limiter on), each light's max and floor (`tv.light_limits`, keyed by entertainment service id), then night comfort's warm whites: each channel moves toward 2700 K at the same peak by its smallest channel over its largest, so white becomes warm white and a strong colour keeps its hue. Night comfort fades in and out over 60 s while streaming; already on when a session starts, it applies at once. The floor keeps the light's last hue, or 2700 K. The scene the menu holds goes through the same passes, so a limit can be previewed on its light. With every pass off (follow, flash limiter off, night comfort off, no limits) the picture passes untouched |
| **Active hours** | `tv.active_from` (`always`, `sunset` or `HH:00`) opens a window that closes at 05:00, read from the TV's own clock. Outside it no session starts and the state is `scheduled`; the lights are not touched. At 05:00 a running session ends with the reason `schedule` and the lights are restored. Sunset comes from `GET /clip/v2/resource/geolocation` (`sun_today.sunset_time`), read hourly, or each minute while the bridge has no location; an unknown sunset never blocks sync. `tv.night_from` (`off`, or `18:00` to `23:00` or `00:00`, until 06:00) turns night comfort on |
| **Picture shape** | `tv.picture_shape`. On the colour sampler, Cinema moves the top and bottom points from 15 % to 19 % and 4:3 moves the side points from 4 % to 16.5 %. Auto spends one read pair a second on a probe: an outer point where the ring reads and an inner one past the bar, alternating sides and top/bottom. An edge counts as barred once the outer probe has been black (luma ≤ 6/255) for 3 s while the inner one is lit, and clear after 1 s of picture; a frame dark at both probes changes nothing. Full-frame capture finds side bars by columns, as it finds top and bottom bars by rows |
| **Dimmer switches** | A dimmer switch is a device with four or more buttons whose model is `RWL*` or whose product is called a dimmer switch. Each steers sync unless `tv.dimmer_switches` turns it off; by default every one does, except a switch whose Hue app setup (a `behavior_instance` naming the switch or its buttons, or a room holding the switch) lists only rooms and zones without an area light. While a session runs, the service reads the bridge's event stream (`GET /eventstream/clip/v2`, `Accept: text/event-stream`, the same pinned HTTPS and app key, at most 64 KiB an event) and acts on `button` reports from switches that steer sync at that moment: brighten and dim on `initial_press` and `repeat` step `tv.dimmer_level` (100, 80, 60, 45, 30, 20, 10 %), which scales the sender's gain on top of the Brightness level, so dark scene detection still judges the picture itself. Off (v1) or power (v2) on `initial_press` ends the session with the reason `switch`: the area stops, its lights turn off, and sync is set off and saved. A dropped stream reconnects after 2 s, then 5 s |
| **Latency** | The sender times each picture from the start of its capture to the first packet that carries it, split into capture and wait, and counts captures replaced before they were sent. Diagnostics shows the last 10 s |
| **Health** | `zigbee_connectivity`, `device_software_update` and `device_power` give each area light a link (`ok`, `weak`, `lost`) and update state, and each accessory its battery. The launcher gets them in fixture order, without ids. Dimmer switches are left out of the accessories and come in a separate list with their device ids and whether each steers sync |

<details>
<summary><b>HueStream v2 frame layout</b></summary>

<br>

Big-endian. A 52-byte header, then 7 bytes per channel, at most 20 channels.

| Bytes | Field |
| --- | --- |
| 9 | `HueStream` |
| 2 | Version, `02 00` |
| 1 | Sequence number |
| 2 | Reserved |
| 1 | Colour space, `00` for RGB |
| 1 | Reserved |
| 36 | Entertainment area id |
| 7 × n | Channel id, then red, green and blue as 16-bit values |

</details>

## Capture

Two capture paths exist, and the service picks one at start-up from what the TV's
firmware offers.

| Path | Native interface | Used when | What it gives |
| --- | --- | --- | --- |
| **Full-frame capture** | `secvideo_api_capture_screen` in `libsec-video-capture.so.0` | The library loads (older firmware) | A whole 640×360 frame, YUV 4:2:0 with NV12 chroma |
| **Colour sampler** | `ppi_ve_*` in `libvideoenhance.so` | There is no full-frame capture (Tizen 9), or while full-frame capture refuses copy-protected video | The mean colour of a few small blocks |

```mermaid
flowchart LR
  St(["Service starts"]) --> Q{"Full-frame<br/>capture loads?"}
  Q -->|yes| F["<b>Full-frame capture</b><br/>about 30 frames a second"]
  Q -->|no| C["<b>Colour sampler</b><br/>only"]
  F -->|"6 refusals in a row:<br/>copy-protected video"| P["<b>Colour sampler</b><br/>for 2 s"]
  P -->|"try a full frame again"| F
```

### Full-frame capture

Each pass asks for a 640×360 frame, at most every 33 ms.

1. **Check the result.** A native error, or a returned size or format that does not
   match the request, is rejected before anything is copied, and the next try waits a
   full 33 ms.
2. **Copy** the luma and chroma planes in one go.
3. **Find the picture.** Rows of black bars at the top and bottom are found by brightness;
   with the picture shape set to Auto or 4:3, side bars are found by columns. If less
   than an eighth of the frame would remain, the whole frame is used.
4. **Build the edge zones** inside the bars: 16 zones along the top and bottom and 9 up
   each side, ordered top left to right, right top to bottom, bottom right to left,
   left bottom to top.
5. **Publish** the zones to the sender. The bottom edge is always measured, but when no
   light sits along it the frame is marked as having none, so subtitles do not reach
   lights elsewhere in the room.

On some firmware the call is refused (`-4`) for as long as a copy-protected stream
plays, seen on Tizen 6.5. After six refusals in a row the service
follows the picture with the colour sampler, asks for a full frame again every 2 s, and
switches back as soon as one is allowed. A TV without the sampler fades the lights
instead, after the idle time.

### Colour sampler

The video processor exposes a colour sampler through `libvideoenhance.so`:

| Function | Purpose |
| --- | --- |
| `ppi_ve_get_rgb_measure_condition` | Number of slots, block size, picture size and settle time |
| `ppi_ve_set_rgb_measure_position` | Point a slot at a position |
| `ppi_ve_get_rgb_measure_pixel` | Read the block's mean RGB, 10 bits per channel |

Published measurements from TVs of this generation show two slots, 16×16 pixel blocks
and a settle time of 20 to 40 ms. A ring of edge points is therefore read a pair at a
time, and one pass takes on the order of 100 to 250 ms.

```mermaid
flowchart LR
  subgraph slow["Capture loop: one pass takes 100 to 250 ms"]
    direction LR
    A["Point two slots<br/>at the next edge points"] --> W["Wait for them<br/>to settle"] --> R["Read<br/>mean RGB"] --> A
  end
  subgraph fast["Sender loop: every 40 ms"]
    direction LR
    I["Interpolate between<br/>the last captures"] --> F["Send a frame<br/>to the bridge"] --> I
  end
  R -.->|"latest colours"| I
```

The sender does not wait for the capture: it runs on its own 25 Hz clock and
interpolates between captures.

What this means for the design:

- **Fewer sample points mean faster updates.** Points are placed only where the area has
  lights, so an area with nothing along the bottom edge skips that edge.
- **Low-latency picture modes need a longer settle time**, or readings repeat and the
  lights flicker.
- **Protected video works**, because the sampler sees the picture after decoding.

## Launcher and service

The launcher holds no bridge state. It sends commands and renders the status the
service reports, as string key and value pairs.

| Direction | Examples |
| --- | --- |
| Launcher → service | Enable or disable sync, choose area, colour style, brightness, response mode, TV-off and still-picture choices, find a light or area (`identify`), refresh health or scenes, pairing actions |
| Service → launcher | Sync state (including `busy` and `resting`), active area, capture health and timings, light colours for the preview, light health, the area's scenes, pairing stage, warnings and errors |

The transport is an application-control request with a reply. The launcher sends a
request to the service's app id with the command as extra data, and the reply carries
the full status. The service answers only its own launcher: the caller's app id must be
`<package id>.ui`. Keys and values are defined in `tv/shared/PanelProtocol.cs`.

On Tizen 9.0 (Chromium 120):

| Request | Time |
| --- | --- |
| First request | About 2.5 s, because it starts the service |
| Later requests | 20 to 65 ms |
| Polling four times a second | The launcher stays at 60 frames a second |

The launcher therefore polls, and shows a starting state until the first reply.

### The menu holds the lights

While the launcher is open, the picture the service would read is the menu itself. So
the launcher asks the service to hold (`hold_seconds`): the lights stay still and no new
session begins until the hold ends.

```mermaid
sequenceDiagram
  actor V as Viewer
  participant L as Launcher
  participant S as Service
  participant B as Hue Bridge

  Note over L,S: Menu open. The launcher polls and keeps the hold alive
  V->>L: Start sync
  L->>S: Power on and end the hold, in one request
  alt Accepted: enabled, no error, no warning
    S-->>L: Status
    L-->>V: Menu closes
    S->>B: Start the area and stream
  else Not confirmed within 4 seconds
    L-->>V: Shows the reason
    L->>S: Hold resumes
  end
```

The hold is also dropped at once when the launcher is hidden, and an unfinished setup is
cancelled when it closes.

### Launcher rendering budget

A TV is far slower than a computer, so effects are measured on the TV.

| Measured on a Tizen 9.0 TV | Result |
| --- | --- |
| Full-screen WebGL 2 shader | 3 to 4 frames a second |
| CSS on `transform` and `opacity`, small elements | 60 frames a second |
| The 3D bridge in setup (CSS 3D transforms) | 60 frames a second |

So the launcher has no canvas effects, and the background is painted once and does not
move.

> [!TIP]
> When reading frame rates from a TV, look at the spacing of slow frames as well as the
> count. This TV showed 50 frames a second with one slow frame in every five whenever
> anything animated, at any load: that is the display's own beat, not a slow launcher.
> Irregular slow frames are the ones to fix.

## Trust and secrets

- **Keys stay on the TV.** The application key and stream key are created on the device
  that pairs and stay in its private storage. They are never logged, shown or sent
  anywhere but the bridge.
- **A bridge is identified by its id.** Before any authenticated request, the
  certificate must name that id and match the pinned fingerprint.
- **Packages carry no credentials.** Each TV pairs for itself.

### What leaves the home network

Only a lookup of the bridge's address, and only when mDNS on the local network does not
find the bridge.

| When | Local search | Public lookup (`discovery.meethue.com`) |
| --- | --- | --- |
| Setup searches for the bridge | mDNS first | If mDNS finds nothing. The answer is the bridge's address on the local network |
| Automatic reconnect | mDNS on every attempt | At most once an hour |

The lookup is a plain HTTPS request with no credentials; Philips sees the home's public
IP address. A bridge found this way goes through the same identity checks as one found
by mDNS. Everything else stays on the local network: the picture, the colours, the keys
and the settings travel only between the TV and the bridge. The service also reads the
TV's own device interface on `127.0.0.1` to notice standby.

> [!IMPORTANT]
> Certificate renewal on a bridge is treated as a failure that needs pairing again.
> Relaxing this would mean validating against the bridge root certificate, not accepting
> any certificate with the right name.

## When things go wrong

| Situation | Behaviour |
| --- | --- |
| Area already streaming from another client | Do not start; state `busy`, retry every 10 s |
| Another client takes the area mid-session | End without stopping or restoring; state `busy` until it is free |
| The bridge's event stream drops | The dimmer switch stops steering until it reconnects, after 2 s and then every 5 s; sync carries on. A refused key stops the watch for that session |
| A light stops answering | Health marks it `lost`; Home shows a note and the map draws it dashed |
| Capture stalls or returns errors | Fade the lights rather than hold a stale colour; report capture health |
| Bridge unreachable during a session | After 20 s of failed reads the session ends (`lost`) and the service reconnects with backoff, finding a moved bridge by mDNS on each attempt and by the public lookup at most once an hour. If the lights could not be restored then, the next session keeps the first snapshot instead of saving sync's own colours |
| Certificate does not match | Stop before sending; ask for pairing again |
| Launcher closed | Service continues; reopening shows live state |
| TV turned off | On Tizen 9.0, standby is reported after about 4 s, while the sampler keeps returning frames and the service keeps running for about 20 s before it is frozen without a shutdown call. The power check acts inside that window; without it, the bridge times the stream out and the lights keep their last colour |
