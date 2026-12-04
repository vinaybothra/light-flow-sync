#!/usr/bin/env python3
"""Exercise a Philips Hue Bridge's Entertainment API from a computer.

Runs each step the TV app performs, so a bridge can be checked without a TV:
discovery, certificate identity, pairing, entertainment areas, a DTLS colour
stream, stop and light restore.

    bridge_probe.py discover
    bridge_probe.py --host <ip> check
    bridge_probe.py --host <ip> --bridge-id <id> pair     # press the link button
    bridge_probe.py areas
    bridge_probe.py stream --area "<name or id>" --seconds 10
    bridge_probe.py watch --seconds 60

The bridge is named by --host / --bridge-id, or HUE_BRIDGE_HOST / HUE_BRIDGE_ID.
After pairing both are read from the credentials file. Every authenticated call
first checks that the certificate belongs to that bridge and still matches the
fingerprint pinned at pairing; on a mismatch nothing is sent.

Credentials are written to .hue_credentials.json next to this file (mode 600,
gitignored) and are never printed.
"""
import argparse
import asyncio
import colorsys
import hashlib
import http.client
import json
import os
import signal
import socket
import ssl
import sys
import time
from dataclasses import dataclass

HERE = os.path.dirname(os.path.abspath(__file__))
CREDENTIALS_FILE = os.path.join(HERE, ".hue_credentials.json")
DEVICE_TYPE = "custom_hue_sync#bridge_probe"
FRAMES_PER_SECOND = 25
LINK_BUTTON_NOT_PRESSED = 101


class Refused(Exception):
    """A safety check failed; nothing was sent."""


@dataclass(frozen=True)
class Target:
    """The one bridge this run may talk to."""
    host: str
    bridge_id: str


# ------------------------------------------------------------------ target
def _option(args, name, env):
    return (getattr(args, name, None) or os.environ.get(env) or "").strip()


def resolve_target(args, creds=None):
    """Return the bridge to use, refusing if it disagrees with the pairing."""
    creds = creds or {}
    host = _option(args, "host", "HUE_BRIDGE_HOST")
    bridge_id = _option(args, "bridge_id", "HUE_BRIDGE_ID").upper()
    paired_id = str(creds.get("bridge_id", "")).upper()
    if bridge_id and paired_id and bridge_id != paired_id:
        raise Refused(f"bridge id {bridge_id} is not the paired bridge")
    host = host or creds.get("host", "")
    bridge_id = bridge_id or paired_id
    if not host:
        raise Refused("no bridge host: pass --host or set HUE_BRIDGE_HOST")
    if not bridge_id:
        raise Refused("no bridge id: pass --bridge-id or set HUE_BRIDGE_ID")
    return Target(host, bridge_id)


# ------------------------------------------------------------------ TLS identity
def _tls_context():
    # Bridges present a certificate from Signify's own root, not a public CA.
    # Identity is established below: subject CN, then the pinned fingerprint.
    ctx = ssl.create_default_context()
    ctx.minimum_version = ssl.TLSVersion.TLSv1_2
    ctx.check_hostname = False
    ctx.verify_mode = ssl.CERT_NONE
    return ctx


def fetch_certificate(host):
    with socket.create_connection((host, 443), timeout=6) as raw:
        with _tls_context().wrap_socket(raw, server_hostname=host) as tls:
            return tls.getpeercert(binary_form=True)


def describe_certificate(der):
    from cryptography import x509
    from cryptography.x509.oid import NameOID
    cert = x509.load_der_x509_certificate(der)
    cn = cert.subject.get_attributes_for_oid(NameOID.COMMON_NAME)
    return {
        "subject": cert.subject.rfc4514_string(),
        "issuer": cert.issuer.rfc4514_string(),
        "cn": cn[0].value if cn else "",
        "not_before": cert.not_valid_before_utc.isoformat(),
        "not_after": cert.not_valid_after_utc.isoformat(),
        "sha256": hashlib.sha256(der).hexdigest(),
    }


def _read_json(resp):
    data = resp.read()
    try:
        return json.loads(data or b"null")
    except ValueError:
        return data.decode(errors="replace")


def read_public_config(host):
    """GET /api/config, the bridge's unauthenticated description of itself."""
    conn = http.client.HTTPSConnection(host, 443, timeout=8, context=_tls_context())
    try:
        conn.request("GET", "/api/config")
        resp = conn.getresponse()
        return resp.status, _read_json(resp)
    finally:
        conn.close()


