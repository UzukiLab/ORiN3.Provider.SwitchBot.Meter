# 構成

このプロバイダーの構成を、レイヤーごとのクラス図で説明します。
図には主な型とメンバーだけを載せ、オプションのレコード、イベント引数のクラス、小さな補助クラスは省いています。

## 1. レイヤー構成

```mermaid
flowchart TB
    subgraph ORiN3["ORiN3 層（薄い層） — UzukiLab.ORiN3.Provider.SwitchBot.Meter"]
        O3[Root / Controllers / Variables / Events]
    end
    subgraph Logic["SwitchBot.Meter.ProviderLogic（ORiN3 に依存しない）"]
        L["BluetoothScanner / MeterChannel / オプション解析 / 結果コード"]
    end
    subgraph Core["SwitchBot.Core（ORiN3 にも OS にも依存しない）"]
        C["MeterRegistry / MeterScanCoordinator / アドバタイズの解析 / 露点などの計算"]
    end
    subgraph Ble["SwitchBot.Ble.*"]
        A[Abstractions: IBleAdvertisementSource]
        LD["Loader: 実行時に OS 別の実装を選んで読み込む"]
        W[Windows: WinRT]
        LX["Linux: BlueZ（D-Bus 経由）"]
    end
    ORICore[[ORiN3.Provider.Core 1.1.3<br/>DENSO WAVE]]

    O3 --> L --> C --> A
    L --> LD --> A
    LD -. 読み込み .-> W
    LD -. 読み込み .-> LX
    W --> A
    LX --> A
    O3 --> ORICore
```

- ORiN3.Provider.Core を参照しているのは ORiN3 層だけです。それより下の層は、ORiN3 なしでテストでき、他のアプリからも使えます。
- プロバイダーの DLL は、OS 別の実装を直接参照していません。`SwitchBot.Ble.Loader` が、同じフォルダーにある
  `SwitchBot.Ble.Windows.dll` か `SwitchBot.Ble.Linux.dll` を実行時に読み込みます。

## 2. ORiN3 層

```mermaid
classDiagram
    direction TB
    class RootObjectBase {
        <<ORiN3.Provider.Core>>
    }
    class ControllerBase {
        <<ORiN3.Provider.Core>>
    }
    class VariableBase~T~ {
        <<ORiN3.Provider.Core>>
    }
    class EventBase {
        <<ORiN3.Provider.Core>>
    }

    class SwitchBotMeterRootObject {
        ~Services ProviderServices
        ~CreateServices() ProviderServices
    }
    class ProviderServices {
        <<record>>
        +SourceProvider IBleSourceProvider
        +AdapterClaims AdapterClaims
        +ScannerSettings Func~BluetoothScannerSettings~
    }
    class BluetoothController {
        -BluetoothScanner _scanner
        -IDisposable _adapterClaim
        +Scanner BluetoothScanner
    }
    class ThermoHygrometerController {
        -MeterChannel _channel
        +Channel MeterChannel
    }
    class MeterVariableBase~T~ {
        <<abstract>>
        #Kind MeterValueKind
    }
    class BluetoothVariableBase {
        <<abstract>>
        #Read(BluetoothScanner) object[]
    }
    class NotificationEventBase~TSource~ {
        <<abstract>>
    }

    RootObjectBase <|-- SwitchBotMeterRootObject
    ControllerBase <|-- BluetoothController
    ControllerBase <|-- ThermoHygrometerController
    VariableBase~T~ <|-- MeterVariableBase~T~
    VariableBase~T~ <|-- BluetoothVariableBase
    EventBase <|-- NotificationEventBase~TSource~

    MeterVariableBase~T~ <|-- TemperatureVariable
    MeterVariableBase~T~ <|-- HumidityVariable
    MeterVariableBase~T~ <|-- DewPointVariable
    MeterVariableBase~T~ <|-- SaturationDeficitVariable
    MeterVariableBase~T~ <|-- AbsoluteHumidityVariable
    MeterVariableBase~T~ <|-- RssiVariable
    MeterVariableBase~T~ <|-- LastReceivedVariable
    MeterVariableBase~T~ <|-- IsAliveVariable
    MeterVariableBase~T~ <|-- BatteryVariable
    MeterVariableBase~T~ <|-- ModelVariable
    MeterVariableBase~T~ <|-- SnapshotVariable
    BluetoothVariableBase <|-- DiscoveredDevicesVariable
    BluetoothVariableBase <|-- DeviceStatusesVariable
    NotificationEventBase~TSource~ <|-- MeasurementReceivedEvent
    NotificationEventBase~TSource~ <|-- AliveChangedEvent
    NotificationEventBase~TSource~ <|-- UnknownDeviceDetectedEvent

    SwitchBotMeterRootObject --> ProviderServices : 1回だけ生成
    SwitchBotMeterRootObject ..> BluetoothController : 生成し fromParent で ProviderServices を渡す
    BluetoothController ..> ProviderServices : 使用
    BluetoothController ..> ThermoHygrometerController : 親
    BluetoothController --> BluetoothScanner
    ThermoHygrometerController --> MeterChannel
    MeterVariableBase~T~ --> MeterChannel : 値を読む
    BluetoothVariableBase --> BluetoothScanner : 値を読む
    MeasurementReceivedEvent --> MeterChannel : 購読
    AliveChangedEvent --> MeterChannel : 購読
    UnknownDeviceDetectedEvent --> BluetoothScanner : 購読
```

