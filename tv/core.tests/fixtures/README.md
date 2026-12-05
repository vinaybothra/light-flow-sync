# Test fixtures

The engine tests compare the C# engine against results recorded from a reference
implementation. The fixtures are frozen: each records the SHA-256 of the source it was
made from, and expected values are never adjusted to match the engine.

| Fixture | Recorded from |
| --- | --- |
| `mapping.json` | The earlier Python implementation's mapping and HueStream encoder, which drove real lights |
| `native.json`, `*.der` | The earlier Python implementation's bridge client, sender loop and edge handling |
| `area-listing.json` | The earlier Python bridge client's area listing |
| `pairing.json` | The earlier Python bridge client's pairing |
| `capture-average.json` | The [frozen C# capture reference](../oracle/capture/README.md), through `generate_capture_fixtures.py` |

No fixture holds bridge configuration or credentials. Channel ids, positions, colours,
the area UUID and the certificates are synthetic.

## Check

```sh
python3 tv/core.tests/generate_capture_fixtures.py --check   # needs the .NET 6 SDK
dotnet test tv/core.tests/Core.Tests.csproj -c Release
```

CI runs both. Floating-point comparisons allow an absolute error of `1e-12` for host
math-library differences. Types, structure, integer values and complete wire messages
must match exactly.

Mapping tests read the committed fixtures and need neither Python nor a bridge. The
full suite also runs the integration tests against the mock bridge
(`tv/core.tests/mock_bridge.py`).

## Mapping

Each case contains the raw channel inputs, clamped and fitted placements, frontness,
perimeter positions, sparse normalised weights, diagnostic output, and a sequence of
frames. `zones_hex` contains only consecutive 8-bit RGB triples in perimeter order (no
UDP header). Each frame carries the reference's mapped sRGB doubles and the complete HueStream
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
unwritten-zone repair, configuration defaults, and the reference sender loop under a
virtual clock. The public `.der` certificates use different subject and issuer names;
their temporary signing keys were discarded.

`FrameRepair` repairs unwritten capture zones in the native mailbox. Pairing and bridge
trust are described in the [architecture guide](../../../docs/architecture.md#trust-and-secrets);
measuring on a TV in [docs/development.md](../../../docs/development.md#measuring-on-the-tv).

`area-listing.json` records the reference's area listing against synthetic responses. The C# client must match the GET path, the returned resources and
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
