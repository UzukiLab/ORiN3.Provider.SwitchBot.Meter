# Generates the provider manual (HTML) in the same layout and style as the official ORiN3 provider manuals
# (PATLITE WDR / MQTT Provider): Sphinx "Read the Docs" markup, one page per class, chapters
# はじめに / セットアップ / クラスリファレンス / エラーコード / 付録 / 改訂履歴.
#
# No Sphinx is needed: the pages are written directly, and the look comes from the stylesheet of the
# "ORiN3 Provider Common Specification" manual that ORiN3.Provider.Core installs next to this manual
# (_Doc/Manual/Common/<lang>/_static). The pages are still readable without it.
#
# Run: python3 build_manual.py   (in the project folder). The generated HTML is committed.
# The English manual (en/) is the same Japanese text for now.
import html
import os
import posixpath
import shutil

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "_Doc", "Manual", "Provider")
LANGS = ("ja", "en")

PROVIDER_NAME = "SwitchBot Meter Provider"
SHORT = "SwitchBot Meterプロバイダー"
PROVIDER_ID = "712BDE73-863E-4146-9542-364715B7909B"
VERSION = "1.0.0-beta.3"
OPTION_VERSION = "1.0.0"  # value of "@Version"
NS = "UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object"
ASM = "UzukiLab.ORiN3.Provider.SwitchBot.Meter"
COPYRIGHT = "2026, Hirota Touma"
MAC_EXAMPLE = "C1:23:45:67:89:AB"  # fictitious

RELEASES = [
    ("2026-11-28", "1.0.0-beta.1", "初版（ベータ版）"),
    ("2026-12-3", "1.0.0-beta.2", "・マニュアルを公式のプロバイダーマニュアルと同じ構成に変更<br>・日本語の説明の「広告」を「アドバタイズ」に変更（プロバイダーの説明文を含む）<br>・親子関係が正しくない場合の例外を、ORiN3 の ResultCode（0x10000904）付きの例外に統一<br>・MAC Address の形式誤りを、固有コード 0x10100300 から共通コード JsonInvalidValue（0x10000601）に変更"),
    ("2026-12-9", "1.0.0-beta.3", "・屋号を「Uzuki Lab」に変更し、パッケージ名・アセンブリ名・名前空間を UzukiLab.ORiN3.Provider.SwitchBot.Meter に変更<br>・プロバイダー ID を新しい値に変更（旧パッケージ Azemichi.ORiN3.Provider.SwitchBot.Meter とは別のプロバイダーとして扱われます）<br>・機能の変更はありません"),
]

# ---------------------------------------------------------------------------------------------------------------
# Small HTML helpers
# ---------------------------------------------------------------------------------------------------------------


def esc(s):
    return html.escape(s, quote=False)


def c(s):
    return f'<code class="docutils literal notranslate"><span class="pre">{esc(s)}</span></code>'


def type_name(kind, cls):
    return f"{NS}.{kind}.{cls}, {ASM}"


def cs_json(**pairs):
    """C# string literal of a JSON option, e.g. "{ \\"@Version\\": \\"1.0.0\\" }"."""
    items = [("@Version", OPTION_VERSION)] + [(k.replace("_", " "), v) for k, v in pairs.items()]
    body = ", ".join(f'\\"{k}\\": ' + (f'\\"{v}\\"' if isinstance(v, str) else str(v)) for k, v in items)
    return '"{ ' + body + ' }"'


class Page:
    def __init__(self, key, path, title, caption, build):
        self.key, self.path, self.title, self.caption, self.build = key, path, title, caption, build
        self.number = 0
        self.sections = []  # (anchor, numbered title) of h2, for the side bar and the table of contents
        self.html = ""


class Builder:
    """Collects one page's body. Headings are numbered like Sphinx: "3. ", "3.1. ", "3.1.1. "."""

    def __init__(self, page, pages):
        self.page, self.pages = page, pages
        self.out = []
        self.counters = [page.number, 0, 0]

    # links -----------------------------------------------------------------------------------------------------
    def url(self, key, anchor=None):
        target = self.pages[key].path
        r = "" if target == self.page.path else rel(self.page.path, target)
        return r + (f"#{anchor}" if anchor else "") or "#"

    def ref(self, key, text, anchor=None):
        return f'<a class="reference internal" href="{self.url(key, anchor)}"><span class="std std-ref">{esc(text)}</span></a>'

    def common_url(self, path="index.html"):
        return rel(self.page.path, "../../Common/ja/" + path)

    def common(self, text="ORiN3共通マニュアル", path="index.html"):
        return f'「<a class="external reference" href="{self.common_url(path)}">{esc(text)}</a>」'

    # blocks ----------------------------------------------------------------------------------------------------
    def h(self, level, anchor, title):
        if level == 2:
            self.counters[1] += 1
            self.counters[2] = 0
            number = f"{self.counters[0]}.{self.counters[1]}. "
            self.page.sections.append((anchor, number + title))
        else:
            self.counters[2] += 1
            number = f"{self.counters[0]}.{self.counters[1]}.{self.counters[2]}. "
        self.out.append(f'<span id="{anchor}"></span><h{level}><span class="section-number">{number}</span>{esc(title)}'
                        f'<a class="headerlink" href="#{anchor}" title="この見出しへのパーマリンク"></a></h{level}>')

    def p(self, text):
        self.out.append(f"<p>{text}</p>")

    def tag(self, text):
        self.out.append(f'<p class="template-tag">{esc(text)}</p>')

    def ul(self, items, simple=True):
        cls = ' class="simple"' if simple else ""
        self.out.append(f"<ul{cls}>" + "".join(f"<li><p>{i}</p></li>" for i in items) + "</ul>")

    def ol(self, items):
        self.out.append('<ol class="arabic simple">' + "".join(f"<li><p>{i}</p></li>" for i in items) + "</ol>")

    def table(self, header, rows):
        self.out.append(table_html(header, rows))

    def code(self, text, lang="cs"):
        self.out.append(f'<div class="highlight-{lang} notranslate"><div class="highlight"><pre><span></span>'
                        f"{esc(text.strip(chr(10)))}\n</pre></div></div>")

    def note(self, text, kind="note", title="注釈"):
        self.out.append(f'<div class="admonition {kind}"><p class="admonition-title">{title}</p><p>{text}</p></div>')

    def raw(self, text):
        self.out.append(text)

    # recurring fragments in the style of the official manuals ----------------------------------------------
    def supported(self, methods):
        """The "本クラスでサポートされるメソッドとプロパティ" block. methods: (name, description, anchor)."""
        rows = [[esc(n), d, self.ref(self.page.key, "リンク", a)] for n, d, a in methods]
        self.p("本クラスでサポートされるメソッドとプロパティは以下のとおりです。")
        self.out.append(
            "<ul><li><p><strong>メソッド</strong><br>プロバイダー独自の動作をするメソッドです。その他、ORiN3共通のメソッドに関しては"
            f"{self.common()}を参照してください。</p>" + table_html(["名称", "説明", "参照"], rows) + "</li>"
            f"<li><p><strong>プロパティ</strong><br>ORiN3共通のプロパティとなります。詳細は{self.common()}を参照してください。</p></li></ul>")

    def token_row(self):
        return ["token", "CancellationToken", "本メソッドをキャンセルするためのキャンセルトークンです。省略時は、空のキャンセルトークンとなります。"]


def table_html(header, rows):
    out = ['<table class="docutils align-default"><thead><tr class="row-odd">']
    out += [f'<th class="head"><p>{esc(h)}</p></th>' for h in header]
    out.append("</tr></thead><tbody>")
    for i, r in enumerate(rows):
        out.append(f'<tr class="row-{"even" if i % 2 == 0 else "odd"}">' + "".join(f"<td><p>{x}</p></td>" for x in r) + "</tr>")
    out.append("</tbody></table>")
    return "".join(out)


# ---------------------------------------------------------------------------------------------------------------
# Facts shared by several pages
# ---------------------------------------------------------------------------------------------------------------

# Variables under ThermoHygrometerController:
# (class, C# type, ORiN3 type, what it returns, unit/range text, value when lost or not yet received)
TH_VARIABLES = [
    ("TemperatureVariable", "double?", "NullableDouble", "温度", "ThermoHygrometerController の Temperature Unit の単位（既定は ℃）。0.1 刻み", "null"),
    ("HumidityVariable", "double?", "NullableDouble", "相対湿度", "%（1~100）。1 刻み", "null"),
    ("DewPointVariable", "double?", "NullableDouble", "露点", "Temperature Unit の単位。温度と湿度から計算した値", "null"),
    ("SaturationDeficitVariable", "double?", "NullableDouble", "飽差", "Saturation Deficit Unit の単位（g/m3 または kPa）。温度と湿度から計算した値", "null"),
    ("AbsoluteHumidityVariable", "double?", "NullableDouble", "絶対湿度", "g/m3。温度と湿度から計算した値", "null"),
    ("RssiVariable", "int?", "NullableInt32", "最後に受信したアドバタイズの受信信号強度（RSSI）", "dBm", "null"),
    ("LastReceivedVariable", "DateTime?", "NullableDateTime", "最後に温湿度を受信した日時", "UTC", "最後に受信した日時（一度も受信していない場合は null）"),
    ("IsAliveVariable", "bool", "Bool", "受信中かどうか", "Stale Timeout Seconds 以内に受信していれば true", "false"),
    ("BatteryVariable", "int?", "NullableInt32", "電池残量", "%（0~100）", "null（受信を再開しても、次に電池残量を取得するまで null）"),
    ("ModelVariable", "string", "String", "機種名", "Meter / IndoorOutdoorThermoHygrometer / MeterPlus / MeterPro / MeterProCO2 / Unknown", "null（受信を再開しても、次に機種を取得するまで null）"),
    ("SnapshotVariable", "object", "Object", "同じ受信時点の値の組", "Dictionary&lt;string, object?&gt;（下表）", "温湿度・計算値・RSSI・電池残量・機種は null"),
]
DERIVED = {"DewPointVariable", "SaturationDeficitVariable", "AbsoluteHumidityVariable"}
SCAN_RESPONSE = {"BatteryVariable", "ModelVariable"}