- 各クラスは、ORiN3 からの呼び出しを `BluetoothScanner` / `MeterChannel` に渡すだけです。
  `MeterProviderException` は ORiN3 の結果コードに変換します（`ProviderErrors`）。
- ORiN3.Provider.Core は O3 オブジェクトを引数なしのコンストラクタで生成するため、コンストラクタで依存を渡すことはできません。
  代わりに、ルートが `ProviderServices`（BLE 受信部品、アダプター管理、スキャン設定）を1回だけ作り、
  ORiN3 の `fromParent` で `BluetoothController` に渡します。`BluetoothController` も同じ仕組みで、
  自分の `BluetoothScanner` を子に渡します。プロバイダーには、書き換え可能な static の状態はありません。
- テストでは、ルートを継承して `CreateServices()` を上書きし、偽の BLE 受信部品を使います。

## 3. ロジックとコア

```mermaid
classDiagram
    direction TB
    class BluetoothScanner {
        -MeterRegistry _registry
        -IBleSourceProvider _sources
        -MeterScanCoordinator _coordinator
        -Dictionary~MacAddress, MeterChannel~ _channels
        +ConnectAsync()
        +DisconnectAsync()
        +AddMeter(ThermoHygrometerControllerOptions) MeterChannel
        +RemoveMeter(MeterChannel)
        +GetDiscoveredDevices() object[]
        +GetDeviceStatuses() object[]
        +ComputeStatus(int) int
        +UnknownDeviceDetected event
    }
    class MeterChannel {
        +Connect()
        +Disconnect()
        +GetValue(MeterValueKind) object
        +ComputeStatus(int) int
        +MeasurementReceived event
        +AliveChanged event
    }
    class IBleSourceProvider {
        <<interface>>
        +Create(BleSourceOptions) IBleAdvertisementSource
    }
    class LoaderBleSourceProvider
    class AdapterClaims {
        +Claim(adapterName) IDisposable
    }
    class MeterValues {
        <<static>>
    }
    class Notifications {
        <<static>>
    }

    class MeterScanCoordinator {
        -IBleAdvertisementSource _source
        -MeterRegistry _registry
        -ActiveScanScheduler _scheduler
    }
    class MeterRegistry {
        +Register(MacAddress, staleTimeoutSec)
        +Unregister(MacAddress) bool
        +Process(BleAdvertisement)
        +Tick()
        +Received event
        +AliveChanged event
        +DiscoveryChanged event
        +ActiveScanRequested event
    }
    class ActiveScanScheduler {
        +Request()
        +Evaluate() BleScanMode
    }
    class MeterAdvertisementParser {
        <<static>>
    }
    class Psychrometrics {
        <<static>>
        +Compute(temperatureC, relativeHumidity) DerivedValues
    }
    class MeterSnapshot {
        <<record>>
    }
    class DerivedValues {
        <<record struct>>
    }

    IBleSourceProvider <|.. LoaderBleSourceProvider
    BluetoothScanner --> IBleSourceProvider
    BluetoothScanner --> MeterRegistry
    BluetoothScanner --> MeterScanCoordinator
    BluetoothScanner "1" o-- "*" MeterChannel
    MeterChannel --> BluetoothScanner
    MeterChannel ..> MeterValues : 単位を変換
    BluetoothScanner ..> Notifications : 通知の辞書を作る
    MeterScanCoordinator --> MeterRegistry : アドバタイズを渡す
    MeterScanCoordinator --> ActiveScanScheduler
    MeterRegistry ..> MeterAdvertisementParser
    MeterRegistry ..> Psychrometrics
    MeterRegistry ..> MeterSnapshot : 生成
    Psychrometrics ..> DerivedValues : 生成
```

