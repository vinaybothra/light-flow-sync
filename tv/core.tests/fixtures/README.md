# Test fixtures

The engine tests compare the C# port against results recorded from a reference
implementation. Each fixture is made by a generator in `tv/core.tests/` that runs the
reference on synthetic input and records the SHA-256 of the source it ran.

| Fixture | Generator | Reference it runs |
| --- | --- | --- |
| `mapping.json` | `generate_mapping_fixtures.py` | `hue/huesync/mapping.py`, `hue/huesync/huestream.py` |
| `native.json`, `*.der` | `generate_native_fixtures.py` | `hue/huesync/bridge.py`, `service.py`, `edges.py` |
| `area-listing.json` | `generate_area_fixtures.py` | `hue/huesync/bridge.py` |
| `pairing.json` | `generate_pairing_fixtures.py` | `hue/huesync/bridge.py` |
| `capture-average.json` | `generate_capture_fixtures.py` | The [frozen C# capture reference](../oracle/capture/README.md) |

No generator loads bridge configuration or credentials. Channel ids, positions,
colours, the area UUID and the certificates are synthetic.

## Regenerate and check

From the repository root, with the Python from `hue/requirements-dev.txt`. Use Python
3.11 (3.9 and 3.10 also match). Python 3.12 changed floating-point summation and can
change a packet at a rounding boundary, so it is not the oracle toolchain. The capture
generator also needs the .NET 6 SDK.

```sh
for g in tv/core.tests/generate_*_fixtures.py; do "$HUESYNC_PYTHON" "$g"; done          # regenerate
for g in tv/core.tests/generate_*_fixtures.py; do "$HUESYNC_PYTHON" "$g" --check; done  # verify
dotnet test tv/core.tests/Core.Tests.csproj -c Release
```

> [!IMPORTANT]
> CI runs every generator with `--check`. After any change under `hue/huesync/`,
> regenerate, and review the diff against the Python change. Do not adjust expected
> values to match the C# port.

`--check` verifies provenance and results. Floating-point comparisons allow an absolute
error of `1e-12` for host math-library differences. Source hashes, types, structure,
integer values and complete wire messages must match exactly.

Mapping tests read the committed fixtures and need neither Python nor a bridge. The
full suite also runs the Python mock bridge integration tests.

## Mapping

Each case contains the raw channel inputs, clamped and fitted placements, frontness,
perimeter positions, sparse normalised weights, diagnostic output, and a sequence of
frames. `zones_hex` contains only consecutive 8-bit RGB triples in perimeter order (no
UDP header). Each frame carries Python's mapped sRGB doubles and the complete HueStream
message, including its sequence byte.

Coverage includes absolute/stretch fitting, the 0.25 stretch threshold, flat axes,
front/back depth blending around y=0.1, nonsequential channel IDs, position clamping,
horizontal/vertical-only geometry, sparse pruning, Gaussian underflow, both blend modes,
gain/fade/clipping, per-zone impulses, and seeded random 20-channel layouts. Transfer
fixtures cover all 256 sRGB byte values and the adjacent doubles around each
transfer-function threshold.

Mapping fixtures cover the shared colour pipeline. Average's capture-side salience and
temporal smoothing live in `tv/service/Sampler.cs`; gamut projection is shared through
`tv/core/HueGamut.cs`. No additional smoothing or gamut stage is applied to Average.

## Bridge and sender

`native.json` covers channel parsing, light snapshots and restore request bodies,
unwritten-zone repair, configuration defaults, and the actual Python sender loop under
a virtual clock. The public `.der` certificates use different subject and issuer names;
their temporary signing keys are discarded. Regeneration reuses those certificates to
keep the fixtures deterministic.

`FrameRepair` repairs unwritten capture zones in the native mailbox. Pairing and bridge
trust are described in the [architecture guide](../../../docs/architecture.md#trust-and-secrets);
measuring on a TV in [docs/development.md](../../../docs/development.md#measuring-on-the-tv).

`area-listing.json` runs Python's `Bridge.entertainment_configurations()` against
synthetic responses. The C# client must match the GET path, the returned resources and
the rejection and empty behaviour.

## Capture reference and Dominant mode

`capture-average.json` comes from executing the
[frozen C# capture reference](../oracle/capture/README.md). The generator compiles its
`Sampler.cs` and `Config.cs`, calls their pure frame and gamut analysis on synthetic
inputs, and records the output. No TV, capture library or real screen content is
involved. The generator verifies both source hashes.

The tests compare whole Average frames byte for byte, both with and without histogram
collection, and compare gamut projection with the reference at `1e-12`. Each frame starts
with fresh temporal state, so these fixtures check capture conversion, sampling geometry,
salience, gamut mapping and output quantization; they do not prove the full temporal
response curve.

Dominant selection has no fixture; it is exercised with synthetic scene properties in
`ColourComparisonTests.cs`.