class Bridge:
    """CLIP calls over a connection whose certificate is checked before sending."""

    def __init__(self, target, creds=None, pin=None):
        self.target = target
        self.creds = creds or {}
        self.pin = pin or self.creds.get("fingerprint")

    def _connect(self):
        conn = http.client.HTTPSConnection(self.target.host, 443, timeout=8,
                                           context=_tls_context())
        conn.connect()
        info = describe_certificate(conn.sock.getpeercert(binary_form=True))
        if info["cn"].upper() != self.target.bridge_id:
            conn.close()
            raise Refused(f"certificate CN {info['cn']!r} is not bridge {self.target.bridge_id}")
        if self.pin and info["sha256"] != self.pin:
            conn.close()
            raise Refused("bridge certificate changed since pairing (fingerprint mismatch)")
        return conn

    def request(self, method, path, body=None, auth=True):
        conn = self._connect()
        try:
            headers = {"Content-Type": "application/json"}
            if auth:
                headers["hue-application-key"] = self.creds["username"]
            conn.request(method, path, headers=headers,
                         body=json.dumps(body) if body is not None else None)
            resp = conn.getresponse()
            return resp.status, _read_json(resp)
        finally:
            conn.close()

    def clip(self, method, resource, body=None):
        status, data = self.request(method, "/clip/v2/resource/" + resource, body)
        if status >= 400:
            raise RuntimeError(f"{method} {resource}: HTTP {status} {data}")
        return data.get("data", []) if isinstance(data, dict) else data

    def confirm_identity(self):
        """Refuse unless the bridge at this host reports the expected id."""
        status, cfg = self.request("GET", "/api/config", auth=False)
        reported = str(cfg.get("bridgeid", "")).upper() if isinstance(cfg, dict) else ""
        if status != 200 or reported != self.target.bridge_id:
            raise Refused(f"{self.target.host} is not bridge {self.target.bridge_id}")
        return cfg


# ------------------------------------------------------------------ credentials
def read_credentials():
    try:
        with open(CREDENTIALS_FILE) as f:
            return json.load(f)
    except OSError:
        return None


def require_credentials():
    creds = read_credentials()
    if creds is None:
        sys.exit("Not paired yet: run `bridge_probe.py --host <ip> --bridge-id <id> pair`.")
    return creds


