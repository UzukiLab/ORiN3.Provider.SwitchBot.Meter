# Azemichi.ORiN3.Provider.SwitchBot.Meter

> Third-party provider by the Azemichi (畦道) project. Not an official product of SwitchBot, the ORiN Consortium or DENSO WAVE, and not supported by them.
> This package replaces `ORiN3.Provider.SwitchBot.Meter` (renamed; the provider ID and class IDs are new, so both can be installed side by side).

ORiN3 provider that receives SwitchBot thermo-hygrometer (Meter series) BLE advertisements with the PC's Bluetooth
adapter and provides temperature, humidity, dew point, saturation deficit, absolute humidity, RSSI, battery and model
as ORiN3 Variables and Events.

- Supported OS: Windows 10 1809+ / 11 (WinRT), Linux (BlueZ, e.g. Ubuntu, Raspberry Pi OS Arm64)
- Supported devices: SwitchBot Meter ('T'), Indoor/Outdoor Thermo-Hygrometer ('w'); Meter Plus / Meter Pro / Meter Pro CO2 (planned, not verified)
- Provider ID: EF3AD9B9-B20B-4FB1-B852-CCA74557F2A0
- Manual: lib/net8.0/_Doc/Manual/Provider/ja/index.html (Japanese), en/index.html (English)

Object tree: Root → BluetoothController ("Adapter Name", ...) → ThermoHygrometerController ("MAC Address", ...) → Variables / Events.

## License

- This provider (source code and the assemblies `Azemichi.ORiN3.Provider.SwitchBot.Meter`, `SwitchBot.*`): MIT License, Copyright (c) 2026 Hirota Touma. See LICENSE.txt.
- Bundled third-party components keep their own licenses (lib/net8.0/_License). The ORiN3.Provider.Core related assemblies of DENSO WAVE INCORPORATED (`ORiN3.Provider.Core*`, `Design.ORiN3.Provider.Core*`, `Colda.*`, `Message.Colda.Logging`) are subject to DENSO WAVE's license agreement, not to the MIT License. The ORiN Consortium assemblies (`Design.ORiN3.Common`, `Design.ORiN3.Provider`, `Message.ORiN3.Provider`, `ORiN3.Provider.Config`) are MIT (ORiN Consortium).

本プロバイダー（Hirota Touma 作成のソースと DLL）は MIT License です。同梱の DENSO WAVE 製 ORiN3.Provider.Core 関連ライブラリは MIT の対象外で、DENSO WAVE の使用許諾に従います。

本パッケージは個人プロジェクト「畦道（Azemichi）」によるサードパーティ製のプロバイダーです（SwitchBot社、ORiN協議会、デンソーウェーブの公式製品ではなく、各社のサポート対象外です）。旧名 `ORiN3.Provider.SwitchBot.Meter` から改名しました（プロバイダーIDも新規）。
