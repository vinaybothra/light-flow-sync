# Frozen capture oracle

These frozen `Sampler.cs` and `Config.cs` files define the reference output for
Average's capture tests. Keep their implementation and constants unchanged.

## Origin and licence

| | |
| --- | --- |
| **What** | A frozen copy of this project's own TV service files `tv/service/Sampler.cs` and `tv/service/Config.cs` at version 7.0.5, an internal build from before the first public release (0.1.0). The namespace `HueSyncProbe` is the service's |
| **Licence** | The repository's [MIT License](../../../../LICENSE). Third-party notices for the TV code are in [`tv/THIRD_PARTY_NOTICES.md`](../../../THIRD_PARTY_NOTICES.md) |
| **Shipped** | No. The test project and the TV package exclude these files; only the capture fixture generator compiles them |

## How it is used

`generate_capture_fixtures.py` checks both source SHA-256 hashes before compiling
them in a temporary standalone project. It calls only the pure frame and gamut
analysis with synthetic inputs; no native capture function is invoked. The
main test project excludes these duplicate types from compilation.

Do not update this copy to match production changes. Python supplies the
separate reference for mapping, packet encoding and bridge behaviour.