SNAPSHOT_KEYS = [
    ["IsAlive", "bool", "受信中なら true"],
    ["Time", "DateTime?", "最後に温湿度を受信した日時（UTC）"],
    ["Temperature", "double?", "温度（Temperature Unit）"],
    ["Humidity", "double?", "相対湿度（%）"],
    ["DewPoint", "double?", "露点（Temperature Unit）"],
    ["SaturationDeficit", "double?", "飽差（Saturation Deficit Unit）"],
    ["Rssi", "int?", "RSSI（dBm）"],
    ["Battery", "int?", "電池残量（%）"],
    ["BatteryTime", "DateTime?", "電池残量と機種を取得した日時（UTC）"],
    ["Model", "string?", "機種名"],
]

BT_OPTIONS = [
    [c("@Version"), "string", "✓", f"対象となるプロバイダーバージョンです。{c(OPTION_VERSION)} を指定します。", "", ""],
    [c("Active Scan Interval Seconds"), "number", "", "電池残量と機種を取得するための短時間のアクティブスキャンを行う間隔（秒）です。<strong>Windows でのみ有効</strong>です（Linux では常にアクティブスキャンを行います）。0 を指定すると定期的なアクティブスキャンを行いません。", "0~86,400", "3,600"],
    [c("Active Scan Duration Seconds"), "number", "", "1 回のアクティブスキャンの長さ（秒）です。Windows でのみ有効です。Active Scan Interval Seconds（0 以外）より短い値を指定してください。", "1~3,600", "30"],
    [c("Adapter Name"), "string", "", "Linux で使用する Bluetooth アダプターの名前です（例: hci0）。未指定の場合は最初に見つかったアダプターを使用します。Windows では無視します。", "", '""'],
]
TH_OPTIONS = [
    [c("@Version"), "string", "✓", f"対象となるプロバイダーバージョンです。{c(OPTION_VERSION)} を指定します。", "", ""],
    [c("MAC Address"), "string", "✓", "温湿度計の MAC アドレスです。指定フォーマットは MAC_FORMAT_LINK を参照してください。", "", ""],
    [c("Stale Timeout Seconds"), "number", "", "この秒数のあいだ受信がなければ「途絶」とみなし、値を null にします。詳細は STALE_LINK を参照してください。", "10~86,400", "300"],
    [c("Temperature Unit"), "string", "", "TemperatureVariable と DewPointVariable、および各 Event の通知内容の温度の単位です。大文字・小文字を区別します。", "Celsius, Fahrenheit", "Celsius"],
    [c("Saturation Deficit Unit"), "string", "", "SaturationDeficitVariable、および各 Event の通知内容の飽差の単位です。g/m3 は飽差、kPa は飽差（VPD）です。", "g/m3, kPa", "g/m3"],
]

STATUS_BT = [
    ["0", "生存フラグ", "常に on です。"],
    ["1", "スキャン中フラグ", "ConnectAsync 済みで、Bluetooth アダプターが使える状態のとき on です。"],
    ["16", "アダプター異常フラグ", "ConnectAsync 済みで、Bluetooth アダプターが見つからない・電源がオフ・権限がない状態のとき on です（自動で再試行します）。"],
    ["上記以外", "未使用", ""],
]
STATUS_TH = [
    ["0", "生存フラグ", "常に on です。"],
    ["1", "受信中フラグ", "ConnectAsync 済みのとき on です。"],
    ["16", "生存中フラグ", "Stale Timeout Seconds 以内に受信しているとき on です（IsAliveVariable と同じ値です。ConnectAsync の有無とは独立しています）。"],
    ["上記以外", "未使用", ""],
]

ERRORS = [
    [c("0x10100200"), "Bluetooth アダプターが使えない場合に発生するエラー（アダプターが存在しない、電源がオフ、権限がない）", "BluetoothController の ConnectAsync で発生します。メッセージに OS から返された理由が入ります。"],
    [c("0x10100201"), "スキャンの開始に失敗した場合に発生するエラー", "BluetoothController の ConnectAsync で発生します。対応していない OS、OS 別のライブラリが見つからない、WinRT / BlueZ のエラーなどが原因です。"],
    [c("0x10100202"), "同じ Bluetooth アダプターの BluetoothController がすでに存在する場合に発生するエラー", "BluetoothController の生成時に発生します。Windows ではアダプター名にかかわらず 2 つ目の生成でエラーになります。"],
    [c("0x10100301"), "同じ MAC アドレスの ThermoHygrometerController がすでに存在する場合に発生するエラー", "ThermoHygrometerController の生成時に発生します。"],
]
COMMON_ERRORS = [
    [c("0x10000600"), "JsonElementNotFound", "必須の JSON オプション（MAC Address など）が指定されていない。"],
    [c("0x10000601"), "JsonInvalidValue", "JSON オプションの型や列挙値が正しくない（例: \"Temperature Unit\": \"celsius\"）。MAC Address の形式が正しくない。"],
    [c("0x10000602"), "JsonInvalidValueRange", "JSON オプションの値が値範囲の外にある。"],
    [c("0x10000604"), "JsonUnknownValue", "定義されていない JSON オプションの Key を指定した（大文字・小文字の違いを含む）。"],
    [c("0x10000605"), "JsonKeyDuplication", "同じ Key を 2 回指定した。"],
    [c("0x10000701"), "UnmatchVersion", "@Version が合わない（メジャーバージョンが異なる、またはマイナーバージョンがプロバイダーより新しい）。"],
    [c("0x10000A03"), "CommunicationNotConnected", "ConnectAsync していない ThermoHygrometerController の Variable から値を取得した。"],
    [c("0x10000A08"), "CommunicationAlreadyConnected", "ConnectAsync 済みのコントローラーに、再度 ConnectAsync を実行した。"],
    [c("0x10000206"), "NotASettableVariable", "Variable に SetValueAsync を実行した（本プロバイダーの Variable はすべて読み取り専用です）。"],
]


FIGURE = """<figure class="align-default" id="link-introduction-figure">
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 760 300" width="760" role="img" aria-label="構成図" style="max-width:100%;height:auto;font-family:inherit">
  <defs><marker id="arw" markerWidth="10" markerHeight="10" refX="9" refY="5" orient="auto"><path d="M0,0 L10,5 L0,10 z" fill="#555"/></marker></defs>
  <rect x="10" y="10" width="560" height="190" rx="6" fill="#f5f8fb" stroke="#9aa9bb" stroke-dasharray="5 4"/>
  <text x="22" y="32" font-size="13" fill="#555">PC（Windows / Linux）</text>
  <rect x="30" y="50" width="160" height="60" rx="4" fill="#fff" stroke="#2573BB"/>
  <text x="110" y="76" font-size="14" text-anchor="middle" fill="#222">アプリケーション</text>
  <text x="110" y="96" font-size="12" text-anchor="middle" fill="#555">ORiN3 クライアント</text>
  <rect x="210" y="50" width="164" height="60" rx="4" fill="#fff" stroke="#2573BB"/>
  <text x="292" y="85" font-size="13" text-anchor="middle" fill="#222">ORiN3 Remote Engine</text>
  <rect x="390" y="50" width="160" height="60" rx="4" fill="#e3ecf3" stroke="#2573BB" stroke-width="2"/>
  <text x="470" y="76" font-size="14" text-anchor="middle" fill="#222" font-weight="bold">SwitchBot Meter</text>
  <text x="470" y="96" font-size="14" text-anchor="middle" fill="#222" font-weight="bold">プロバイダー</text>
  <line x1="190" y1="80" x2="208" y2="80" stroke="#555" marker-end="url(#arw)"/>
  <line x1="374" y1="80" x2="388" y2="80" stroke="#555" marker-end="url(#arw)"/>
  <path d="M110,110 L110,135 L470,135 L470,112" fill="none" stroke="#555" marker-end="url(#arw)"/>
  <text x="290" y="128" font-size="12" text-anchor="middle" fill="#555">gRPC（Remote Engine が起動したプロバイダーに接続）</text>
  <rect x="390" y="150" width="160" height="36" rx="4" fill="#fff" stroke="#2573BB"/>
  <text x="470" y="173" font-size="13" text-anchor="middle" fill="#222">Bluetooth アダプター</text>
  <line x1="470" y1="110" x2="470" y2="148" stroke="#555"/>
  <g font-size="13" text-anchor="middle" fill="#222">
    <rect x="600" y="40" width="140" height="44" rx="6" fill="#fff" stroke="#888"/><text x="670" y="67">温湿度計</text>
    <rect x="600" y="104" width="140" height="44" rx="6" fill="#fff" stroke="#888"/><text x="670" y="131">防水温湿度計</text>
    <rect x="600" y="168" width="140" height="44" rx="6" fill="#fff" stroke="#888"/><text x="670" y="195">（複数台）</text>
  </g>
  <g stroke="#555" stroke-dasharray="4 3" fill="none">
    <path d="M598,62 L552,168" marker-end="url(#arw)"/><path d="M598,126 L552,168" marker-end="url(#arw)"/><path d="M598,190 L552,170" marker-end="url(#arw)"/>
  </g>
  <text x="380" y="240" font-size="12" text-anchor="middle" fill="#555">温湿度計は約 2 秒ごとにアドバタイズを送信します。プロバイダーはそれを受信するだけで、温湿度計と接続・ペアリングはしません。</text>
  <text x="380" y="262" font-size="12" text-anchor="middle" fill="#555">破線の矢印: Bluetooth Low Energy のアドバタイズ（電波）</text>
</svg>
<figcaption><p><span class="caption-text">構成図</span></p></figcaption>
</figure>"""

