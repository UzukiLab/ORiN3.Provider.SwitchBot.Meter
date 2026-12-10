# UzukiLab.ORiN3.Provider.SwitchBot.Meter

[![CI](https://github.com/UzukiLab/ORiN3.Provider.SwitchBot.Meter/actions/workflows/ci.yml/badge.svg)](https://github.com/UzukiLab/ORiN3.Provider.SwitchBot.Meter/actions/workflows/ci.yml)

日本語 | [English](README.en.md)

PC の Bluetooth で SwitchBot 温湿度計（Meter シリーズ）の BLE アドバタイズを受信し、温度・湿度と、露点・飽差・絶対湿度などの計算値、
RSSI・電池残量・機種を [ORiN3](https://orin.jp/) の Variable / Event として提供する**サードパーティ製**のプロバイダーです。

> 個人プロジェクト「Uzuki Lab」の成果物です。SwitchBot 社、ORiN 協議会、デンソーウェーブの公式製品ではなく、各社のサポート対象外です。

- NuGet: [`UzukiLab.ORiN3.Provider.SwitchBot.Meter`](https://www.nuget.org/packages/UzukiLab.ORiN3.Provider.SwitchBot.Meter)
- プロバイダー ID: `712BDE73-863E-4146-9542-364715B7909B`
- 状態: ベータ版（`1.0.0-beta.3`）

## 特長

- SwitchBot ハブ不要。PC の Bluetooth だけで、複数の温湿度計を同時に受信できます。
- 温度・湿度に加えて、露点・飽差（g/m³ または kPa）・絶対湿度を計算して返します。施設園芸の環境管理や結露の監視に使えます。
- 受信が途絶えた機器を検出し、Event（`AliveChanged`）で通知します。
- 1 つのパッケージで Windows と Linux の両方に対応しています。

## 対応環境

| 項目 | 内容 |
|---|---|
| OS | Windows 10（1809 以降）/ 11（WinRT）、Linux（BlueZ。Ubuntu、Raspberry Pi OS Arm64 など） |
| ランタイム | .NET 8、ORiN3.Provider.Core 1.1.3 |
| 対応機種 | SwitchBot 温湿度計（`T`）、防水温湿度計（`w`）は実機で確認済み。<br>温湿度計プラス / 温湿度計 Pro / 温湿度計 Pro CO2 は対応予定（未確認） |

Linux は自動テストでのみ確認済みで、実機（Raspberry Pi など）では未確認です。

## オブジェクト構成

```
Root
 └─ BluetoothController            （"Adapter Name"、"Active Scan Interval Seconds" など）
     ├─ DiscoveredDevicesVariable / DeviceStatusesVariable
     ├─ UnknownDeviceDetectedEvent
     └─ ThermoHygrometerController （"MAC Address"、"Stale Timeout Seconds"、"Temperature Unit"、"Saturation Deficit Unit"）
         ├─ Temperature / Humidity / DewPoint / SaturationDeficit / AbsoluteHumidity
         ├─ Rssi / LastReceived / IsAlive / Battery / Model / Snapshot
         └─ MeasurementReceivedEvent / AliveChangedEvent
```

- BluetoothController が PC の Bluetooth アダプター 1 つを表し、その下に温湿度計 1 台ごとの ThermoHygrometerController を作ります。
- オプション、ステータスのビット、エラーコードの詳細は、プロバイダーマニュアル
  （`src/UzukiLab.ORiN3.Provider.SwitchBot.Meter/_Doc/Manual/Provider/ja/index.html`）を参照してください。
- 内部の構成とクラス図は [docs/architecture.md](docs/architecture.md) にあります。

## インストール

ORiN3 の署名がないパッケージのため、ORiN3 Remote Engine の CLI で `-fs` オプションを付けてインストールします。

```
orin3.remoteengine prov install <パス>\UzukiLab.ORiN3.Provider.SwitchBot.Meter.1.0.0-beta.3.nupkg -fs
```

β版（プレリリース版）のあいだは、ORiN3 Configurator の NuGet 一覧に初期設定では表示されません。「プレリリースを含める」をオンにすると表示されます。

## ビルドとテスト

.NET 8 SDK が必要です。Windows 用の部分も Linux 上でビルドできます（`EnableWindowsTargeting`）。

```
dotnet test UzukiLab.ORiN3.Provider.SwitchBot.Meter.sln
dotnet pack src/UzukiLab.ORiN3.Provider.SwitchBot.Meter -c Release   # → out/
```

テストのほとんどは偽の BLE 受信部品を使うので、Bluetooth のない環境でも動きます。

GitHub Actions で、push のたびにビルドとテストを行い、バージョンのタグを付けると nuget.org に公開します（[ci.yml](.github/workflows/ci.yml)、[release.yml](.github/workflows/release.yml)）。

## フォルダー構成

| フォルダー | 内容 |
|---|---|
| `src/SwitchBot.Core` | SwitchBot のアドバタイズの解析と、露点などの計算（ORiN3 に依存しない） |
| `src/SwitchBot.Ble.*` | BLE 受信：抽象、Windows（WinRT）、Linux（D-Bus 経由の BlueZ）、実行時の読み込み |
| `src/SwitchBot.Meter.ProviderLogic` | ORiN3 に依存しないプロバイダーのロジック |
| `src/UzukiLab.ORiN3.Provider.SwitchBot.Meter` | ORiN3 層（薄い層）、`.orin3providerconfig`、マニュアル、パッケージ定義 |
| `tests/` | xUnit のテスト |
| `tools/BleProbe` | BLE の受信を確認するコマンドラインツール |
| `tools/ProviderSmokeTest` | ローカルの ORiN3 Remote Engine 経由で実機を確認するツール |
| `docs/` | [構成とクラス図](docs/architecture.md) |

## ライセンス

MIT License（Copyright (c) 2026 Hirota Touma）です。[LICENSE](LICENSE) を参照してください。

パッケージに同梱している他社製のライブラリは、それぞれのライセンスに従います。特に、デンソーウェーブ製の
ORiN3.Provider.Core 関連ライブラリは MIT の対象外で、デンソーウェーブの使用許諾に従います。
詳しくは [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) を参照してください。
