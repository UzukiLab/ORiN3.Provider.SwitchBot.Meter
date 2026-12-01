# Generates the minimal HTML manual (no Sphinx) in the same layout as the official providers:
#   _Doc/Manual/Provider/ja/index.html, ja/_src/Chapter-N/*.html, and en/ (same content for now).
# Run: python3 build_manual.py   (in the project folder). The generated HTML is committed.
import html
import os
import shutil

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "_Doc")
JA = os.path.join(ROOT, "Manual", "Provider", "ja")
EN = os.path.join(ROOT, "Manual", "Provider", "en")

PROVIDER_ID = "EF3AD9B9-B20B-4FB1-B852-CCA74557F2A0"
VERSION = "1.0.0-beta.1"
OPTION_VERSION = "1.0.0"  # "@Version"
NS = "Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object"
ASM = "Azemichi.ORiN3.Provider.SwitchBot.Meter"

PAGES = [
    ("_src/Chapter-1/1_Introduction.html", "1. はじめに"),
    ("_src/Chapter-3/3_ClassReference.html", "3. クラスリファレンス"),
    ("_src/Chapter-4/4_ErrorCode.html", "4. エラーコード"),
    ("_src/Chapter-5/5_Appendix.html", "5. 付録"),
]

CSS = """
body{font-family:'Segoe UI','Hiragino Sans','Noto Sans JP',Meiryo,sans-serif;margin:0;color:#222;line-height:1.6}
nav{position:fixed;top:0;left:0;bottom:0;width:240px;background:#2c3e50;color:#fff;padding:16px;overflow:auto}
nav a{color:#cfe3f7;text-decoration:none;display:block;margin:6px 0}
nav .title{font-weight:bold;color:#fff;margin-bottom:12px}
main{margin-left:272px;padding:24px 32px;max-width:1000px}
table{border-collapse:collapse;margin:8px 0 16px}
th,td{border:1px solid #bbb;padding:4px 8px;vertical-align:top}
th{background:#eef2f6}
code,pre{background:#f4f4f4;font-family:Consolas,monospace}
pre{padding:8px;overflow:auto}
h2{border-bottom:2px solid #2c3e50;padding-bottom:4px;margin-top:32px}
.note{background:#fff8e1;border-left:4px solid #f0b400;padding:8px 12px}
"""


def t(name):
    return f"{NS}.{name}, {ASM}"


def table(header, rows):
    out = ["<table><tr>" + "".join(f"<th>{html.escape(h)}</th>" for h in header) + "</tr>"]
    for r in rows:
        out.append("<tr>" + "".join(f"<td>{c}</td>" for c in r) + "</tr>")
    out.append("</table>")
    return "\n".join(out)


def c(s):
    return f"<code>{html.escape(s)}</code>"


def page(rel, title, body):
    depth = rel.count("/")
    up = "../" * depth
    nav = "".join(f'<a href="{up}{p}">{html.escape(n)}</a>' for p, n in PAGES)
    return f"""<!DOCTYPE html>
<html lang="ja" data-content_root="{up}">
<head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>{html.escape(title)} — SwitchBot Meter Provider {VERSION}</title><style>{CSS}</style></head>
<body><nav><div class="title"><a href="{up}index.html" style="color:#fff">SwitchBot Meter Provider</a><br><small>{VERSION}</small></div>{nav}</nav>
<main><h1>{html.escape(title)}</h1>
{body}
</main></body></html>
"""


def write(base, rel, title, body):
    path = os.path.join(base, rel)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(page(rel, title, body))