# Common manual pages referred to from the method tables.
COMMON_METHOD = {
    "GetStatusAsync": "_src/Chapter-4/4_5_GetStatusAsync.html",
    "CreateControllerAsync": "_src/Chapter-4/4_8_CreateControllerAsync.html",
    "ConnectAsync": "_src/Chapter-4/4_9_ConnectAsync.html",
    "DisconnectAsync": "_src/Chapter-4/4_10_DisconnectAsync.html",
    "CreateVariableAsync": "_src/Chapter-4/4_15_CreateVariableAsync.html",
    "CreateEventAsync": "_src/Chapter-4/4_16_CreateEventAsync.html",
    "OpenAsync": "_src/Chapter-4/4_21_OpenAsync.html",
    "CloseAsync": "_src/Chapter-4/4_22_CloseAsync.html",
    "GetValueAsync": "_src/Chapter-4/4_23_GetValueAsync.html",
    "SetValueAsync": "_src/Chapter-4/4_24_SetValueAsync.html",
    "Subscribe": "_src/Chapter-4/4_26_Subscribe.html",
    "Unsubscribe": "_src/Chapter-4/4_27_Unsubscribe.html",
}
COMMON_RESULT_CODE = "_src/Chapter-6/6_3_AppendixC_ResultCode.html"

ATTACH = """var channel = GrpcChannel.ForAddress($"http://127.0.0.1:12345/");
var root = await ORiN3RootObject.AttachAsync(channel, ushort.MaxValue, CancellationToken.None);"""
CREATE_BT = f"""var btTypeName = "{type_name('Controller', 'BluetoothController')}";
var bluetooth = await root.CreateControllerAsync("Bluetooth", btTypeName, {cs_json()});"""
CREATE_TH = f"""var thTypeName = "{type_name('Controller', 'ThermoHygrometerController')}";
var meter = await bluetooth.CreateControllerAsync("Meter", thTypeName, {cs_json(MAC_Address=MAC_EXAMPLE)});"""

# ---------------------------------------------------------------------------------------------------------------
# Pages
# ---------------------------------------------------------------------------------------------------------------


def p_introduction(b):
    b.raw(f'<span id="link-introduction"></span>')
    b.p(f"本書は、SwitchBot 社製の温湿度計（Meter シリーズ）が送信する Bluetooth Low Energy のアドバタイズを PC の Bluetooth で受信し、"
        "温度・湿度と、露点・飽差・絶対湿度などの計算値を取得するプロバイダーのユーザーズガイドです。")
    b.p(f"以降本プロバイダーを{SHORT}と表記します。本プロバイダーと温湿度計の全体構成図を以下に示します。")
    b.raw(FIGURE)
    b.note("本プロバイダーは個人プロジェクト「Uzuki Lab」による<strong>サードパーティ製</strong>のプロバイダーです。"
           "SwitchBot 社、ORiN 協議会、株式会社デンソーウェーブの公式製品ではなく、各社のサポート対象外です。")

    b.h(2, "link-introduction-flow", "処理フロー")
    b.p("処理フローを以下に示します。")
    b.ol([
        f"RootObject から {b.ref('bt', 'BluetoothController', 'link-bluetoothcontroller-class')} を生成し、ConnectAsync でスキャンを開始します。",
        f"{b.ref('var_discovered', 'DiscoveredDevicesVariable')} で、近くにある温湿度計の MAC アドレス・機種・受信信号強度を確認します。",
        f"BluetoothController から、MAC アドレスを指定して {b.ref('th', 'ThermoHygrometerController', 'link-thermohygrometercontroller-class')} を生成し、ConnectAsync で受信を開始します。",
        "ThermoHygrometerController から Variable を生成して値を取得します。または Event を生成して、受信のたびに通知を受け取ります。",
    ])
    b.tag("使用例(C#)")
    b.code(f"""{ATTACH}

// 1. Bluetooth のスキャンを開始する
{CREATE_BT}
await bluetooth.ConnectAsync();

// 3. 温湿度計 1 台の受信を開始する
{CREATE_TH}
await meter.ConnectAsync();

// 4. 温度を取得する（途絶中・未受信は null）
var temperature = await meter.CreateVariableAsync<double?>("Temperature",
    "{type_name('Variable', 'TemperatureVariable')}", {cs_json()});
double? value = await temperature.GetValueAsync();""")

    b.h(2, "link-introduction-target", "ターゲット")
    b.p("本プロバイダーが対象とする機種は以下のとおりです。機種は、アドバタイズに含まれる機種バイトで判別します。")
    b.table(["機種", "機種バイト", "対応状況"], [
        ["温湿度計（Meter）", c("T"), "対応（実機で確認済み）"],
        ["防水温湿度計（Indoor/Outdoor Thermo-Hygrometer）", c("w"), "対応（実機で確認済み）"],
        ["温湿度計プラス（Meter Plus）", c("i"), "対応予定（データ形式は同じ。実機では未確認）"],
        ["温湿度計Pro（Meter Pro）", c("4"), "対応予定（実機では未確認）"],
        ["CO2センサー（Meter Pro CO2）", c("5"), "温度・湿度のみ対応予定（実機では未確認）"],
    ])
    b.p("ハブ類（Hub 2 / Hub 3 / Hub Mini Matter など）は対象外です。")

    b.h(2, "link-introduction-environment", "動作環境")
    b.table(["項目", "内容"], [
        ["OS", "Windows 10（1809 以降）/ Windows 11<br>Linux（BlueZ が必要。Ubuntu、Raspberry Pi OS Arm64 など）"],
        ["ランタイム", "ORiN3 Runtime（.NET 8）"],
        ["Bluetooth", "Bluetooth Low Energy に対応した Bluetooth アダプター"],
    ])
    b.note("Linux は自動テストでのみ確認しており、実機（Raspberry Pi など）では確認していません。")

    b.h(2, "link-introduction-usecase", "ユースケース")
    b.p("本プロバイダーは<strong>データの収集</strong>だけを行います。しきい値による警報、履歴の保存・集計、グラフ表示などは、上位のアプリケーションで行ってください。想定するユースケースを以下に示します。")
    b.ul([
        "施設園芸・家庭菜園での温度・湿度・飽差の監視",
        "結露の監視（温度と露点の差）",
        "複数の部屋・場所の温湿度の一括収集",
    ])


def p_setup(b):
    b.h(2, "link-setup-adapter", "Bluetoothアダプターの準備")
    b.p(f"{SHORT}は、PC の Bluetooth アダプターで温湿度計のアドバタイズを受信します。温湿度計と接続・ペアリングはしません。")
    b.ul([
        "<strong>Windows</strong>: 設定の「Bluetooth とデバイス」で Bluetooth をオンにしてください。",
        "<strong>Linux</strong>: BlueZ（bluetoothd）が動作し、Bluetooth アダプターが有効になっている必要があります。複数のアダプターがある場合は、BluetoothController の Adapter Name で使用するアダプターを指定できます。",
    ], simple=False)
    b.p("1 つの Bluetooth アダプターに対して、BluetoothController は 1 つだけ生成できます。")

    b.h(2, "link-setup-install", "プロバイダーのインストール")
    b.p("本プロバイダーのパッケージには ORiN3 の署名がありません。ORiN3 Remote Engine の CLI で、署名の確認を省略する "
        f"{c('-fs')} オプションを付けてインストールしてください。")
    b.code(f"orin3.remoteengine prov install <パス>\\{ASM}.{VERSION}.nupkg -fs", "text")
    b.p(f"同じバージョンを入れ直す場合は {c('-fr')} オプションも付けてください。")

    b.h(2, "link-setup-macaddress", "温湿度計のMACアドレスの確認")
    b.p("ThermoHygrometerController の生成には、温湿度計の MAC アドレスが必要です。以下のいずれかの方法で確認してください。")
    b.ul([
        "SwitchBot アプリで温湿度計を選び、設定の機器情報を確認する。",
        f"BluetoothController を ConnectAsync した後、{b.ref('var_discovered', 'DiscoveredDevicesVariable')} の値を取得する。",
    ])


