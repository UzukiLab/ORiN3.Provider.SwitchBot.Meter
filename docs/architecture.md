# Architecture / 構成

This page shows how the provider is put together, with class diagrams for each layer.
Only the main types and members are drawn. Option records, event-args classes and small helpers are left out.

## 1. Layers / レイヤー

```mermaid
flowchart TB
    subgraph ORiN3["ORiN3 layer (thin)  — Azemichi.ORiN3.Provider.SwitchBot.Meter"]
        O3[Root / Controllers / Variables / Events]
    end
    subgraph Logic["SwitchBot.Meter.ProviderLogic  (no ORiN3 dependency)"]
        L[BluetoothScanner / MeterChannel / option parsing / result codes]
    end
    subgraph Core["SwitchBot.Core  (no ORiN3, no OS dependency)"]
        C[MeterRegistry / MeterScanCoordinator / parser / psychrometrics]
    end
    subgraph Ble["SwitchBot.Ble.*"]
        A[Abstractions: IBleAdvertisementSource]
        LD[Loader: picks the backend at run time]
        W[Windows: WinRT]
        LX[Linux: BlueZ over D-Bus]
    end
    ORICore[[ORiN3.Provider.Core 1.1.3<br/>DENSO WAVE]]

    O3 --> L --> C --> A
    L --> LD --> A
    LD -. loads .-> W
    LD -. loads .-> LX
    W --> A
    LX --> A
    O3 --> ORICore
```

- Only the ORiN3 layer references ORiN3.Provider.Core. Everything below it can be tested and reused without ORiN3.
- The provider DLL does not reference the OS backends. `SwitchBot.Ble.Loader` loads `SwitchBot.Ble.Windows.dll`
  or `SwitchBot.Ble.Linux.dll`, which sit next to it, at run time.

## 2. ORiN3 layer / ORiN3 レイヤー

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

    SwitchBotMeterRootObject --> ProviderServices : creates once
    SwitchBotMeterRootObject ..> BluetoothController : creates, passes ProviderServices as fromParent
    BluetoothController ..> ProviderServices : uses
    BluetoothController ..> ThermoHygrometerController : parent of
    BluetoothController --> BluetoothScanner
    ThermoHygrometerController --> MeterChannel
    MeterVariableBase~T~ --> MeterChannel : reads
    BluetoothVariableBase --> BluetoothScanner : reads
    MeasurementReceivedEvent --> MeterChannel : subscribes
    AliveChangedEvent --> MeterChannel : subscribes
    UnknownDeviceDetectedEvent --> BluetoothScanner : subscribes
```

- Each class only forwards ORiN3 calls to `BluetoothScanner` / `MeterChannel` and turns `MeterProviderException`
  into ORiN3 result codes (`ProviderErrors`).
- ORiN3.Provider.Core creates the O3 objects with their parameterless constructors, so constructor injection is not
  available. Instead the root creates `ProviderServices` (BLE backend, adapter claims, scanner settings) once and
  passes it to `BluetoothController` through ORiN3's `fromParent`; `BluetoothController` passes its
  `BluetoothScanner` to its children the same way. The provider has no writable static state.
- Tests derive from the root and override `CreateServices()` to use a fake BLE backend.

## 3. Provider logic and core / ロジックとコア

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
    MeterChannel ..> MeterValues : converts units
    BluetoothScanner ..> Notifications : builds dictionaries
    MeterScanCoordinator --> MeterRegistry : feeds advertisements
    MeterScanCoordinator --> ActiveScanScheduler
    MeterRegistry ..> MeterAdvertisementParser
    MeterRegistry ..> Psychrometrics
    MeterRegistry ..> MeterSnapshot : produces
    Psychrometrics ..> DerivedValues : produces
```

How one advertisement flows:

1. The OS backend raises `IBleAdvertisementSource.AdvertisementReceived`.
2. `MeterScanCoordinator` passes it to `MeterRegistry.Process`.
3. `MeterRegistry` parses it with `MeterAdvertisementParser`, computes dew point, saturation deficit and absolute
   humidity with `Psychrometrics`, and raises `Received` / `AliveChanged` / `DiscoveryChanged`.
4. `BluetoothScanner` sends the event to the matching `MeterChannel`. Unknown devices go to `UnknownDeviceDetected`.
5. `MeterChannel` converts units (`MeterValues`) and raises its events. The ORiN3 Variables read from it.

`MeterRegistry.Tick()` runs periodically and detects lost meters (Stale Timeout Seconds).
`ActiveScanScheduler` decides when to switch to a short active scan to read battery and model (Windows).

## 4. BLE layer / BLE レイヤー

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
    SupervisedBleSource ..> IBleSessionSink : gives to session
    SupervisedBleSource --> RetryBackoff : restarts after errors
    IBleSessionSink ..> BleAdvertisement

    WinRtBleSource --> IWinBleRuntime
    IWinBleRuntime ..> IAdvertisementWatcher : creates
    WinRtBleSource ..> WinRtReportMapper

    BlueZBleSource --> IBlueZBus
    BlueZBleSource --> BlueZDeviceTracker

    IBleAdvertisementSourceFactory <|.. WindowsBleSourceFactory
    IBleAdvertisementSourceFactory <|.. LinuxBleSourceFactory
    BleBackendLoader ..> IBleAdvertisementSourceFactory : loads by reflection
```

- `SupervisedBleSource` owns the common loop: start, wait for the adapter, restart with backoff after an error, and
  switch between passive and active scans. Each OS backend only implements one scan session (`RunSessionAsync`).
- `IWinBleRuntime` / `IAdvertisementWatcher` (Windows) and `IBlueZBus` (Linux) wrap the OS APIs, so that the
  backends can be tested without Bluetooth hardware.
- Both factories are named `BleSourceFactory` in the code, one in each backend assembly. They are drawn here as
  `WindowsBleSourceFactory` / `LinuxBleSourceFactory`.