INDEX = f"""
<p>SwitchBot温湿度計（Meterシリーズ）の Bluetooth Low Energy のアドバタイズを PC の Bluetooth で直接受信し、
温度・湿度と、露点・飽差・絶対湿度などの計算値を ORiN3 の Variable / Event として提供するプロバイダーです。</p>
<ul>{"".join(f'<li><a href="{p}">{html.escape(n)}</a></li>' for p, n in PAGES)}</ul>
<p>プロバイダーID: {c(PROVIDER_ID)}　／　バージョン: {VERSION}</p>
<p class="note">本プロバイダーは個人プロジェクト「畦道（Azemichi）」による<strong>サードパーティ製</strong>のプロバイダーです。SwitchBot社、ORiN協議会、デンソーウェーブとは関係ありません。</p>
"""

CH1 = f"""
<h2>1.1 概要</h2>
<p>本プロバイダーは<strong>データ収集</strong>だけを行います。しきい値による警報、履歴の保存・集計、グラフ表示などは上位アプリで行ってください。</p>
<h2>1.2 全体構成</h2>
<pre>Root（SwitchBot Meter Provider）
 └─ BluetoothController（Bluetooth受信機。PCのBluetoothアダプター1つ）
     ├─ DiscoveredDevicesVariable / DeviceStatusesVariable
     ├─ UnknownDeviceDetectedEvent
     └─ ThermoHygrometerController（温湿度計1台。"MAC Address" で指定）
         ├─ TemperatureVariable / HumidityVariable / DewPointVariable / SaturationDeficitVariable / AbsoluteHumidityVariable
         ├─ RssiVariable / LastReceivedVariable / IsAliveVariable / BatteryVariable / ModelVariable / SnapshotVariable
         └─ MeasurementReceivedEvent / AliveChangedEvent</pre>
<h2>1.3 動作環境</h2>
{table(["項目", "内容"], [
    ["OS", "Windows 10（1809以降）/ 11、Linux（Ubuntu、Raspberry Pi OS Arm64 など。BlueZ が必要）"],
    ["ランタイム", "ORiN3 Runtime（.NET 8）"],
    ["Bluetooth", "Bluetooth Low Energy に対応したアダプター"],
])}
<h2>1.4 対応機種</h2>
{table(["機種", "機種バイト", "対応"], [
    ["Meter（温湿度計）", "T", "対応（実機確認済み）"],
    ["Indoor/Outdoor Thermo-Hygrometer（防水温湿度計）", "w", "対応（実機確認済み）"],
    ["Meter Plus（温湿度計プラス）", "i", "対応予定（同じ形式。実機未確認）"],
    ["Meter Pro（温湿度計Pro）", "4", "対応予定（実機未確認）"],
    ["Meter Pro CO2（CO2センサー）", "5", "温湿度のみ対応予定（実機未確認）"],
])}
<p>ハブ類（Hub 2 / Hub 3 / Hub Mini Matter）は対象外です。</p>
<h2>1.5 使い方の流れ</h2>
<ol>
<li>Root の CreateControllerAsync で BluetoothController を作り、ConnectAsync でスキャンを開始します。</li>
<li>DiscoveredDevicesVariable で近くの温湿度計の MAC アドレス・機種・電波強度を確認します。</li>
<li>BluetoothController の CreateControllerAsync で、MAC アドレスを指定して ThermoHygrometerController を作り、ConnectAsync します。</li>
<li>Variable を作って値を読みます（または Event を作って Subscribe します）。</li>
</ol>
<pre>var bt = await root.CreateControllerAsync("Bluetooth", "{t('Controller.BluetoothController')}", "{{\\"@Version\\":\\"{OPTION_VERSION}\\"}}");
await bt.ConnectAsync();
var meter = await bt.CreateControllerAsync("Room", "{t('Controller.ThermoHygrometerController')}",
    "{{\\"@Version\\":\\"{OPTION_VERSION}\\",\\"MAC Address\\":\\"C1:23:45:67:89:AB\\"}}");
await meter.ConnectAsync();
var temp = await meter.CreateVariableAsync&lt;double?&gt;("Temperature", "{t('Variable.TemperatureVariable')}", "{{\\"@Version\\":\\"{OPTION_VERSION}\\"}}");
double? value = await temp.GetValueAsync();   // 途絶中・未受信は null</pre>
<p class="note">"@Version" には "{OPTION_VERSION}" を指定します（ORiN3 の option の版。プロバイダーのバージョン {VERSION} とは別です。ORiN3.Provider.Core 1.1.3 は、メジャーが一致し、マイナーがプロバイダーのバージョン以下なら受け付けます）。option のキーと列挙値は大文字小文字を区別します。</p>
"""