def p_class_reference(b):
    b.p(f"{SHORT}で実装されているクラスの一覧です。")
    b.p("各クラスで生成できる子クラスを列挙しています。各クラスで使用できるメソッド、およびプロパティは各クラスを参照してください。"
        "また、本書では、特に記載がない限り、データ型は C# 言語の形式で表記します。")
    b.p("本プロバイダーは Module・Job・File・Stream クラスを持ちません。また、コマンド（ExecuteAsync）はありません。")
    b.raw("<p><strong>RootObject</strong></p>")
    b.p(f"{SHORT}の Root クラスです。Controller クラスの生成元になります。詳細は {b.ref('root', 'SwitchBotMeterRootObjectクラス', 'link-switchbotmeterrootobject-class')} を参照してください。")
    b.raw("<p><strong>Controller</strong></p>")
    b.p(f"{SHORT}で実装されている Controller クラスは以下のとおりです。")
    b.table(["Controllerクラス名", "説明", "参照"], [
        ["BluetoothController", "PC の Bluetooth アダプター 1 つに対応するコントローラーです。RootObject から生成します。", b.ref("bt", "リンク", "link-bluetoothcontroller-class")],
        ["ThermoHygrometerController", "温湿度計 1 台に対応するコントローラーです。BluetoothController から生成します。", b.ref("th", "リンク", "link-thermohygrometercontroller-class")],
    ])
    b.raw("<p><strong>Variable</strong></p>")
    b.p(f"{SHORT}で実装されている Variable クラスは以下のとおりです。すべて読み取り専用です。")
    rows = [[cls, f"{desc}を取得します。ThermoHygrometerController から生成します。", "", "✓", b.ref(f"var_{cls}", "リンク")]
            for cls, _, _, desc, _, _ in TH_VARIABLES]
    rows += [
        ["DiscoveredDevicesVariable", "ThermoHygrometerController が生成されていない温湿度計の一覧を取得します。BluetoothController から生成します。", "", "✓", b.ref("var_discovered", "リンク")],
        ["DeviceStatusesVariable", "ThermoHygrometerController を生成済みの温湿度計の受信状況の一覧を取得します。BluetoothController から生成します。", "", "✓", b.ref("var_statuses", "リンク")],
    ]
    b.table(["Variableクラス名", "説明", "Set", "Get", "参照"], rows)
    b.raw("<p><strong>Event</strong></p>")
    b.p(f"{SHORT}で実装されている Event クラスは以下のとおりです。")
    b.table(["Eventクラス名", "説明", "参照"], [
        ["MeasurementReceivedEvent", "温湿度を受信するたびに通知します。ThermoHygrometerController から生成します。", b.ref("ev_measurement", "リンク")],
        ["AliveChangedEvent", "受信中と途絶が切り替わったときに通知します。ThermoHygrometerController から生成します。", b.ref("ev_alive", "リンク")],
        ["UnknownDeviceDetectedEvent", "ThermoHygrometerController が生成されていない温湿度計を初めて受信したときに通知します。BluetoothController から生成します。", b.ref("ev_unknown", "リンク")],
    ])


def method_section(b, anchor, name, text, signature, args, returns, example, extra=None):
    b.h(3, anchor, name)
    for t in text:
        b.p(t)
    b.tag("書式")
    b.code(signature)
    b.tag("引数")
    b.table(["名前", "データ型", "説明"], args)
    b.tag("戻り値")
    if returns:
        b.table(["データ型", "説明"], returns)
    else:
        b.p("なし")
    if extra:
        extra()
    if example:
        b.tag("使用例(C#)")
        b.code(example)


def create_args(b, kind, choices_text):
    return [
        ["name", "string", f"{kind}クラスのインスタンスに設定する名前です。任意の名前を指定します。"],
        ["typeName", "string", f"{kind}の型を表す名前です。{choices_text}"],
        ["option", "string", f"オプションを JSON 文字列で指定します。内容は各{kind}クラスの生成を参照してください。"],
        b.token_row(),
    ]


def p_root(b):
    b.raw('<span id="link-switchbotmeterrootobject-class"></span>')
    b.p("SwitchBotMeterRootObject クラスは RootObject です。以下は、本クラスでサポートされるメソッドおよびプロパティの一覧です。")
    b.supported([("CreateControllerAsync", "Controller のインスタンスを生成します。", "link-root-createcontrollerasync")])
    b.h(2, "link-root-generation", "SwitchBotMeterRootObjectの生成")
    b.p("Remote Engine でプロバイダーを起動した後、プロバイダーのエンドポイントに接続して RootObject を取得します。"
        f"プロバイダーの起動方法は{b.common('ORiN3共通マニュアル', '_src/Chapter-6/6_1_AppendixA_ProviderStartup_Use_ExitInstructions.html')}を参照してください。")
    b.tag("使用例(C#)")
    b.code(ATTACH)
    b.h(2, "link-root-methods", "メソッド")
    method_section(
        b, "link-root-createcontrollerasync", "CreateControllerAsync",
        ["RootObject に Controller オブジェクトを追加します。RootObject から生成できるのは BluetoothController だけです。"],
        """Task<IController> CreateControllerAsync(
    string name,
    string typeName,
    string option,
    CancellationToken token = default
);""",
        create_args(b, "Controller", f'以下の値を指定します。<br>{c(type_name("Controller", "BluetoothController"))}'),
        [["IController", "生成した Controller クラスのインスタンスです。"]],
        f"{ATTACH}\n{CREATE_BT}")


def controller_common_methods(b, prefix, connect_text, disconnect_text, status_rows, var_example):
    method_section(b, f"{prefix}-connectasync", "ConnectAsync", connect_text,
                   "Task ConnectAsync(\n    CancellationToken token = default\n);",
                   [b.token_row()], None, f"await {var_example}.ConnectAsync();")
    method_section(b, f"{prefix}-disconnectasync", "DisconnectAsync", disconnect_text,
                   "Task DisconnectAsync(\n    CancellationToken token = default\n);",
                   [b.token_row()], None, f"await {var_example}.DisconnectAsync();")
    b.h(3, f"{prefix}-openclose", "OpenAsync / CloseAsync")
    b.p("OpenAsync は ConnectAsync と、CloseAsync は DisconnectAsync と同じ動作をします。書式、および引数は"
        f"{b.common()}を参照してください。")
    method_section(
        b, f"{prefix}-getstatusasync", "GetStatusAsync",
        ["インスタンスのステータス情報を取得します。"],
        "Task<int> GetStatusAsync(\n    CancellationToken token = default\n);",
        [b.token_row()],
        [["int", f"ステータス情報です。ステータス情報はビットフラグで格納されています。各ビットの詳細は {b.ref('bitflag', 'ステータスのビットフラグについて')} を参照してください。"]],
        f"var status = await {var_example}.GetStatusAsync();")


def p_bt(b):
    b.raw('<span id="link-bluetoothcontroller-class"></span>')
    b.p("PC の Bluetooth アダプター 1 つに対応する Controller クラスです。受信したアドバタイズを MAC アドレスごとに "
        "ThermoHygrometerController へ振り分けます。")
    b.p(f"Controller クラスの生成方法は {b.ref('bt', 'BluetoothControllerの生成', 'link-bt-generation')} を参照してください。")
    b.supported([
        ("CreateControllerAsync", "ThermoHygrometerController を生成します。", "link-bt-createcontrollerasync"),
        ("CreateVariableAsync", "Variable を生成します。", "link-bt-createvariableasync"),
        ("CreateEventAsync", "Event を生成します。", "link-bt-createeventasync"),
        ("ConnectAsync", "スキャンを開始します。", "link-bt-connectasync"),
        ("DisconnectAsync", "スキャンを停止します。", "link-bt-disconnectasync"),
        ("OpenAsync / CloseAsync", "ConnectAsync / DisconnectAsync と同じ動作をします。", "link-bt-openclose"),
        ("GetStatusAsync", "インスタンスのステータス情報を取得します。", "link-bt-getstatusasync"),
    ])

    b.h(2, "link-bt-generation", "BluetoothControllerの生成")
    b.p("RootObject の CreateControllerAsync メソッドにより、BluetoothController のインスタンスを生成できます。")
    b.tag("Controllerクラスの型名")
    b.code(f'"{type_name("Controller", "BluetoothController")}"', "text")
    b.tag("JSONオプション")
    b.p("JSON オプションに指定する項目を以下に示します。各項目は JSON 記法に則って Key と対応する Value を入力してください。")
    b.table(["Key", "データ型", "必須", "説明", "値範囲", "デフォルト値"], BT_OPTIONS)
    b.tag("使用例(C#)")
    b.code(f"{ATTACH}\n{CREATE_BT}")

    b.h(2, "link-bt-methods", "メソッド")
    method_section(
        b, "link-bt-createcontrollerasync", "CreateControllerAsync",
        ["BluetoothController に、温湿度計 1 台に対応する ThermoHygrometerController を追加します。同じ MAC アドレスの "
         "ThermoHygrometerController は、1 つの BluetoothController の下に 1 つだけ生成できます。"],
        "Task<IController> CreateControllerAsync(\n    string name,\n    string typeName,\n    string option,\n    CancellationToken token = default\n);",
        create_args(b, "Controller", f'以下の値を指定します。<br>{c(type_name("Controller", "ThermoHygrometerController"))}'),
        [["IController", "生成した Controller クラスのインスタンスです。"]],
        CREATE_TH)
    method_section(
        b, "link-bt-createvariableasync", "CreateVariableAsync",
        ["BluetoothController に Variable を追加します。"],
        "Task<IVariable<T>> CreateVariableAsync<T>(\n    string name,\n    string typeName,\n    string option,\n    CancellationToken token = default\n);",
        create_args(b, "Variable", f'以下の「《Variableクラス名》」部分を、生成する Variable クラス名で指定します。<br>{c(type_name("Variable", "《Variableクラス名》"))}'),
        [["IVariable&lt;T&gt;", "生成した Variable クラスのインスタンスです。"]],
        None,
        lambda: (b.p("指定可能な Variable クラス名は以下のとおりです。"), b.table(["名称", "データ型", "説明", "参照"], [
            ["DiscoveredDevicesVariable", "object", "ThermoHygrometerController が生成されていない温湿度計の一覧です。", b.ref("var_discovered", "リンク")],
            ["DeviceStatusesVariable", "object", "ThermoHygrometerController を生成済みの温湿度計の受信状況の一覧です。", b.ref("var_statuses", "リンク")],
        ])))
    method_section(
        b, "link-bt-createeventasync", "CreateEventAsync",
        ["BluetoothController に Event を追加します。"],
        "Task<IEvent> CreateEventAsync(\n    string name,\n    string typeName,\n    string option,\n    CancellationToken token = default\n);",
        create_args(b, "Event", f'以下の値を指定します。<br>{c(type_name("Event", "UnknownDeviceDetectedEvent"))}'),
        [["IEvent", "生成した Event クラスのインスタンスです。"]],
        None,
        lambda: (b.p("指定可能な Event クラス名は以下のとおりです。"), b.table(["名称", "説明", "参照"], [
            ["UnknownDeviceDetectedEvent", "ThermoHygrometerController が生成されていない温湿度計を初めて受信したときに通知します。", b.ref("ev_unknown", "リンク")],
        ])))
    controller_common_methods(
        b, "link-bt",
        ["Bluetooth アダプターでアドバタイズのスキャンを開始します。BluetoothController のインスタンスの生成時には、まだスキャンを開始していません。"
         "温湿度計の値を取得するには、必ず本メソッドを実行してください。",
         f"ConnectAsync 済みの場合、DisconnectAsync を実行しない限り本メソッドは失敗します（{c('0x10000A08')}）。"
         f"Bluetooth アダプターが使えない場合は {c('0x10100200')}、スキャンの開始に失敗した場合は {c('0x10100201')} が発生します。",
         f"スキャン方式は OS によって異なります。詳細は {b.ref('receive', '受信間隔と途絶判定')} を参照してください。"],
        ["スキャンを停止します。配下の ThermoHygrometerController は、すべて直ちに途絶（IsAlive = false）になります。"],
        STATUS_BT, "bluetooth")


