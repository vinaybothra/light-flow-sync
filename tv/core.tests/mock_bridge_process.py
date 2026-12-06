#!/usr/bin/env python3
"""Expose the Python mock bridge to the C# integration tests.

stdin/stdout are a private test-control channel. All credentials are the mock's
public synthetic fixtures, never the user's bridge configuration.
"""
import hashlib
import json
from pathlib import Path
import socket
import subprocess
import sys
import time

sys.path.insert(0, str(Path(__file__).resolve().parent))
from mock_bridge import MockBridge, openssl_binary, free_port, BRIDGE_ID, USERNAME, CLIENTKEY  # noqa: E402
from cryptography import x509  # noqa: E402
from cryptography.hazmat.primitives.serialization import Encoding  # noqa: E402


BUTTON_ID = "bbbbbbbb-0001-4000-8000-000000000002"


def emit(value):
    print(json.dumps(value), flush=True)


def expected_restore(light):
    """The CLIP v2 body that puts one light back as it was, as the engine must send it.

    Colour-temperature lights report both xy and mirek; `mirek_valid` says which is in
    effect. Brightness and colour go only to a light that was on, because a dimming
    write switches a light on.
    """
    on = bool((light.get("on") or {}).get("on", False))
    body = {"on": {"on": on}, "dynamics": {"duration": 400}}
    if on:
        brightness = (light.get("dimming") or {}).get("brightness")
        ct = light.get("color_temperature") or {}
        xy = (light.get("color") or {}).get("xy")
        if brightness is not None:
            body["dimming"] = {"brightness": brightness}
        if ct.get("mirek_valid") and ct.get("mirek") is not None:
            body["color_temperature"] = {"mirek": ct["mirek"]}
        elif isinstance(xy, dict):
            body["color"] = {"xy": dict(xy)}
    return [light["id"], body]


class ObservedMockBridge(MockBridge):
    """Keep the Python HTTP oracle; expose OpenSSL's decoded close alerts too."""

    def start_https(self):
        port = super().start_https()
        bridge = self
        reference_handler = self._httpd.RequestHandlerClass

        class Handler(reference_handler):
            def do_GET(self):
                if self.path == "/eventstream/clip/v2":
                    # The bridge's event stream: one Brighten press, sent in two pieces.
                    if self.headers.get("hue-application-key") != USERNAME:
                        return self._send(403, {"errors": [{"description": "unauthorized user"}]})
                    self.send_response(200)
                    self.send_header("Content-Type", "text/event-stream")
                    self.end_headers()
                    event = json.dumps([{"creationtime": "2026-12-05T20:00:00Z", "id": "e1", "type": "update", "data": [{
                        "id": BUTTON_ID, "type": "button", "owner": {"rid": "aaaaaaaa-0000-4000-8000-000000000001", "rtype": "device"},
                        "button": {"button_report": {"event": "initial_press", "updated": "2026-12-05T20:00:00Z"}}}]}])
                    message = (": hi\n\nid: 1:0\ndata: " + event + "\n\n").encode("utf-8")
                    try:
                        self.wfile.write(message[:40]); self.wfile.flush()
                        time.sleep(0.2)
                        self.wfile.write(message[40:]); self.wfile.flush()
                        time.sleep(5)
                    except OSError:
                        pass
                    self.close_connection = True
                    return None
                if self.path == "/clip/v2/resource/light":
                    bridge.requests.append(("GET", self.path, None))
                    return self._send(200, {"errors": [], "data": list(bridge.lights.values())})
                return super().do_GET()

        self._httpd.RequestHandlerClass = Handler
        return port

    def start_stream_endpoint(self, openssl):
        self.stream_port = free_port(socket.SOCK_DGRAM)
        self._stream_file = open(self._stream_out, "wb")
        self.alert_path = Path(self.tmpdir) / "alerts.log"
        # OpenSSL, rather than this test, decrypts and identifies close_notify.
        with self.alert_path.open("wb") as alerts:
            self._openssl = subprocess.Popen(
                [openssl, "s_server", "-dtls1_2", "-listen", "-accept", str(self.stream_port),
                 "-nocert", "-psk_identity", USERNAME, "-psk", CLIENTKEY,
                 "-cipher", "PSK-AES128-GCM-SHA256", "-quiet", "-state"],
                stdin=subprocess.PIPE, stdout=self._stream_file, stderr=alerts)
        time.sleep(0.6)
        return self.stream_port

    def received_close_notify(self):
        return "alert read:warning:close notify" in self.alert_path.read_text(errors="replace")


def main():
    openssl = openssl_binary()
    if not openssl:
        raise SystemExit("The mock bridge needs OpenSSL with DTLS-PSK support.")
    with ObservedMockBridge(require_link_button=True) as mock:
        mock.start_https()
        mock.start_stream_endpoint(openssl)
        certificate = x509.load_pem_x509_certificate(Path(mock.cert_path).read_bytes()).public_bytes(Encoding.DER)
        emit(dict(bridge=dict(ip="127.0.0.1", id=BRIDGE_ID, username=USERNAME, clientkey=CLIENTKEY,
                              cert_sha256=hashlib.sha256(certificate).hexdigest(),
                              https_port=mock.https_port, stream_port=mock.stream_port),
                  area=dict(id=mock.area["id"], name="Mock area")))
        for line in sys.stdin:
            command = json.loads(line)["command"]
            if command == "quit":
                break
            if command == "state":
                expected = [expected_restore(light) for light in mock.lights.values() if light.get("id")]
                emit(dict(started=mock.stream_started, stopped=mock.stream_stopped,
                          requests=mock.requests, transitions=mock.transition_zero_lights,
                          light_writes=mock.light_writes, expected_restore=expected,
                          stream_hex=mock.stream_bytes().hex(), close_notify=mock.received_close_notify()))
            else:
                raise ValueError("Unknown test command")


if __name__ == "__main__":
    main()