OPT_BT = table(["Key", "型", "必須", "説明", "値範囲", "デフォルト値"], [
    [c("@Version"), "string", "✓", "option の版（\"1.0.0\" を指定）", "", ""],
    [c("Active Scan Interval Seconds"), "number", "", "電池残量と機種を読むための短時間アクティブスキャンの間隔（秒）。<strong>Windowsのみ有効</strong>（Linux は常時アクティブスキャン）。0 で定期スキャンなし", "0〜86400", "3600"],
    [c("Active Scan Duration Seconds"), "number", "", "1回のアクティブスキャンの長さ（秒）。Windowsのみ有効。Active Scan Interval Seconds（0 以外）より短いこと", "1〜3600", "30"],
    [c("Adapter Name"), "string", "", "Linux で使うアダプター名（例 hci0）。空なら最初のアダプター。Windows では無視", "", '""'],
])
OPT_TH = table(["Key", "型", "必須", "説明", "値範囲", "デフォルト値"], [
    [c("@Version"), "string", "✓", "option の版（\"1.0.0\" を指定）", "", ""],
    [c("MAC Address"), "string", "✓", '温湿度計の MAC アドレス。書式は<a href="../Chapter-5/5_Appendix.html#mac">付録 5.1</a>', "", ""],
    [c("Stale Timeout Seconds"), "number", "", "この秒数受信がなければ「途絶」とし、値を null にする", "10〜86400", "300"],
    [c("Temperature Unit"), "string", "", "Temperature・DewPoint の単位。Celsius / Fahrenheit（大文字小文字を区別）。配下の Variable と Event に効く", "Celsius, Fahrenheit", "Celsius"],
    [c("Saturation Deficit Unit"), "string", "", "SaturationDeficit の単位。g/m3（飽差）/ kPa（VPD）", "g/m3, kPa", "g/m3"],
])
STATUS_BT = table(["ビット", "意味", "説明"], [
    ["0", "生存フラグ", "常に on"],
    ["1", "スキャン中フラグ", "Connect 済みで、アダプターが使える状態"],
    ["16", "アダプター異常フラグ", "Connect 済みだが、アダプターが見つからない・電源オフ・権限なし（自動で再試行中）"],
    ["その他", "未使用", ""],
])
STATUS_TH = table(["ビット", "意味", "説明"], [
    ["0", "生存フラグ", "常に on"],
    ["1", "受信中フラグ", "Connect 済み"],
    ["16", "生存中フラグ", "Stale Timeout Seconds 以内に受信あり（IsAliveVariable と同じ。Connect の有無とは独立）"],
    ["その他", "未使用", ""],
])
VARS = table(["クラス", "orin3ObjectType / C# の型", "単位・内容", "途絶中・未受信"], [
    ["TemperatureVariable", "NullableDouble / double?", "温度（Temperature Unit）", "null"],
    ["HumidityVariable", "NullableDouble / double?", "相対湿度 %", "null"],
    ["DewPointVariable", "NullableDouble / double?", "露点（Temperature Unit）", "null"],
    ["SaturationDeficitVariable", "NullableDouble / double?", "飽差（Saturation Deficit Unit: g/m3 または kPa）", "null"],
    ["AbsoluteHumidityVariable", "NullableDouble / double?", "絶対湿度 g/m3", "null"],
    ["RssiVariable", "NullableInt32 / int?", "最後に受信したアドバタイズの RSSI（dBm）", "null"],
    ["LastReceivedVariable", "NullableDateTime / DateTime?", "最後に温湿度を受信した日時（UTC）", "最後の受信日時（未受信は null）"],
    ["IsAliveVariable", "Bool / bool", "Stale Timeout Seconds 以内に受信していれば true", "false"],
    ["BatteryVariable", "NullableInt32 / int?", "電池残量 %（アクティブスキャンで取得。読んでもスキャンは起きない）", "null（受信再開後も次の取得まで null）"],
    ["ModelVariable", "String / string", "Meter / IndoorOutdoorThermoHygrometer / MeterPlus / MeterPro / MeterProCO2 / Unknown", "null（受信再開後も次の取得まで null）"],
    ["SnapshotVariable", "Object / object（Dictionary）", "同一受信時点の値の組（下表）", "温湿度系は null"],
])
SNAP = table(["Key", "型", "説明"], [
    ["IsAlive", "bool", "生存中なら true"], ["Time", "DateTime?", "最後の受信日時（UTC）"],
    ["Temperature", "double?", "温度"], ["Humidity", "double?", "湿度"], ["DewPoint", "double?", "露点"],
    ["SaturationDeficit", "double?", "飽差"], ["Rssi", "int?", "RSSI"], ["Battery", "int?", "電池残量"],
    ["BatteryTime", "DateTime?", "電池・機種を取得した日時（UTC）"], ["Model", "string?", "機種名"],
])
LIST_VARS = table(["クラス", "型", "中身"], [
    ["DiscoveredDevicesVariable", "Object / object（object[]）", "ThermoHygrometerController が作られていない SwitchBot 温湿度計の配列。各要素は Dictionary { MacAddress: string, Model: string?, Rssi: int?, LastReceived: DateTime }。1時間受信が無い機器は一覧から消える"],
    ["DeviceStatusesVariable", "Object / object（object[]）", "登録済み（ThermoHygrometerController あり）全台の配列。各要素は Dictionary { MacAddress: string, IsAlive: bool, LastReceived: DateTime?, Rssi: int? }"],
])
EV_MR = table(["Key", "型", "null許容", "説明"], [
    ["Time", "DateTime", "", "受信日時（UTC）"], ["Temperature", "double", "", "温度（Temperature Unit）"],
    ["Humidity", "double", "", "湿度 %"], ["DewPoint", "double", "", "露点（Temperature Unit）"],
    ["SaturationDeficit", "double", "", "飽差（Saturation Deficit Unit）"], ["Rssi", "int", "✓", "RSSI（OS が値を返さなかったときは null）"],
])
EV_AC = table(["Key", "型", "null許容", "説明"], [
    ["Time", "DateTime", "", "状態が切り替わった日時（UTC）"], ["IsAlive", "bool", "", "true = 受信再開、false = 途絶"],
    ["LastReceived", "DateTime", "✓", "最後に受信した日時（UTC）"],
])
EV_UD = table(["Key", "型", "null許容", "説明"], [
    ["Time", "DateTime", "", "受信日時（UTC）"], ["MacAddress", "string", "", "MAC アドレス（AA:BB:CC:DD:EE:FF）"],
    ["Rssi", "int", "✓", "RSSI"], ["Model", "string", "✓", "機種名（未取得なら null）"],
])