def p_th(b):
    b.raw('<span id="link-thermohygrometercontroller-class"></span>')
    b.p("SwitchBot 温湿度計 1 台に対応する Controller クラスです。BluetoothController が受信したアドバタイズのうち、"
        "MAC Address で指定した温湿度計のものを受け取り、値を保持します。値の取得時に温湿度計と通信することはありません。")
    b.p(f"Controller クラスの生成方法は {b.ref('th', 'ThermoHygrometerControllerの生成', 'link-th-generation')} を参照してください。")
    b.supported([
        ("CreateVariableAsync", "Variable を生成します。", "link-th-createvariableasync"),
        ("CreateEventAsync", "Event を生成します。", "link-th-createeventasync"),
        ("ConnectAsync", "この温湿度計の受信を開始します。", "link-th-connectasync"),
        ("DisconnectAsync", "この温湿度計の受信を停止します。", "link-th-disconnectasync"),
        ("OpenAsync / CloseAsync", "ConnectAsync / DisconnectAsync と同じ動作をします。", "link-th-openclose"),
        ("GetStatusAsync", "インスタンスのステータス情報を取得します。", "link-th-getstatusasync"),
    ])

    b.h(2, "link-th-generation", "ThermoHygrometerControllerの生成")
    b.p("BluetoothController の CreateControllerAsync メソッドにより、ThermoHygrometerController のインスタンスを生成できます。")
    b.tag("Controllerクラスの型名")
    b.code(f'"{type_name("Controller", "ThermoHygrometerController")}"', "text")
    b.tag("JSONオプション")
    b.p("JSON オプションに指定する項目を以下に示します。各項目は JSON 記法に則って Key と対応する Value を入力してください。")
    rows = [[x.replace("MAC_FORMAT_LINK", b.ref("mac", "MACアドレスの指定フォーマット"))
             .replace("STALE_LINK", b.ref("receive", "受信間隔と途絶判定")) for x in r] for r in TH_OPTIONS]
    b.table(["Key", "データ型", "必須", "説明", "値範囲", "デフォルト値"], rows)
    b.tag("使用例(C#)")
    b.code(CREATE_TH)

    b.h(2, "link-th-methods", "メソッド")
    method_section(
        b, "link-th-createvariableasync", "CreateVariableAsync",
        ["ThermoHygrometerController に Variable を追加します。"],
        "Task<IVariable<T>> CreateVariableAsync<T>(\n    string name,\n    string typeName,\n    string option,\n    CancellationToken token = default\n);",
        create_args(b, "Variable", f'以下の「《Variableクラス名》」部分を、生成する Variable クラス名で指定します。<br>{c(type_name("Variable", "《Variableクラス名》"))}'),
        [["IVariable&lt;T&gt;", "生成した Variable クラスのインスタンスです。T には下表のデータ型を指定します。"]],
        None,
        lambda: (b.p("指定可能な Variable クラス名は以下のとおりです。"), b.table(["名称", "データ型", "説明", "参照"], [
            [cls, esc(ctype), f"{desc}です。", b.ref(f"var_{cls}", "リンク")] for cls, ctype, _, desc, _, _ in TH_VARIABLES])))
    method_section(
        b, "link-th-createeventasync", "CreateEventAsync",
        ["ThermoHygrometerController に Event を追加します。"],
        "Task<IEvent> CreateEventAsync(\n    string name,\n    string typeName,\n    string option,\n    CancellationToken token = default\n);",
        create_args(b, "Event", f'以下の「《Eventクラス名》」部分を、生成する Event クラス名で指定します。<br>{c(type_name("Event", "《Eventクラス名》"))}'),
        [["IEvent", "生成した Event クラスのインスタンスです。"]],
        None,
        lambda: (b.p("指定可能な Event クラス名は以下のとおりです。"), b.table(["名称", "説明", "参照"], [
            ["MeasurementReceivedEvent", "温湿度を受信するたびに通知します。", b.ref("ev_measurement", "リンク")],
            ["AliveChangedEvent", "受信中と途絶が切り替わったときに通知します。", b.ref("ev_alive", "リンク")],
        ])))
    controller_common_methods(
        b, "link-th",
        ["この温湿度計の受信（値の保持と Event の通知）を開始します。ThermoHygrometerController のインスタンスの生成時には、まだ受信を開始していません。",
         "親の BluetoothController がスキャンを停止している場合でも実行でき、BluetoothController がスキャンを開始した時点から値が入ります。",
         f"ConnectAsync 済みの場合、DisconnectAsync を実行しない限り本メソッドは失敗します（{c('0x10000A08')}）。"],
        [f"この温湿度計の受信を停止します。以後、配下の Variable から値を取得すると {c('0x10000A03')} が発生します。"],
        STATUS_TH, "meter")


def variable_page(cls, ctype, otype, desc, unit, lost):
    def build(b):
        b.p(f"{esc(ctype)}型として、{desc}を取得するクラスです。本クラスの生成方法は {b.ref(f'var_{cls}', f'{cls}の生成', 'link-generation')} を参照してください。")
        b.p("値の更新タイミングは、以下のとおりです。")
        if cls in SCAN_RESPONSE:
            b.ul(["ThermoHygrometerController が受信中に、スキャン応答（アクティブスキャン）を受信したとき"])
        elif cls == "IsAliveVariable":
            b.ul(["ThermoHygrometerController が受信中に、温湿度を含むアドバタイズを受信したとき（true になる）",
                  "Stale Timeout Seconds のあいだ受信がなかったとき、または BluetoothController が DisconnectAsync したとき（false になる）"])
        else:
            b.ul(["ThermoHygrometerController が受信中に、温湿度を含むアドバタイズを受信したとき"])
        b.p("値は最後に受信した内容から返します。値の取得時に温湿度計と通信することはありません。")
        b.supported([("GetValueAsync", f"{esc(ctype)}型として、値を取得します。", "link-getvalueasync")])

        b.h(2, "link-generation", f"{cls}の生成")
        b.p(f"ThermoHygrometerController の CreateVariableAsync メソッドにより、{cls} のインスタンスを生成できます。本節では生成の仕方を解説します。")
        b.tag("Variableクラスの型名")
        b.code(f'"{type_name("Variable", cls)}"', "text")
        b.tag("JSONオプション")
        b.table(["Key", "データ型", "必須", "説明", "値範囲", "デフォルト値"],
                [[c("@Version"), "string", "✓", f"対象となるプロバイダーバージョンです。{c(OPTION_VERSION)} を指定します。", "", ""]])
        b.tag("使用例(C#)")
        b.code(f'var typeName = "{type_name("Variable", cls)}";\nvar option = {cs_json()};\n'
               f'var variable = await meter.CreateVariableAsync<{ctype}>("{cls.replace("Variable", "")}", typeName, option);')

        b.h(2, "link-methods", "メソッド")
        b.h(3, "link-getvalueasync", "GetValueAsync")
        b.p(f"{esc(ctype)}型として、{desc}を取得するメソッドです。書式、および引数は{b.common('ORiN3共通マニュアル', COMMON_METHOD['GetValueAsync'])}を参照してください。")
        b.tag("戻り値")
        b.table(["データ型", "説明", "値範囲"], [[esc(ctype), f"{desc}です。", unit]])
        if cls == "SnapshotVariable":
            b.tag("Dictionaryの各値")
            b.table(["Key", "データ型", "説明"], SNAPSHOT_KEYS)
            b.p("温湿度と計算値は、最後の 1 回の受信から計算した同じ時点の値です。電池残量と機種は取得した時点が異なるため、BatteryTime を別に持ちます。")
        if cls in DERIVED:
            b.p(f"計算式は {b.ref('formula', '計算値の計算式')} を参照してください。")
        b.tag("途絶中・未受信のときの値")
        b.p(f"{lost}。詳細は {b.ref('state', 'プロバイダーの状態遷移')} を参照してください。")
        b.note(f"ThermoHygrometerController が ConnectAsync していない場合、本メソッドは {c('0x10000A03')} で失敗します。"
               f"また、本クラスは読み取り専用です。SetValueAsync を実行すると {c('0x10000206')} が発生します。")
        b.tag("使用例(C#)")
        b.code(f'var typeName = "{type_name("Variable", cls)}";\nvar option = {cs_json()};\n'
               f'var variable = await meter.CreateVariableAsync<{ctype}>("{cls.replace("Variable", "")}", typeName, option);\n'
               "var value = await variable.GetValueAsync();")
    return build


