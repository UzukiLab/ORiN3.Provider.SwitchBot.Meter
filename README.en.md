# UzukiLab.ORiN3.Provider.SwitchBot.Meter

[![CI](https://github.com/UzukiLab/ORiN3.Provider.SwitchBot.Meter/actions/workflows/ci.yml/badge.svg)](https://github.com/UzukiLab/ORiN3.Provider.SwitchBot.Meter/actions/workflows/ci.yml)

[日本語](README.md) | English

A **third-party** [ORiN3](https://orin.jp/) provider that receives BLE advertisements from SwitchBot thermo-hygrometers
(Meter series) with the PC's Bluetooth adapter and provides temperature, humidity, dew point, saturation deficit,
absolute humidity, RSSI, battery level and model as ORiN3 Variables and Events.

> Part of the personal project **Uzuki Lab**. Not an official product of SwitchBot, the ORiN Consortium or DENSO WAVE, and not supported by them.

- NuGet: [`UzukiLab.ORiN3.Provider.SwitchBot.Meter`](https://www.nuget.org/packages/UzukiLab.ORiN3.Provider.SwitchBot.Meter)
- Provider ID: `712BDE73-863E-4146-9542-364715B7909B`
- Status: beta (`1.0.0-beta.3`)

## Supported environments

| | |
|---|---|
| OS | Windows 10 (1809+) / 11 (WinRT), Linux with BlueZ (Ubuntu, Raspberry Pi OS Arm64, …) |
| Runtime | .NET 8, ORiN3.Provider.Core 1.1.3 |
| Devices | SwitchBot Meter (`T`), Indoor/Outdoor Thermo-Hygrometer (`w`) — verified on hardware.<br>Meter Plus / Meter Pro / Meter Pro CO2 — planned, not verified. |

Linux has been tested with automated tests only; real hardware (e.g. Raspberry Pi) has not been tested yet.

## Install

The package is not signed by the ORiN3 signing scheme, so the ORiN3 Remote Engine CLI needs the `-fs` option:

```
orin3.remoteengine prov install <path>\UzukiLab.ORiN3.Provider.SwitchBot.Meter.1.0.0-beta.3.nupkg -fs
```

While the package is a prerelease (beta), the NuGet list in ORiN3 Configurator does not show it by default. Turn on the option to include prerelease packages to see it.

## Build and test

Requires the .NET 8 SDK.

```
dotnet test UzukiLab.ORiN3.Provider.SwitchBot.Meter.sln
dotnet pack src/UzukiLab.ORiN3.Provider.SwitchBot.Meter -c Release   # → out/
```

GitHub Actions builds and tests every push and publishes to nuget.org when a version tag is pushed (see [ci.yml](.github/workflows/ci.yml) and [release.yml](.github/workflows/release.yml)).

The provider manual (`src/UzukiLab.ORiN3.Provider.SwitchBot.Meter/_Doc/Manual/Provider/`) and the
[architecture page](docs/architecture.md) are written in Japanese.

## License

MIT License, Copyright (c) 2026 Hirota Touma — see [LICENSE](LICENSE).
The bundled third-party components keep their own licenses; in particular the DENSO WAVE ORiN3.Provider.Core related
assemblies are **not** under the MIT License. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