CH3 = f"""
<h2>3.1 クラス一覧</h2>
{table(["種類", "クラス", "親", "型名（typeName）"], [
    ["Controller", "BluetoothController", "Root", c(t("Controller.BluetoothController"))],
    ["Controller", "ThermoHygrometerController", "BluetoothController", c(t("Controller.ThermoHygrometerController"))],
    ["Variable", "TemperatureVariable ほか 11 種", "ThermoHygrometerController", c(t("Variable.《クラス名》"))],
    ["Variable", "DiscoveredDevicesVariable, DeviceStatusesVariable", "BluetoothController", c(t("Variable.《クラス名》"))],
    ["Event", "MeasurementReceivedEvent, AliveChangedEvent", "ThermoHygrometerController", c(t("Event.《クラス名》"))],
    ["Event", "UnknownDeviceDetectedEvent", "BluetoothController", c(t("Event.《クラス名》"))],
])}
<p>Module・Job・File・Stream は使いません。コマンド（ExecuteAsync）はありません。</p>

<h2>3.2 RootObject</h2>
<p>CreateControllerAsync で BluetoothController を作ります。</p>

<h2 id="bt">3.3 BluetoothController</h2>
<p>PC の Bluetooth アダプター1つを表します。<strong>ConnectAsync = スキャン開始、DisconnectAsync = スキャン停止</strong>。OpenAsync / CloseAsync は同じ動作です。
受信したアドバタイズを MAC アドレスで ThermoHygrometerController に振り分けます。1つのアダプターに BluetoothController は1つだけ作れます。</p>
<p>スキャン方式: Windows は普段パッシブで、定期的に短時間アクティブ（電池残量・機種の取得用）。途絶から復帰した温湿度計を検知したときも短時間アクティブにします。Linux は常時アクティブです。</p>
<h3>生成オプション</h3>
{OPT_BT}
<h3>メソッド</h3>
{table(["メソッド", "説明"], [
    ["CreateControllerAsync", "ThermoHygrometerController を作る"],
    ["CreateVariableAsync", "DiscoveredDevicesVariable / DeviceStatusesVariable を作る"],
    ["CreateEventAsync", "UnknownDeviceDetectedEvent を作る"],
    ["ConnectAsync / OpenAsync", "スキャンを開始する。接続済みならエラー（0x10000A08）。アダプターが使えなければ 0x10100200、開始に失敗したら 0x10100201"],
    ["DisconnectAsync / CloseAsync", "スキャンを停止する。配下の温湿度計はすべて即座に途絶（IsAlive=false）になる"],
    ["GetStatusAsync", "下表のビットフラグ"],
])}
{STATUS_BT}

<h2 id="th">3.4 ThermoHygrometerController</h2>
<p>温湿度計1台を表します。BluetoothController の CreateControllerAsync で作ります。<strong>ConnectAsync = この温湿度計の受信（値の読み取りと Event の通知）を開始、DisconnectAsync = 停止</strong>。
親がスキャン停止中でも Connect でき、親がスキャンを始めた時点から値が入ります。同じ MAC アドレスの温湿度計は1つの BluetoothController の下に1つだけ作れます。</p>
<h3>生成オプション</h3>
{OPT_TH}
<h3>メソッド</h3>
{table(["メソッド", "説明"], [
    ["CreateVariableAsync", "下記 3.5 の Variable を作る"],
    ["CreateEventAsync", "MeasurementReceivedEvent / AliveChangedEvent を作る"],
    ["ConnectAsync / OpenAsync", "受信を開始する。接続済みならエラー（0x10000A08）"],
    ["DisconnectAsync / CloseAsync", "受信を停止する。以後の Variable の読み取りは 0x10000A03"],
    ["GetStatusAsync", "下表のビットフラグ"],
])}
{STATUS_TH}

<h2 id="var">3.5 Variable（ThermoHygrometerController 配下）</h2>
<p>値の種類ごとに1クラスです。生成オプションは {c("@Version")} のみ。すべて読み取り専用（SetValueAsync は 0x10000206）。
ThermoHygrometerController が Connect されていないときの GetValueAsync は 0x10000A03 です。値は通信せず、最後に受信した値を返します。</p>
{VARS}
<h3>SnapshotVariable の中身</h3>
{SNAP}
<p>温湿度系は最後の1回の受信から計算した同じ時点の組です。電池・機種は取得時点が違うため BatteryTime を別に持ちます。</p>

<h2 id="btvar">3.6 Variable（BluetoothController 配下）</h2>
{LIST_VARS}

<h2 id="event">3.7 Event</h2>
<p>生成オプションは {c("@Version")} のみ。Subscribe / Unsubscribe の使い方は ORiN3 プロバイダー共通仕様マニュアルを参照してください。通知の Dictionary のキーは空白なしの Pascal ケースです。日時は UTC です。</p>
<h3>MeasurementReceivedEvent（ThermoHygrometerController 配下）</h3>
<p>Connect 中、温湿度を含むアドバタイズを受信するたびに通知します（スキャン応答だけの受信では通知しません）。電池・機種は含みません。</p>
<p class="note">Windows では OS がスキャンを間欠的に行うため、通知間隔は<strong>数秒〜1分程度</strong>になります（実測で最大64秒）。Linux ではおよそ2秒に1回です。</p>
{EV_MR}
<h3>AliveChangedEvent（ThermoHygrometerController 配下）</h3>
<p>Connect 中、IsAlive が切り替わった瞬間（受信中→途絶、途絶→受信中）に1回だけ通知します。BluetoothController の Disconnect でも途絶として通知します。</p>
{EV_AC}
<h3>UnknownDeviceDetectedEvent（BluetoothController 配下）</h3>
<p>ThermoHygrometerController が無い SwitchBot 温湿度計を初めて受信したときに、機器ごとに1回だけ通知します。一覧は DiscoveredDevicesVariable で読めます。</p>
{EV_UD}
"""