def list_variable_page(cls, desc, element_desc, keys, timing):
    def build(b):
        b.p(f"object型として、{desc}を取得するクラスです。本クラスの生成方法は {b.ref(b.page.key, f'{cls}の生成', 'link-generation')} を参照してください。")
        b.p("値の更新タイミングは、以下のとおりです。")
        b.ul(timing)
        b.supported([("GetValueAsync", "object型として、値を取得します。", "link-getvalueasync")])
        b.h(2, "link-generation", f"{cls}の生成")
        b.p(f"BluetoothController の CreateVariableAsync メソッドにより、{cls} のインスタンスを生成できます。本節では生成の仕方を解説します。")
        b.tag("Variableクラスの型名")
        b.code(f'"{type_name("Variable", cls)}"', "text")
        b.tag("JSONオプション")
        b.table(["Key", "データ型", "必須", "説明", "値範囲", "デフォルト値"],
                [[c("@Version"), "string", "✓", f"対象となるプロバイダーバージョンです。{c(OPTION_VERSION)} を指定します。", "", ""]])
        b.tag("使用例(C#)")
        b.code(f'var typeName = "{type_name("Variable", cls)}";\nvar option = {cs_json()};\n'
               f'var variable = await bluetooth.CreateVariableAsync<object>("{cls.replace("Variable", "")}", typeName, option);')
        b.h(2, "link-methods", "メソッド")
        b.h(3, "link-getvalueasync", "GetValueAsync")
        b.p(f"object型として、{desc}を取得するメソッドです。書式、および引数は{b.common('ORiN3共通マニュアル', COMMON_METHOD['GetValueAsync'])}を参照してください。")
        b.tag("戻り値")
        b.table(["データ型", "説明"], [["object", f"object[] です。各要素は {element_desc}（Dictionary&lt;string, object?&gt;）です。該当する温湿度計がない場合は空の配列です。"]])
        b.tag("各要素の値")
        b.table(["Key", "データ型", "説明"], keys)
        b.note(f"本クラスは読み取り専用です。SetValueAsync を実行すると {c('0x10000206')} が発生します。")
        b.tag("使用例(C#)")
        b.code(f'var typeName = "{type_name("Variable", cls)}";\nvar option = {cs_json()};\n'
               f'var variable = await bluetooth.CreateVariableAsync<object>("{cls.replace("Variable", "")}", typeName, option);\n'
               "var devices = (object[])await variable.GetValueAsync();\n"
               "foreach (IDictionary<string, object?> device in devices)\n"
               '{\n    Console.WriteLine(device["MacAddress"]);\n}')
    return build


def event_page(cls, parent, var_parent, desc, timing, keys, extra_note=None):
    def build(b):
        b.p(f"{desc}クラスです。本クラスの生成方法は {b.ref(b.page.key, f'{cls}の生成', 'link-generation')} を参照してください。")
        b.p("通知のタイミングは、以下のとおりです。")
        b.ul(timing)
        if extra_note:
            b.note(extra_note)
        b.supported([("Subscribe", "通知を受け取るメソッドを登録します。", "link-subscribe"),
                     ("Unsubscribe", "登録したメソッドを解除します。", "link-unsubscribe")])
        b.h(2, "link-generation", f"{cls}の生成")
        b.p(f"{parent} の CreateEventAsync メソッドにより、{cls} のインスタンスを生成できます。本節では生成の仕方を解説します。")
        b.tag("Eventクラスの型名")
        b.code(f'"{type_name("Event", cls)}"', "text")
        b.tag("JSONオプション")
        b.p("JSON オプションに指定する項目を以下に示します。各項目は JSON 記法に則って Key と対応する Value を入力してください。")
        b.table(["Key", "データ型", "必須", "説明", "値範囲", "デフォルト値"],
                [[c("@Version"), "string", "✓", f"対象となるプロバイダーバージョンです。{c(OPTION_VERSION)} を指定します。", "", ""]])
        b.tag("使用例(C#)")
        b.code(f'var typeName = "{type_name("Event", cls)}";\nvar option = {cs_json()};\n'
               f'var evnt = await {var_parent}.CreateEventAsync("{cls.replace("Event", "")}", typeName, option);')
        b.h(2, "link-methods", "メソッド")
        b.h(3, "link-subscribe", "Subscribe")
        b.p("通知を受け取るメソッドを登録します。通知が発生したときに、ここで登録したメソッドを呼び出します。メソッドは複数登録できます。"
            f"Publish メソッドについては{b.common('ORiN3共通マニュアル', COMMON_METHOD['Subscribe'])}を参照してください。")
        b.tag("書式")
        b.code("int Subscribe(\n    Action<IDictionary<string, object?>> handler\n);")
        b.tag("引数")
        b.table(["名前", "データ型", "説明"], [["handler", "Action&lt;IDictionary&lt;string, object?&gt;&gt;", "登録するメソッドを指定します。"]])
        b.tag("通知内容")
        b.p("Key は空白を含まない Pascal ケースです。日時はすべて UTC です。")
        b.table(["Key", "データ型", "説明"], keys)
        b.tag("戻り値")
        b.table(["データ型", "説明"], [["int", "サブスクリプションキーが返ります。このキーは Unsubscribe メソッドを実行する際に使用します。"]])
        b.tag("使用例(C#)")
        first = keys[1][0] if len(keys) > 1 else keys[0][0]
        b.code("var subscriptionKey = evnt.Subscribe(arg =>\n{\n"
               f'    var time = (DateTime)arg["Time"]!;\n    var value = arg["{first}"];\n}});')
        b.h(3, "link-unsubscribe", "Unsubscribe")
        b.p("Subscribe メソッドで登録したメソッドを解除します。Subscribe メソッドで登録した際に取得したサブスクリプションキーで、メソッドの解除を行います。")
        b.tag("書式")
        b.code("void Unsubscribe(\n    int subscriptionKey\n);")
        b.tag("引数")
        b.table(["名前", "データ型", "説明"], [["subscriptionKey", "int", "Subscribe メソッドで登録した際に取得したサブスクリプションキーです。"]])
        b.tag("戻り値")
        b.p("なし")
        b.tag("使用例(C#)")
        b.code("evnt.Unsubscribe(subscriptionKey);")
    return build


def p_errors(b):
    b.p(f"{SHORT}には、以下の独自の ResultCode が存在します。エラーの原因と対策は、表示されたメッセージを確認してください。")
    b.p(f"ResultCode に関しての説明、およびプロバイダーの共通的な ResultCode に関しては、{b.common('ORiN3共通マニュアル', COMMON_RESULT_CODE)}を参照してください。")
    b.table(["ResultCode", "内容", "備考"], ERRORS)
    b.p("本プロバイダーでよく発生する、ORiN3 共通の ResultCode は以下のとおりです。")
    b.table(["ResultCode", "名前", "発生する主な場面"], COMMON_ERRORS)


def p_mac(b):
    b.p(f"ThermoHygrometerController の JSON オプション {c('MAC Address')} には、以下の形式で MAC アドレスを指定できます。前後の空白は無視します。")
    b.table(["形式", "例"], [
        ["コロン区切り", c(MAC_EXAMPLE)],
        ["ハイフン区切り", c(MAC_EXAMPLE.replace(":", "-"))],
        ["区切りなし", c(MAC_EXAMPLE.replace(":", ""))],
        ["小文字", c(MAC_EXAMPLE.lower())],
    ])
    b.p(f"区切り文字の混在（{c('C1:23-45:67:89:AB')}）や桁の過不足は、JSON オプションの値の誤り（{c('0x10000601')}、JsonInvalidValue）になります。")
    b.p(f"表記の違いを受け付けるのは MAC Address の値だけです。JSON オプションの Key と、その他の列挙値は大文字・小文字を区別します。"
        f"通知内容や一覧では、MAC アドレスを常に大文字のコロン区切り（{c(MAC_EXAMPLE)}）で返します。")


def p_receive(b):
    b.h(2, "link-receive-interval", "受信間隔")
    b.ul([
        "温湿度計は約 2 秒ごとにアドバタイズを送信します。Linux（BlueZ）では、ほぼそのまま受信できます。",
        "<strong>Windows では、受信間隔が数秒から 1 分程度</strong>になります。OS がスキャンを間欠的に行うためです（実測で最大 64 秒）。",
    ], simple=False)
    b.h(2, "link-receive-scan", "スキャン方式")
    b.ul([
        "Windows は普段パッシブスキャンを行い、起動直後と Active Scan Interval Seconds ごとに、Active Scan Duration Seconds のあいだアクティブスキャンを行います。途絶から復帰した温湿度計を検知したときも、短時間アクティブスキャンを行います。",
        "Linux は常にアクティブスキャンを行います。",
        "電池残量と機種は、スキャン応答（アクティブスキャン）でしか取得できません。",
    ], simple=False)
    b.h(2, "link-receive-stale", "途絶判定")
    b.ul([
        "Stale Timeout Seconds のあいだ 1 回も受信できなければ「途絶」とし、温湿度・計算値・RSSI・電池残量・機種を null にします。古い値を最新の値と誤認しないためです。LastReceivedVariable は、最後に受信した日時を返し続けます。",
        "Stale Timeout Seconds の既定値（300 秒）は、Windows の受信間隔でも途絶と誤判定しない長さです。短くする場合は 120 秒以上を目安にしてください。",
    ], simple=False)


