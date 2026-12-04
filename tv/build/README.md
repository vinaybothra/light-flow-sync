# Shared build targets

MSBuild files that the engine projects import.

| File | What it does |
| --- | --- |
| `PrivateJson.targets` | Gives Json.NET a private assembly name at build time |
| `PrivateJsonReference.targets` | Lets the service and the tests reference that private assembly |
| `PublicPaths.props` | Keeps the builder's own paths out of release binaries |

## Private Json.NET assembly

Tizen can preload a Newtonsoft.Json assembly that is incompatible with the app's
dependency. This can cause a `FileLoadException` during initialization even when the
required version is in the package: a packaged DLL's presence does not decide which
assembly the platform loader binds to.

`PrivateJson.targets` uses Mono.Cecil 0.11.6 at build time to give the upstream 13.0.4
**netstandard2.0** DLL the assembly name `LightFlowSync.Json`. It keeps the
implementation and namespaces and removes the original strong-name signature, which no
longer applies once the identity changes. The TV package is written unsigned and
signed by the installer.
Json.NET's MIT license ships in `tv/licenses/`. Generated binaries stay under the
ignored `obj/`; Cecil is never packaged.

Core compiles against this private identity from the start. The service and the tests
import `PrivateJsonReference.targets` because Core's public bridge API exposes Json.NET
types. There is no post-build rewriting of Core, no runtime binding redirect and no
downgrade of the production JSON implementation.

The test host has its own Newtonsoft.Json dependency. Its compile assets are excluded so
the tests exercise the private netstandard2.0 DLL, exactly as the TV does, instead of
NuGet selecting the net6.0 JSON asset for tests on a computer.

## Public paths

Release builds omit PDBs and import `PublicPaths.props`, which maps the checkout to
`/src/light-flow-sync`. This also rewrites the `CallerFilePath` strings emitted by
Tizen's logging API; removing debug symbols alone does not remove those paths from the
service DLLs.