CH4 = table(["ResultCode", "内容", "備考"], [
    [c("0x10100200"), "Bluetooth アダプターが使えない（存在しない／電源オフ／権限なし）", "BluetoothController の ConnectAsync。メッセージに OS からの理由が入る"],
    [c("0x10100201"), "スキャンの開始に失敗した", "BluetoothController の ConnectAsync。対応外 OS、OS 別 DLL が無い、WinRT / BlueZ のエラー"],
    [c("0x10100202"), "同じアダプターの BluetoothController がすでにある", "BluetoothController の生成（Windows ではアダプター名にかかわらず2つ目）"],
    [c("0x10100300"), "MAC Address の形式が不正", "ThermoHygrometerController の生成"],
    [c("0x10100301"), "同じ MAC アドレスの ThermoHygrometerController がすでにある", "ThermoHygrometerController の生成"],
]) + "<p>このほか、ORiN3 共通の ResultCode を使います。主なもの:</p>" + table(["ResultCode", "名前", "発生する場面"], [
    [c("0x10000600"), "JsonElementNotFound", "必須の option（MAC Address）が無い"],
    [c("0x10000601"), "JsonInvalidValue", "option の型・列挙値が違う（例: \"Temperature Unit\":\"celsius\"）"],
    [c("0x10000602"), "JsonInvalidValueRange", "option の値が範囲外"],
    [c("0x10000604"), "JsonUnknownValue", "知らない option キー（大文字小文字違いを含む）"],
    [c("0x10000605"), "JsonKeyDuplication", "同じキーを2回指定"],
    [c("0x10000701"), "UnmatchVersion", "@Version が合わない（メジャー不一致、またはマイナーがプロバイダーのバージョンより大きい）"],
    [c("0x10000A03"), "CommunicationNotConnected", "Connect していない ThermoHygrometerController の Variable を読んだ"],
    [c("0x10000A08"), "CommunicationAlreadyConnected", "接続済みのコントローラーに ConnectAsync した"],
    [c("0x10000206"), "NotASettableVariable", "Variable に SetValueAsync した"],
])

