# Third-party notices

The MIT License in [LICENSE](LICENSE) applies only to the source code in this repository and to the assemblies built
from it (`UzukiLab.ORiN3.Provider.SwitchBot.Meter`, `SwitchBot.*`), authored by Hirota Touma.

This repository does **not** contain any third-party binaries. They are restored from nuget.org at build time and are
bundled into the provider package (`lib/net8.0`). Each component keeps its own license; the license texts are shipped
in [`src/UzukiLab.ORiN3.Provider.SwitchBot.Meter/_License`](src/UzukiLab.ORiN3.Provider.SwitchBot.Meter/_License)
and in the package under `lib/net8.0/_License`.

## DENSO WAVE INCORPORATED (not MIT)

The ORiN3.Provider.Core related assemblies are subject to DENSO WAVE's license agreement, **not** to the MIT License of
this repository:

- `ORiN3.Provider.Core`, `ORiN3.Provider.Core.AspNetCore`, `ORiN3.Provider.Core.Auth`
- `Design.ORiN3.Provider.Core`, `Design.ORiN3.Provider.Core.Auth`
- `Colda.*`, `Message.Colda.Logging`

License text: `_License/ORiN3.Provider.Core/LICENSE.txt`

## ORiN Consortium (MIT)

- `Design.ORiN3.Common`, `Design.ORiN3.Provider`, `Message.ORiN3.Provider`, `ORiN3.Provider.Config`

License text: `_License/ORiN Consortium/LICENSE`

## Other components

| Component | License | License file (`_License/…`) |
|---|---|---|
| Tmds.DBus.Protocol (Linux backend) | MIT | `Tmds.DBus.Protocol/LICENSE.txt` |
| Microsoft.Windows.SDK.NET / WinRT.Runtime (Windows backend) | Microsoft Windows SDK license | `Microsoft.Windows.SDK.NET/LICENSE.txt` |
| Google.Protobuf | BSD-3-Clause | `Google.Protobuf/LICENSE` |
| Grpc.AspNetCore.* / Grpc.Net.* / Grpc.Core.Api | Apache-2.0 | `Grpc.Core/LICENSE` |
| OpenTelemetry.* | Apache-2.0 | `OpenTelemetry.*/LICENSE.TXT`, `OpenTelemetry/THIRD-PARTY-NOTICES.TXT` |
| NLog | BSD-3-Clause | `NLog/LICENSE.txt` |
| System.IO.Abstractions / TestableIO.* | MIT | `System.IO.Abstractions/LICENSE` |
| Microsoft.Extensions.* / System.* | MIT | `dotNet Platform/LICENSE` |
| Microsoft.IdentityModel.* / System.IdentityModel.Tokens.Jwt | MIT | `Microsoft.IdentityModel/LICENSE.txt` |

Some license files (Grpc.Core, OpenTelemetry.*, dotNet Platform) come with the NuGet packages themselves and are copied
into `_License` at build time.

Test-only dependencies (xUnit, Microsoft.NET.Test.Sdk, coverlet) are not bundled into the package.