def p_state(b):
    b.p("ThermoHygrometerController の状態と、各 Variable が返す値の関係を以下に示します。")
    b.table(["状態", "温湿度・計算値・RSSI", "電池残量・機種", "LastReceived", "IsAlive"], [
        ["ThermoHygrometerController が未接続", f"取得に失敗（{c('0x10000A03')}）", "同左", "同左", "同左"],
        ["接続済み・まだ受信していない", "null", "null", "null", "false"],
        ["受信中", "値", "アクティブスキャンで取得済みなら値", "値", "true"],
        ["途絶（Stale Timeout Seconds 経過、または BluetoothController の DisconnectAsync）", "null", "null", "最後に受信した日時", "false"],
        ["途絶から受信を再開", "値", "次にアクティブスキャンで取得するまで null", "値", "true"],
    ])
    b.p("受信中から途絶に変わったとき、および途絶から受信中に戻ったときに AliveChangedEvent を通知します。")


def p_bitflag(b):
    b.h(2, "link-bitflag-bt", "BluetoothControllerのステータス")
    b.table(["ビット", "意味", "説明"], STATUS_BT)
    b.h(2, "link-bitflag-th", "ThermoHygrometerControllerのステータス")
    b.table(["ビット", "意味", "説明"], STATUS_TH)


def p_formula(b):
    b.p("露点・飽差・絶対湿度は、受信した温度 T（℃）と相対湿度 RH（%）から、Tetens の式で計算します。計算は丸めずに倍精度で行います。")
    b.table(["値", "計算式", "単位"], [
        ["飽和水蒸気圧 es", c("0.6108 × exp(17.27 × T / (T + 237.3))"), "kPa"],
        ["水蒸気圧 ea", c("es × RH / 100"), "kPa"],
        ["飽差（VPD）", c("es − ea"), "kPa"],
        ["飽差", c("216.7 × (es − ea) × 10 / (T + 273.15)"), "g/m3"],
        ["絶対湿度", c("216.7 × ea × 10 / (T + 273.15)"), "g/m3"],
        ["露点", c("237.3 × ln(ea / 0.6108) / (17.27 − ln(ea / 0.6108))"), "℃"],
    ])
    b.p("湿度が 0 % のデータ、および温度・湿度がともに 0 のデータは無効として扱い、値を更新しません。"
        "Temperature Unit が Fahrenheit の場合は、℃ で計算した後に温度と露点を ℉ に換算します。")


def p_provider_id(b):
    b.p("ProviderID はプロバイダーを一意に識別する固有 ID です。ORiN3 Remote Engine を使用してプロバイダーを起動する際に使用します。")
    b.p("本プロバイダーの ProviderID は以下のとおりです。")
    b.code(PROVIDER_ID, "text")


def p_oss(b):
    b.p("本プロバイダーで使用している OSS、およびそのライセンスは、プロバイダーのインストール先にある _License フォルダーを参照してください。")
    b.p("本プロバイダーのうち、作者が作成した部分のライセンスは MIT License です。同梱している株式会社デンソーウェーブ製のライブラリは MIT License の対象外で、"
        "株式会社デンソーウェーブの使用許諾に従います。")


def p_manual_licenses(b):
    b.p(f"本ドキュメントは、ORiN3.Provider.Core に含まれる「ORiN3プロバイダー共通仕様マニュアル」のスタイルシート（sphinx_rtd_theme ほか）を参照して表示しています。"
        f"本ドキュメント自体には、外部のファイルを含めていません。参照しているファイルのライセンスは、{b.common('ORiN3共通マニュアルのドキュメント内使用ライセンス', 'ManualLicenses.html')}を参照してください。")


def p_common(b):
    b.p(f"ORiN3 プロバイダーの共通的な仕様は{b.common()}を参照してください。")


def p_release(b):
    b.p("プロバイダーの改訂履歴です。また、本書のバージョンはプロバイダーのバージョンと同じです。")
    b.table(["日付", "バージョン", "内容"], [[d, v, t] for d, v, t in RELEASES])


def build_pages():
    pages = []

    def add(key, path, title, caption, build):
        pages.append(Page(key, path, title, caption, build))

    add("intro", "_src/Chapter-1/1_Introduction.html", "はじめに", "はじめに", p_introduction)
    add("setup", "_src/Chapter-2/2_SetupForApplicationDevelopment.html", "セットアップ", "セットアップ", p_setup)
    add("classref", "_src/Chapter-3/3_1_ClassReference.html", "クラスリファレンス", "クラスリファレンス", p_class_reference)
    add("root", "_src/Chapter-3/3_2_SwitchBotMeterRootObjectClass.html", "SwitchBotMeterRootObjectクラス", "クラスリファレンス", p_root)
    add("bt", "_src/Chapter-3/3_3_BluetoothControllerClass.html", "BluetoothControllerクラス", "クラスリファレンス", p_bt)
    add("th", "_src/Chapter-3/3_4_ThermoHygrometerControllerClass.html", "ThermoHygrometerControllerクラス", "クラスリファレンス", p_th)
    n = 5
    for cls, ctype, otype, desc, unit, lost in TH_VARIABLES:
        add(f"var_{cls}", f"_src/Chapter-3/3_{n}_{cls}Class.html", f"{cls}クラス", "クラスリファレンス",
            variable_page(cls, ctype, otype, desc, unit, lost))
        n += 1
    add("var_discovered", f"_src/Chapter-3/3_{n}_DiscoveredDevicesVariableClass.html", "DiscoveredDevicesVariableクラス", "クラスリファレンス",
        list_variable_page("DiscoveredDevicesVariable", "ThermoHygrometerController が生成されていない温湿度計の一覧",
                           "受信した温湿度計 1 台の情報",
                           [["MacAddress", "string", "MAC アドレス（大文字のコロン区切り）"],
                            ["Model", "string?", "機種名（まだ取得していない場合は null）"],
                            ["Rssi", "int?", "最後に受信したときの RSSI（dBm）"],
                            ["LastReceived", "DateTime", "最後に受信した日時（UTC）"]],
                           ["BluetoothController がスキャン中に、ThermoHygrometerController が生成されていない温湿度計のアドバタイズを受信したとき",
                            "1 時間受信がなかった温湿度計は、一覧から除きます。"]))
    n += 1
    add("var_statuses", f"_src/Chapter-3/3_{n}_DeviceStatusesVariableClass.html", "DeviceStatusesVariableクラス", "クラスリファレンス",
        list_variable_page("DeviceStatusesVariable", "ThermoHygrometerController を生成済みの温湿度計の受信状況の一覧",
                           "ThermoHygrometerController 1 つ分の受信状況",
                           [["MacAddress", "string", "MAC アドレス（大文字のコロン区切り）"],
                            ["IsAlive", "bool", "受信中なら true"],
                            ["LastReceived", "DateTime?", "最後に受信した日時（UTC。一度も受信していない場合は null）"],
                            ["Rssi", "int?", "最後に受信したときの RSSI（dBm）"]],
                           ["値の取得時に、各 ThermoHygrometerController が保持している状態を集めます。"]))
    n += 1
    add("ev_measurement", f"_src/Chapter-3/3_{n}_MeasurementReceivedEventClass.html", "MeasurementReceivedEventクラス", "クラスリファレンス",
        event_page("MeasurementReceivedEvent", "ThermoHygrometerController", "meter", "温湿度を受信するたびに通知する",
                   ["ThermoHygrometerController が受信中に、温湿度を含むアドバタイズを受信したとき（スキャン応答だけを受信したときは通知しません）"],
                   [["Time", "DateTime", "受信した日時（UTC）"],
                    ["Temperature", "double", "温度（Temperature Unit）"],
                    ["Humidity", "double", "相対湿度（%）"],
                    ["DewPoint", "double", "露点（Temperature Unit）"],
                    ["SaturationDeficit", "double", "飽差（Saturation Deficit Unit）"],
                    ["Rssi", "int?", "RSSI（dBm）。OS が値を返さなかった場合は null"]],
                   "Windows では OS がスキャンを間欠的に行うため、通知の間隔は数秒から 1 分程度になります（実測で最大 64 秒）。Linux ではおよそ 2 秒に 1 回です。"
                   "電池残量と機種は通知内容に含みません。"))
    n += 1
    add("ev_alive", f"_src/Chapter-3/3_{n}_AliveChangedEventClass.html", "AliveChangedEventクラス", "クラスリファレンス",
        event_page("AliveChangedEvent", "ThermoHygrometerController", "meter", "受信中と途絶が切り替わったときに通知する",
                   ["ThermoHygrometerController が受信中に、IsAlive が切り替わったとき（受信中から途絶、途絶から受信中）に 1 回だけ通知します。",
                    "BluetoothController が DisconnectAsync したときも、途絶として通知します。"],
                   [["Time", "DateTime", "状態が切り替わった日時（UTC）"],
                    ["IsAlive", "bool", "true: 受信を再開した、false: 途絶した"],
                    ["LastReceived", "DateTime?", "最後に受信した日時（UTC）"]]))
    n += 1
    add("ev_unknown", f"_src/Chapter-3/3_{n}_UnknownDeviceDetectedEventClass.html", "UnknownDeviceDetectedEventクラス", "クラスリファレンス",
        event_page("UnknownDeviceDetectedEvent", "BluetoothController", "bluetooth",
                   "ThermoHygrometerController が生成されていない温湿度計を初めて受信したときに通知する",
                   ["BluetoothController がスキャン中に、ThermoHygrometerController が生成されていない温湿度計を初めて受信したとき（温湿度計ごとに 1 回だけ）"],
                   [["Time", "DateTime", "受信した日時（UTC）"],
                    ["MacAddress", "string", "MAC アドレス（大文字のコロン区切り）"],
                    ["Rssi", "int?", "RSSI（dBm）"],
                    ["Model", "string?", "機種名（まだ取得していない場合は null）"]],
                   "一覧は DiscoveredDevicesVariable でも取得できます。"))
    add("errors", "_src/Chapter-4/4_SwitchBotMeterProvidersErrorCode.html", "SwitchBot Meterプロバイダーエラーコード", "プロバイダーエラーコード", p_errors)
    add("mac", "_src/Chapter-5/5_1_AppendixA_MacAddressFormat.html", "MACアドレスの指定フォーマット", "付録", p_mac)
    add("receive", "_src/Chapter-5/5_2_AppendixB_ReceptionAndStaleDetection.html", "受信間隔と途絶判定", "付録", p_receive)
    add("state", "_src/Chapter-5/5_3_AppendixC_ProviderStateTransition.html", "プロバイダーの状態遷移", "付録", p_state)
    add("bitflag", "_src/Chapter-5/5_4_AppendixD_AboutBitFlags.html", "ステータスのビットフラグについて", "付録", p_bitflag)
    add("formula", "_src/Chapter-5/5_5_AppendixE_Formulas.html", "計算値の計算式", "付録", p_formula)
    add("providerid", "_src/Chapter-5/5_6_AppendixF_ProviderId.html", "ProviderID", "付録", p_provider_id)
    add("oss", "_src/Chapter-5/5_7_AppendixG_OSSLicenses.html", "OSSライセンス", "付録", p_oss)
    add("manuallicenses", "ManualLicenses.html", "ドキュメント内使用ライセンス", "付録", p_manual_licenses)
    add("commonmanual", "CommonManual.html", "ORiN3プロバイダー共通仕様マニュアル", "付録", p_common)
    add("release", "ReleaseNoteLink.html", "プロバイダー改訂履歴", "改訂履歴", p_release)

    # Number pages within their caption, as the official side bar does.
    counts = {}
    for p in pages:
        counts[p.caption] = counts.get(p.caption, 0) + 1
        p.number = counts[p.caption]
    return pages