CH5 = f"""
<h2 id="mac">5.1 MAC アドレスの指定形式</h2>
<p>{c("MAC Address")} の値だけは表記ゆれを受け付けます（キー名と他の列挙値は大文字小文字を区別します）。前後の空白は無視します。</p>
{table(["形式", "例"], [
    ["コロン区切り", c("C1:23:45:67:89:AB")],
    ["ハイフン区切り", c("C1-23-45-67-89-AB")],
    ["区切りなし", c("C123456789AB")],
    ["小文字", c("c1:23:45:67:89:ab")],
])}
<p>区切り文字の混在（{c("C1:23-45:67:89:AB")}）や桁不足は 0x10100300 です。通知や一覧では常に大文字のコロン区切り（{c("C1:23:45:67:89:AB")}）で返します。
SwitchBot 温湿度計の MAC アドレスは SwitchBot アプリの機器情報、または DiscoveredDevicesVariable で確認できます。</p>

<h2>5.2 受信間隔と途絶判定</h2>
<ul>
<li>温湿度計は約2秒ごとにアドバタイズを送ります。Linux（BlueZ）ではほぼそのまま受信できます。</li>
<li><strong>Windows では受信間隔が数秒〜1分程度</strong>になります（OS がスキャンを間欠的に行うため。実測で最大64秒）。Stale Timeout Seconds の既定値（300秒）は、この間隔でも途絶と誤判定しない長さです。短くする場合は 120 秒以上を目安にしてください。</li>
<li>Stale Timeout Seconds の間に1回も受信できなければ「途絶」となり、温湿度系・RSSI・電池・機種は null になります（古い値を最新と誤認させないため）。LastReceived は最後の受信日時を返し続けます。</li>
<li>電池残量と機種はスキャン応答（アクティブスキャン）でしか取れません。Windows では起動直後と Active Scan Interval Seconds ごと、および途絶からの復帰時に短時間アクティブスキャンを行います。</li>
</ul>

<h2>5.3 Variable が null になる条件</h2>
{table(["状態", "温湿度系・RSSI", "電池・機種", "LastReceived", "IsAlive"], [
    ["ThermoHygrometerController が未接続", "読み取りエラー 0x10000A03", "同左", "同左", "同左"],
    ["接続済み・一度も受信していない", "null", "null", "null", "false"],
    ["受信中", "値", "アクティブスキャンで取得済みなら値", "値", "true"],
    ["途絶（Stale Timeout Seconds 経過、または BluetoothController の Disconnect）", "null", "null", "最後の受信日時", "false"],
    ["途絶から受信再開", "値", "次のアクティブスキャンまで null", "値", "true"],
])}

<h2>5.4 プロバイダーID</h2>
<p>{c(PROVIDER_ID)}</p>

<h2>5.5 OSS ライセンス</h2>
<p>同梱しているライブラリのライセンスは、プロバイダーのフォルダの {c("_License")} を参照してください。</p>

<h2>5.6 ORiN3 プロバイダー共通仕様マニュアル</h2>
<p><a href="../../../../Common/ja/index.html">ORiN3 プロバイダー共通仕様マニュアル</a>（ORiN3.Provider.Core に含まれ、パッケージに同梱）を参照してください。</p>
"""


def main():
    for base in (JA, EN):
        if os.path.isdir(base):
            shutil.rmtree(base)
    write(JA, "index.html", "SwitchBot Meter Provider", INDEX)
    write(JA, PAGES[0][0], PAGES[0][1], CH1)
    write(JA, PAGES[1][0], PAGES[1][1], CH3)
    write(JA, PAGES[2][0], PAGES[2][1], CH4)
    write(JA, PAGES[3][0], PAGES[3][1], CH5)
    # English manual: same (Japanese) content for now.
    shutil.copytree(JA, EN)
    appendix = os.path.join(EN, PAGES[3][0])
    with open(appendix, encoding="utf-8") as f:
        text = f.read()
    with open(appendix, "w", encoding="utf-8", newline="\n") as f:
        f.write(text.replace("../../../../Common/ja/index.html", "../../../../Common/en/index.html"))


if __name__ == "__main__":
    main()