アドバタイズ1件を受信してから値になるまでの流れ:

1. OS 別の実装が `IBleAdvertisementSource.AdvertisementReceived` を発生させる。
2. `MeterScanCoordinator` が、それを `MeterRegistry.Process` に渡す。
3. `MeterRegistry` が `MeterAdvertisementParser` で解析し、`Psychrometrics` で露点・飽差・絶対湿度を計算して、
   `Received` / `AliveChanged` / `DiscoveryChanged` を発生させる。
4. `BluetoothScanner` が、該当する `MeterChannel` にイベントを渡す。登録されていない機器は `UnknownDeviceDetected` になる。
5. `MeterChannel` が単位を変換し（`MeterValues`）、自分のイベントを発生させる。ORiN3 の Variable は、ここから値を読む。

`MeterRegistry.Tick()` は定期的に動き、受信が途絶えた温湿度計を検出します（オプション「Stale Timeout Seconds」）。
`ActiveScanScheduler` は、電池残量と機種を読むために短いアクティブスキャンへ切り替えるタイミングを決めます（Windows）。

## 4. BLE 層

```mermaid
classDiagram
    direction TB
    class IBleAdvertisementSource {
        <<interface>>
        +BackendName string
        +CurrentMode BleScanMode
        +AdapterState BleAdapterState
        +StartAsync(BleScanMode)
        +SetModeAsync(BleScanMode)
        +StopAsync()
        +AdvertisementReceived event
        +AdapterStateChanged event
    }
    class IBleAdvertisementSourceFactory {
        <<interface>>
        +Create(BleSourceOptions) IBleAdvertisementSource
    }
    class SupervisedBleSource {
        <<abstract>>
        #RunSessionAsync(mode, IBleSessionSink, ct)*
    }
    class IBleSessionSink {
        <<interface>>
        +ReportScanning()
        +Publish(BleAdvertisement)
    }
    class RetryBackoff
    class BleAdvertisement

    class WinRtBleSource {

        -IWinBleRuntime _runtime

    }
    class IWinBleRuntime {
        <<interface>>
    }
    class IAdvertisementWatcher {
        <<interface>>
    }
    class WinRtReportMapper {
        <<static>>
    }

    class BlueZBleSource {

        -Func~IBlueZBus~ _busFactory

    }
    class IBlueZBus {
        <<interface>>
    }
    class BlueZDeviceTracker

    class BleBackendLoader {
        <<static>>
        +SelectBackend(PlatformInfo) BleBackendDescriptor
        +LoadFactory() IBleAdvertisementSourceFactory
        +Create(BleSourceOptions) IBleAdvertisementSource
    }

    IBleAdvertisementSource <|.. SupervisedBleSource
    SupervisedBleSource <|-- WinRtBleSource
    SupervisedBleSource <|-- BlueZBleSource
    SupervisedBleSource ..> IBleSessionSink : セッションに渡す
    SupervisedBleSource --> RetryBackoff : エラー後に再起動
    IBleSessionSink ..> BleAdvertisement

    WinRtBleSource --> IWinBleRuntime
    IWinBleRuntime ..> IAdvertisementWatcher : 生成
    WinRtBleSource ..> WinRtReportMapper

    BlueZBleSource --> IBlueZBus
    BlueZBleSource --> BlueZDeviceTracker

    IBleAdvertisementSourceFactory <|.. WindowsBleSourceFactory
    IBleAdvertisementSourceFactory <|.. LinuxBleSourceFactory
    BleBackendLoader ..> IBleAdvertisementSourceFactory : リフレクションで読み込み
```

- `SupervisedBleSource` は共通の制御ループを持ちます。開始、アダプターの待機、エラー後の段階的な再起動、
  パッシブスキャンとアクティブスキャンの切り替えです。OS 別の実装は、スキャン1回分の処理（`RunSessionAsync`）だけを実装します。
- `IWinBleRuntime` / `IAdvertisementWatcher`（Windows）と `IBlueZBus`（Linux）は OS の API を包んだもので、
  Bluetooth のない環境でも OS 別の実装をテストできるようにしています。
- 2つのファクトリーは、コード上はどちらも `BleSourceFactory` という名前で、それぞれの DLL に入っています。
  図では区別のため `WindowsBleSourceFactory` / `LinuxBleSourceFactory` と書いています。
