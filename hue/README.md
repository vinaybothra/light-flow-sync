# Legacy Python reference

> [!NOTE]
> This is legacy reference code, not part of the TV app. It is an earlier desktop
> service that received edge colours from the TV over UDP and streamed them to the
> bridge. The TV now does all of that itself. Nothing here runs during normal playback,
> and it gets only the fixes its two remaining jobs need.

## What it is still used for

| Job | How |
| --- | --- |
| **Test oracle** | Fixture generators in `tv/core.tests/` run its mapping, stream encoder, bridge parsing and sender loop, and record the results the engine must match. See [the fixtures README](../tv/core.tests/fixtures/README.md) |
| **Mock bridge** | `tests/mock_bridge.py` is a stand-in bridge with real HTTPS and DTLS. The engine's integration tests start it |

The capture sampler has a separate
[frozen C# reference](../tv/core.tests/oracle/capture/README.md).

> [!IMPORTANT]
> A change under `huesync/` changes the source hashes the fixtures record. Regenerate
> the fixtures afterwards; CI checks them.

## Run the tests

Needs Python 3.9.2 or later and OpenSSL 3 on the `PATH`. Use Python 3.11 to regenerate
fixtures (3.9 and 3.10 also match). From the repository root:

```bash
python3 -m venv .venv
.venv/bin/pip install -r hue/requirements-dev.txt
(cd hue && ../.venv/bin/python -m unittest discover -s tests -t .)
```

Without OpenSSL 3 the DTLS integration tests are skipped (macOS's own `openssl` is
LibreSSL). Set `HUESYNC_REQUIRE_OPENSSL=1` to make that a failure, as CI does.

## What is here

| Path | What it is |
| --- | --- |
| `huesync/` | The reference client and service: pairing, areas, mapping, HueStream encoding, DTLS, and a control page |
| `tests/` | Its tests |
| `tests/mock_bridge.py` | The mock bridge |
| `tools/edge_sim.py` | Supplies synthetic TV frames to the integration tests |

All test credentials and responses are synthetic. OpenSSL provides an independent DTLS
peer, so the client is not tested against itself.

## If you run the service

Every listener binds `127.0.0.1` unless configured otherwise.

| Listener | Default | To widen it |
| --- | --- | --- |
| Control page (no login) | `127.0.0.1:9080` | `huesync run --web-bind <address>`, the `HUESYNC_WEB_BIND` variable, or `web.bind` in the configuration. A warning is logged |
| Edge frames from the TV | `127.0.0.1:9001` | `input.bind` in the configuration. A warning is logged |
| Discovery replies to the TV | `127.0.0.1:9003` | Follows `input.bind`; a TV's broadcast is heard only on `0.0.0.0` |

> [!WARNING]
> The control page can switch and change the lights and has no login. Open it to a
> network only if everyone on that network may do that.