# ---------------------------------------------------------------------------------------------------------------
# Page frame (Sphinx "Read the Docs" markup)
# ---------------------------------------------------------------------------------------------------------------

FALLBACK_CSS = """
.template-tag{font-weight:bold;margin-top:1em}
table.docutils{border-collapse:collapse}
table.docutils td,table.docutils th{border:1px solid #e1e4e5;padding:4px 8px;vertical-align:top}
"""


def rel(from_path, to_path):
    """Relative URL between two paths given relative to the language folder (Manual/Provider/<lang>/)."""
    base = "/_Doc/Manual/Provider/ja/"
    return posixpath.relpath(posixpath.normpath(base + to_path), posixpath.dirname(posixpath.normpath(base + from_path)))


def side_bar(current, pages):
    out = []
    caption = None
    for p in pages:
        if p.caption != caption:
            if caption is not None:
                out.append("</ul>")
            caption = p.caption
            is_current = current is not None and current.caption == caption
            out.append(f'<p class="caption" role="heading"><span class="caption-text">{esc(caption)}</span></p>')
            out.append('<ul class="current">' if is_current else "<ul>")
        title = f"{p.number}. {p.title}"
        if p is current:
            out.append(f'<li class="toctree-l1 current"><a class="current reference internal" href="#">{esc(title)}</a>')
            if p.sections:
                out.append("<ul>" + "".join(f'<li class="toctree-l2"><a class="reference internal" href="#{a}">{esc(t)}</a></li>'
                                            for a, t in p.sections) + "</ul>")
            out.append("</li>")
        else:
            href = rel(current.path if current else "index.html", p.path)
            out.append(f'<li class="toctree-l1"><a class="reference internal" href="{href}">{esc(title)}</a></li>')
    out.append("</ul>")
    return "\n".join(out)


def frame(path, title, body, pages, current, prev_page, next_page):
    up = rel(path, "index.html").replace("index.html", "")
    static = rel(path, "../../Common/ja/_static/") + "/"

    def nav_buttons(footer):
        cls = "rst-footer-buttons" if footer else "rst-breadcrumbs-buttons"
        parts = [f'<div class="{cls}" role="navigation">']
        if prev_page is not None:
            href = rel(path, prev_page[0])
            parts.append(f'<a href="{href}" class="btn btn-neutral float-left" title="{esc(prev_page[1])}" accesskey="p">'
                         '<span class="fa fa-arrow-circle-left" aria-hidden="true"></span> Previous</a>')
        if next_page is not None:
            href = rel(path, next_page[0])
            parts.append(f'<a href="{href}" class="btn btn-neutral float-right" title="{esc(next_page[1])}" accesskey="n">'
                         'Next <span class="fa fa-arrow-circle-right" aria-hidden="true"></span></a>')
        parts.append("</div>")
        return "".join(parts)

    crumb = "" if current is None else f'<li class="breadcrumb-item active">{esc(title)}</li>'
    return f"""<!DOCTYPE html>
<html class="writer-html5" lang="ja">
<head>
  <meta charset="utf-8" /><meta name="viewport" content="width=device-width, initial-scale=1" />
  <title>{esc(title)} &mdash; {PROVIDER_NAME}</title>
  <style>{FALLBACK_CSS}</style>
  <link rel="stylesheet" type="text/css" href="{static}pygments.css" />
  <link rel="stylesheet" type="text/css" href="{static}css/Ref_theme.css" />
  <link rel="stylesheet" type="text/css" href="{static}css/Custom.css" />
  <style>.wy-side-nav-search>a,.wy-side-nav-search>div.version{{color:#1D253E}}</style>
</head>
<body class="wy-body-for-nav">
  <div class="wy-grid-for-nav">
    <nav data-toggle="wy-nav-shift" class="wy-nav-side">
      <div class="wy-side-scroll">
        <div class="wy-side-nav-search">
          <a href="{up}index.html" class="icon icon-home">{PROVIDER_NAME}</a>
          <div class="version">{VERSION}</div>
        </div>
        <div class="wy-menu wy-menu-vertical" role="navigation" aria-label="Navigation menu">
{side_bar(current, pages)}
        </div>
      </div>
    </nav>
    <section data-toggle="wy-nav-shift" class="wy-nav-content-wrap">
      <nav class="wy-nav-top" aria-label="Mobile navigation menu"><a href="{up}index.html">{PROVIDER_NAME}</a></nav>
      <div class="wy-nav-content">
        <div class="rst-content">
          <div role="navigation" aria-label="Page navigation">
            <ul class="wy-breadcrumbs">
              <li><a href="{up}index.html" class="icon icon-home" aria-label="Home"></a></li>
              {crumb}
            </ul>
            {nav_buttons(False)}
            <hr/>
          </div>
          <div role="main" class="document">
            <div itemprop="articleBody">
<section>
{body}
</section>
            </div>
          </div>
          <footer>
            {nav_buttons(True)}
            <hr/>
            <div role="contentinfo"><p>&#169; Copyright {COPYRIGHT}.</p></div>
          </footer>
        </div>
      </div>
    </section>
  </div>
</body>
</html>
"""


def index_body(pages):
    out = [f'<h1>目次</h1>',
           f"<p>{PROVIDER_NAME}（バージョン {VERSION}）のユーザーズガイドです。</p>",
           '<div class="admonition note"><p class="admonition-title">注釈</p><p>本プロバイダーは個人プロジェクト「Uzuki Lab」による'
           "<strong>サードパーティ製</strong>のプロバイダーです。SwitchBot 社、ORiN 協議会、株式会社デンソーウェーブの公式製品ではなく、各社のサポート対象外です。</p></div>"]
    caption = None
    for p in pages:
        if p.caption != caption:
            if caption is not None:
                out.append("</ul></div>")
            caption = p.caption
            out.append(f'<div class="toctree-wrapper compound"><p class="caption" role="heading"><span class="caption-text">{esc(caption)}</span></p><ul>')
        subs = "".join(f'<li class="toctree-l2"><a class="reference internal" href="{p.path}#{a}">{esc(t)}</a></li>' for a, t in p.sections)
        out.append(f'<li class="toctree-l1"><a class="reference internal" href="{p.path}">{p.number}. {esc(p.title)}</a>'
                   + (f"<ul>{subs}</ul>" if subs else "") + "</li>")
    out.append("</ul></div>")
    return "\n".join(out)


def render():
    pages = build_pages()
    by_key = {p.key: p for p in pages}
    # Build every body first so section lists are known before side bars are written.
    for p in pages:
        b = Builder(p, by_key)
        p.build(b)
        p.html = (f'<span id="link-{p.key}"></span><h1><span class="section-number">{p.number}. </span>{esc(p.title)}</h1>\n'
                  + "\n".join(b.out))
    files = {}
    order = [("index.html", "目次")] + [(p.path, f"{p.number}. {p.title}") for p in pages]
    files["index.html"] = frame("index.html", "目次", index_body(pages), pages, None, None, (order[1][0], order[1][1]))
    for i, p in enumerate(pages, start=1):
        prev_page = order[i - 1]
        next_page = order[i + 1] if i + 1 < len(order) else None
        files[p.path] = frame(p.path, f"{p.number}. {p.title}", p.html, pages, p, prev_page, next_page)
    return files


def main():
    files = render()
    for lang in LANGS:
        base = os.path.join(ROOT, lang)
        if os.path.isdir(base):
            shutil.rmtree(base)
        for path, text in files.items():
            if lang != "ja":
                text = text.replace("/Common/ja/", f"/Common/{lang}/").replace('lang="ja"', f'lang="{lang}"')
            full = os.path.join(base, path)
            os.makedirs(os.path.dirname(full), exist_ok=True)
            with open(full, "w", encoding="utf-8", newline="\n") as f:
                f.write(text)


if __name__ == "__main__":
    main()
