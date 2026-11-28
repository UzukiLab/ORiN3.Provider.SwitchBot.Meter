# Azemichi.ORiN3.Provider.SwitchBot.Meter

[日本語](#日本語) | English

A **third-party** [ORiN3](https://orin.jp/) provider that receives BLE advertisements from SwitchBot thermo-hygrometers
(Meter series) with the PC's Bluetooth adapter and provides temperature, humidity, dew point, saturation deficit,
absolute humidity, RSSI, battery level and model as ORiN3 Variables and Events.

> Part of the personal project **Azemichi (畦道)**. Not affiliated with SwitchBot, the ORiN Consortium or DENSO WAVE.

- NuGet: [`Azemichi.ORiN3.Provider.SwitchBot.Meter`](https://www.nuget.org/packages/Azemichi.ORiN3.Provider.SwitchBot.Meter)
- Provider ID: `EF3AD9B9-B20B-4FB1-B852-CCA74557F2A0`
- Status: beta (`1.0.0-beta.1`)

## Supported environments

| | |
|---|---|
| OS | Windows 10 (1809+) / 11 (WinRT), Linux with BlueZ (Ubuntu, Raspberry Pi OS Arm64, …) |
| Runtime | .NET 8, ORiN3.Provider.Core 1.1.3 |
| Devices | SwitchBot Meter (`T`), Indoor/Outdoor Thermo-Hygrometer (`w`) — verified on hardware.<br>Meter Plus / Meter Pro / Meter Pro CO2 — planned, not verified. |

Linux has been tested with automated tests only; real hardware (e.g. Raspberry Pi) has not been tested yet.

## Object tree

```
Root
 └─ BluetoothController            ("Adapter Name", "Active Scan Interval Seconds", …)
     ├─ DiscoveredDevicesVariable / DeviceStatusesVariable
     ├─ UnknownDeviceDetectedEvent
     └─ ThermoHygrometerController ("MAC Address", "Stale Timeout Seconds", "Temperature Unit", "Saturation Deficit Unit")
         ├─ Temperature / Humidity / DewPoint / SaturationDeficit / AbsoluteHumidity
         ├─ Rssi / LastReceived / IsAlive / Battery / Model / Snapshot
         └─ MeasurementReceivedEvent / AliveChangedEvent
```

See the provider manual (`src/Azemichi.ORiN3.Provider.SwitchBot.Meter/_Doc/Manual/Provider/ja/index.html`, Japanese)
for options, status bits and error codes.

## Install

The package is not signed by the ORiN3 signing scheme, so the ORiN3 Remote Engine CLI needs the `-fs` option:

```
orin3.remoteengine prov install <path>\Azemichi.ORiN3.Provider.SwitchBot.Meter.1.0.0-beta.1.nupkg -fs
```

## Build and test

Requires the .NET 8 SDK. The Windows backend can be built on Linux (`EnableWindowsTargeting`).

```
dotnet build Azemichi.ORiN3.Provider.SwitchBot.Meter.sln
dotnet test  Azemichi.ORiN3.Provider.SwitchBot.Meter.sln --no-build
dotnet pack  src/Azemichi.ORiN3.Provider.SwitchBot.Meter -c Release   # → out/
```

## Repository layout

| Folder | Contents |
|---|---|
| `src/SwitchBot.Core` | SwitchBot advertisement parsing and derived values (no ORiN3 dependency) |
| `src/SwitchBot.Ble.*` | BLE receiving: abstractions, Windows (WinRT), Linux (BlueZ over D-Bus), run-time loader |
| `src/SwitchBot.Meter.ProviderLogic` | Provider logic independent of ORiN3 |
| `src/Azemichi.ORiN3.Provider.SwitchBot.Meter` | Thin ORiN3 layer, `.orin3providerconfig`, manual, package definition |
| `tests/` | xUnit tests |
| `tools/BleProbe` | Command-line BLE reception check |
| `tools/ProviderSmokeTest` | Hardware check through a local ORiN3 Remote Engine |
| `docs/` | [Architecture and class diagrams](docs/architecture.md) |

## License

MIT License, Copyright (c) 2026 Hirota Touma — see [LICENSE](LICENSE).
The bundled third-party components keep their own licenses; in particular the DENSO WAVE ORiN3.Provider.Core related
assemblies are **not** under the MIT License. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

---

## 日本語

PC の Bluetooth で SwitchBot 温湿度計（Meter シリーズ）の BLE 広告を受信し、温度・湿度と、露点・飽差・絶対湿度などの計算値、
RSSI・電池残量・機種を ORiN3 の Variable / Event として提供する**サードパーティ製**のプロバイダーです。

> 個人プロジェクト「畦道（Azemichi）」の成果物です。SwitchBot 社、ORiN 協議会、デンソーウェーブとは関係ありません。

- 対応 OS: Windows 10（1809 以降）/ 11、Linux（BlueZ）。Linux は自動テストでのみ確認済みで、実機（Raspberry Pi など）は未確認です。
- 対応機種: SwitchBot 温湿度計（`T`）、防水温湿度計（`w`）は実機確認済み。プラス / プロ / プロ CO2 は対応予定（未確認）。
- インストール: 署名がないため `orin3.remoteengine prov install <nupkg> -fs` を使います。
- 詳しい使い方はプロバイダーマニュアル（`src/Azemichi.ORiN3.Provider.SwitchBot.Meter/_Doc/Manual/Provider/ja/index.html`）を参照してください。
- ライセンス: MIT（Copyright (c) 2026 Hirota Touma）。同梱の DENSO WAVE 製 ORiN3.Provider.Core 関連ライブラリは MIT の対象外で、
  DENSO WAVE の使用許諾に従います（[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)）。
