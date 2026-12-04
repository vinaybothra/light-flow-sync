# Licenses and third-party notices

Third-party code in this directory and in `hue/`, with the license each part is used
under. Each linked license governs its own component.

## Included source and packaged libraries

| Component | Version / role | License and notice |
| --- | --- | --- |
| [tizen-os-ambilight](https://github.com/exzos28/tizen-os-ambilight) by exzos | Adapted capture research/code and its derivatives | [MIT](licenses/tizen-os-ambilight.txt) |
| [Json.NET](https://github.com/JamesNK/Newtonsoft.Json/tree/13.0.4) | 13.0.4, `netstandard2.0`, shipped as `LightFlowSync.Json.dll` | [MIT notice](licenses/Json.NET.txt) |
| [Bouncy Castle C#](https://github.com/bcgit/bc-csharp) | BouncyCastle.Cryptography 2.7.0, `netstandard2.0`, shipped as `BouncyCastle.Cryptography.dll` | [Bouncy Castle license](licenses/BouncyCastle.txt) (MIT) |
| [React](https://github.com/facebook/react) | react and react-dom 19.3.1, scheduler 0.28.0, bundled into the launcher's script | [MIT](app/licenses/React-MIT.txt); see the [launcher notices](app/THIRD_PARTY_NOTICES.md) |

The files in [licenses/](licenses) and [app/licenses/](app/licenses) ship inside the TV
package, in `res/wgt/licenses/`, together with this project's own
[LICENSE](../LICENSE) as `LightFlowSync-LICENSE.txt`. The packager refuses a release
when a production npm dependency or a bundled assembly has no license text there, or
when a bundled text no longer carries the copyright lines of the NuGet package in use.

Json.NET's assembly name and strong-name metadata are changed at build time to
avoid binding to the TV's older Newtonsoft.Json assembly. Its implementation,
namespaces, version and upstream copyright are preserved. The packager removes the
service's build signatures and writes the package unsigned; the installer signs it
for the TV.

The capture library is supplied by the TV firmware and loaded at runtime.
This project does not redistribute proprietary Samsung capture binaries.

## Build, test and installation tools

These are obtained separately by the developer or installer. Their binaries
are not distributed in this repository or in the TV package.

| Component | Selected version / use | License reference |
| --- | --- | --- |
| [Tizen.NET.Sdk](https://www.nuget.org/packages/Tizen.NET.Sdk/1.1.9) | 1.1.9, TPK build/signing | Apache-2.0, as declared by the NuGet package |
| [TizenFX / Tizen.NET reference packages](https://github.com/Samsung/TizenFX) | API 5 references selected by `tizen50` | Apache-2.0 |
| [.NET SDK](https://github.com/dotnet/sdk) | 6.0.428, compiler and desktop test host | MIT; SDK components include their own notices |
| [Mono.Cecil](https://github.com/jbevain/cecil/tree/0.11.6) | 0.11.6, private JSON assembly generation | MIT |
| [Microsoft.NET.Test.Sdk](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk/17.13.0) | 17.13.0, test tooling | Microsoft .NET Library license (`LICENSE_NET.txt` in that package); component notices also apply |
| [xUnit.net](https://www.nuget.org/packages/xunit/2.9.3) | 2.9.3, test framework | Apache-2.0 |
| [xunit.runner.visualstudio](https://www.nuget.org/packages/xunit.runner.visualstudio/3.0.2) | 3.0.2, test adapter | Apache-2.0 |
| [Python](https://docs.python.org/3/license.html) | Reference client and test harness | Python Software Foundation license and included component notices |
| [cryptography](https://github.com/pyca/cryptography/tree/51.0.1) | 51.0.1, reference/test cryptography | Apache-2.0 OR BSD-3-Clause; downloaded wheels include additional notices |
| [OpenSSL](https://www.openssl.org/source/license.html) | OpenSSL 3, independent DTLS test peer | Apache-2.0 |
| [Apps2Samsung](https://github.com/Apps2Samsung/Apps2Samsung) | Recommended separate TV installer | [GPL-3.0](https://github.com/Apps2Samsung/Apps2Samsung/blob/beta/LICENSE); not shipped in the package, see its own notices |
| [tizen-community-packages](https://github.com/Apps2Samsung/tizen-community-packages/tree/94f5afbd1564e5e0363f08ece55b2119b9f889a7) | The signed-list generator, run by `.github/workflows/apps2samsung.yml` (adapted from its `templates/independent-repo`); not shipped in the package | [MIT](https://github.com/Apps2Samsung/tizen-community-packages/blob/main/LICENSE), Copyright (c) 2025 Patrick Stel |

Package managers also retrieve transitive build/test dependencies under their
own terms. Consult their package metadata and included notices when redistributing
those tools. This application license does not relicense external components.