def save_credentials(creds):
    fd = os.open(CREDENTIALS_FILE, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
    with os.fdopen(fd, "w") as f:
        json.dump(creds, f, indent=2)
    os.chmod(CREDENTIALS_FILE, 0o600)


def paired_bridge(args):
    creds = require_credentials()
    return Bridge(resolve_target(args, creds), creds), creds


# ------------------------------------------------------------------ commands
def cmd_discover(_args):
    from hue_entertainment import discover_bridges
    found = asyncio.run(discover_bridges())
    if not found:
        print("No bridge answered mDNS (_hue._tcp).")
    for bridge in found:
        print(f"{bridge.name} at {bridge.host}")


def cmd_check(args):
    creds = read_credentials() or {}
    host = _option(args, "host", "HUE_BRIDGE_HOST") or creds.get("host", "")
    if not host:
        raise Refused("no bridge host: pass --host or set HUE_BRIDGE_HOST")
    expected = _option(args, "bridge_id", "HUE_BRIDGE_ID").upper() or str(creds.get("bridge_id", "")).upper()

    info = describe_certificate(fetch_certificate(host))
    status, cfg = read_public_config(host)
    if status != 200 or not isinstance(cfg, dict):
        sys.exit(f"{host} did not answer /api/config (HTTP {status}).")
    reported = str(cfg.get("bridgeid", "")).upper()

    print("bridge id:          ", reported)
    print("model / software:   ", cfg.get("modelid"), "/", cfg.get("swversion"), "/ API", cfg.get("apiversion"))
    print("certificate subject:", info["subject"])
    print("certificate issuer: ", info["issuer"])
    print("valid:              ", info["not_before"], "to", info["not_after"])
    print("sha256:             ", info["sha256"])
    print("CN is the bridge id:", info["cn"].upper() == reported)
    if expected:
        print("expected bridge:    ", "yes" if reported == expected else f"NO, expected {expected}")
    if creds.get("fingerprint") and reported == str(creds.get("bridge_id", "")).upper():
        same = creds["fingerprint"] == info["sha256"]
        print("pinned at pairing:  ", "same certificate" if same else "CHANGED")


def cmd_pair(args):
    target = resolve_target(args)
    info = describe_certificate(fetch_certificate(target.host))
    bridge = Bridge(target, pin=info["sha256"])
    cfg = bridge.confirm_identity()
    print(f"Press the link button on '{cfg.get('name')}' now. Waiting up to 60 s...")
    deadline = time.time() + 60
    while time.time() < deadline:
        _, data = bridge.request("POST", "/api", auth=False,
                                 body={"devicetype": DEVICE_TYPE, "generateclientkey": True})
        entry = data[0] if isinstance(data, list) and data else {}
        if "success" in entry:
            save_credentials({
                "bridge_id": target.bridge_id,
                "host": target.host,
                "username": entry["success"]["username"],
                "clientkey": entry["success"]["clientkey"],
                "fingerprint": info["sha256"],
                "paired": time.strftime("%Y-%m-%d %H:%M"),
            })
            print("Paired. Credentials saved to .hue_credentials.json (mode 600).")
            return
        if entry.get("error", {}).get("type") != LINK_BUTTON_NOT_PRESSED:
            sys.exit(f"Pairing failed: {entry or data}")
        time.sleep(2)
    sys.exit("Timed out: the link button was not pressed within 60 s.")


def _areas(bridge):
    names = {}
    for device in bridge.clip("GET", "device"):
        for service in device.get("services", []):
            names[service["rid"]] = device.get("metadata", {}).get("name", "?")
    return bridge.clip("GET", "entertainment_configuration"), names


def cmd_areas(args):
    bridge, _ = paired_bridge(args)
    areas, names = _areas(bridge)
    if not areas:
        print("No entertainment areas. Create one in the Hue app (Settings > Entertainment areas).")
    for area in areas:
        print(f"\n{area['metadata']['name']}  id={area['id']}  type={area.get('configuration_type')}"
              f"  status={area.get('status')}")
        for channel in area.get("channels", []):
            p = channel.get("position", {})
            lights = ", ".join(sorted({names.get(m["service"]["rid"], "?")
                                       for m in channel.get("members", [])}))
            print(f"  channel {channel['channel_id']:>2}  x={p.get('x', 0):+.2f} y={p.get('y', 0):+.2f}"
                  f" z={p.get('z', 0):+.2f}  {lights}")


def _pick(areas, wanted):
    for area in areas:
        if wanted in (area["id"], area["metadata"]["name"]):
            return area
    sys.exit(f"No area named or with id {wanted!r}. Run `bridge_probe.py areas`.")


def _snapshot(bridge, area):
    """The on/brightness/colour state of every light in the area, keyed by light id."""
    states = {}
    for ref in area.get("light_services", []):
        light = bridge.clip("GET", "light/" + ref["rid"])[0]
        state = {"on": {"on": light["on"]["on"]}}
        if "dimming" in light:
            state["dimming"] = {"brightness": light["dimming"]["brightness"]}
        ct = light.get("color_temperature", {})
        if ct.get("mirek_valid") and ct.get("mirek") is not None:
            state["color_temperature"] = {"mirek": ct["mirek"]}
        elif "color" in light:
            state["color"] = {"xy": light["color"]["xy"]}
        states[ref["rid"]] = (light.get("metadata", {}).get("name", ref["rid"]), state)
    return states


def _same(a, b):
    def norm(s):
        out = {"on": s["on"]["on"], "bri": round(s.get("dimming", {}).get("brightness", 0))}
        if "color" in s:
            out["xy"] = (round(s["color"]["xy"]["x"], 3), round(s["color"]["xy"]["y"], 3))
        if "color_temperature" in s:
            out["mirek"] = s["color_temperature"]["mirek"]
        return out
    return norm(a) == norm(b)


def _test_pattern(t, channel_ids):
    """Red, green, blue, white for 1.5 s each, then a hue sweep across the channels."""
    steps = [(65535, 0, 0), (0, 65535, 0), (0, 0, 65535), (65535, 65535, 65535)]
    k = int(t / 1.5)
    if k < len(steps):
        return {c: steps[k] for c in channel_ids}
    out = {}
    for i, c in enumerate(channel_ids):
        r, g, b = colorsys.hsv_to_rgb((t * 0.25 + i / max(1, len(channel_ids))) % 1.0, 1, 1)
        out[c] = (int(r * 65535), int(g * 65535), int(b * 65535))
    return out


def cmd_stream(args):
    from hue_entertainment import EntertainmentSession, LightColorCommand
    bridge, creds = paired_bridge(args)
    bridge.confirm_identity()
    areas, _ = _areas(bridge)
    area = _pick(areas, args.area)
    if area.get("status") == "active":
        sys.exit(f"'{area['metadata']['name']}' is already streaming (another app?). Not touching it.")
    before = _snapshot(bridge, area)
    print(f"Saved the state of {len(before)} light(s). Streaming for {args.seconds} s...")
    channel_ids = [c["channel_id"] for c in area["channels"]]
    session = EntertainmentSession(bridge.target.host, creds["username"], creds["clientkey"],
                                   idle_timeout=0)
    report = {"frames": 0}
    interrupted = False

    async def run():
        nonlocal interrupted
        t0 = time.monotonic()
        # stop_others=False: never take the area from another client.
        await session.start(area["id"], stop_others=False)
        report["handshake_s"] = round(time.monotonic() - t0, 3)
        start = time.monotonic()
        try:
            while (now := time.monotonic() - start) < args.seconds:
                colours = _test_pattern(now, channel_ids)
                session.send([LightColorCommand(channel_id=c, red=r, green=g, blue=b)
                              for c, (r, g, b) in colours.items()])
                report["frames"] += 1
                await asyncio.sleep(1 / FRAMES_PER_SECOND)
        except asyncio.CancelledError:
            interrupted = True
        finally:
            report["stream_s"] = round(time.monotonic() - start, 2)
            await session.aclose()

    previous = signal.getsignal(signal.SIGINT)
    try:
        asyncio.run(run())
    except KeyboardInterrupt:
        interrupted = True
    except Exception as err:            # keep going: the lights must be restored
        report["error"] = f"{type(err).__name__}: {err}"
    finally:
        signal.signal(signal.SIGINT, previous)
        time.sleep(2)
        after = _snapshot(bridge, area)
        restored_by_bridge = all(_same(before[r][1], after[r][1]) for r in before)
        for rid, (name, state) in before.items():
            try:
                bridge.clip("PUT", "light/" + rid, state)
            except Exception as err:
                print(f"  could not restore {name}: {err}")
        time.sleep(1)
        final = _snapshot(bridge, area)
        print(json.dumps(report, indent=2))
        print("Bridge restored the lights by itself after stop:", restored_by_bridge)
        print("Lights back to their saved state now:",
              all(_same(before[r][1], final[r][1]) for r in before))
        if interrupted:
            print("Stopped early (Ctrl-C).")


def cmd_watch(args):
    """Poll each area's status: shows whether, and to which area, any client streams."""
    bridge, _ = paired_bridge(args)
    last = None
    end = time.time() + args.seconds
    while time.time() < end:
        areas, names = _areas(bridge)
        now = [(a["metadata"]["name"], a.get("status"),
                names.get((a.get("active_streamer") or {}).get("rid"), "-")) for a in areas]
        if now != last:
            stamp = time.strftime("%H:%M:%S")
            for name, status, who in now:
                print(f"{stamp}  {name}: {status}  streamer={who}")
            last = now
        time.sleep(1)


COMMANDS = {
    "discover": cmd_discover,
    "check": cmd_check,
    "pair": cmd_pair,
    "areas": cmd_areas,
    "stream": cmd_stream,
    "watch": cmd_watch,
}


def main():
    parser = argparse.ArgumentParser(description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--host", help="bridge address (or HUE_BRIDGE_HOST)")
    parser.add_argument("--bridge-id", help="16-character bridge id (or HUE_BRIDGE_ID)")
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("discover", help="list bridges answering mDNS")
    sub.add_parser("check", help="show a bridge's identity and certificate; needs no pairing")
    sub.add_parser("pair", help="create credentials; needs the link button")
    sub.add_parser("areas", help="list entertainment areas and channel positions")
    stream = sub.add_parser("stream", help="send a short test pattern, then restore the lights")
    stream.add_argument("--area", required=True, help="area name or id")
    stream.add_argument("--seconds", type=float, default=10)
    watch = sub.add_parser("watch", help="report which areas are streaming")
    watch.add_argument("--seconds", type=float, default=60)
    args = parser.parse_args()
    try:
        COMMANDS[args.command](args)
    except Refused as err:
        sys.exit(f"Safety stop, nothing sent: {err}")


if __name__ == "__main__":
    main()
