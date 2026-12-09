using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ORiN3.Provider.Config;
using ORiN3.Provider.Core.Abstract;
using UzukiLab.ORiN3.Provider.SwitchBot.Meter.O3Object.Controller;
using SwitchBot.Meter.ProviderLogic;

namespace UzukiLab.ORiN3.Provider.SwitchBot.Meter.Tests.Package;

internal static class Files
{
    public static string ProjectDir
    {
        get
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d is not null && !File.Exists(Path.Combine(d.FullName, "UzukiLab.ORiN3.Provider.SwitchBot.Meter.sln"))) d = d.Parent;
            return Path.Combine(d?.FullName ?? throw new DirectoryNotFoundException("repository root"), "src", "UzukiLab.ORiN3.Provider.SwitchBot.Meter");
        }
    }

    public static string Read(string relative) => File.ReadAllText(Path.Combine(ProjectDir, relative));

    public static JsonElement Config()
    {
        using var doc = JsonDocument.Parse(Read(".orin3providerconfig"));
        return doc.RootElement.Clone();
    }

    public static string S(this JsonElement e, string name) => e.GetProperty(name).GetString()!;
}

/// <summary>機能: .orin3providerconfig（付録 B・公式の書き方）と実装・nuspec・マニュアルの整合</summary>
public class ProviderConfigTests
{
    private static readonly JsonElement Cfg = Files.Config();
    private static readonly JsonElement[] Classes = Cfg.GetProperty("classInfos").EnumerateArray().ToArray();
    private static readonly Regex UpperGuid = new("^[0-9A-F]{8}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{12}$");

    private static JsonElement Class(string name) => Classes.Single(c => c.S("typeName").Contains($".{name},"));

    [Fact]
    public async Task 公式の_ORiN3ProviderConfigReader_で読める()
    {
        var cfg = await ORiN3ProviderConfigReader.ReadAsync(new FileInfo(Path.Combine(Files.ProjectDir, ".orin3providerconfig")));
        Assert.Equal("1.0.0-beta.3", cfg.Version);
        Assert.Equal("712BDE73-863E-4146-9542-364715B7909B", cfg.UniqueId);
        Assert.Equal(18, cfg.ClassInfos!.Length);
    }

    [Fact]
    public void ルート項目は公式と同じ書き方()
    {
        Assert.Equal("UzukiLab.ORiN3.Provider.SwitchBot.Meter.dll", Cfg.S("providerPath"));
        Assert.Equal("SwitchBot Meter Provider", Cfg.S("providerName"));
        Assert.Matches(UpperGuid, Cfg.S("providerId"));
        Assert.Equal("./_Doc/Manual/Provider/en/index.html", Cfg.GetProperty("manual").S("default"));
        Assert.Equal("./_Doc/Manual/Provider/ja/index.html", Cfg.GetProperty("manual").S("ja-JP"));
        Assert.Equal("./_License", Cfg.GetProperty("license").S("default"));
        Assert.False(Cfg.TryGetProperty("scripts", out _));      // 設計書: scripts は使わない
        Assert.False(Cfg.TryGetProperty("category", out _));
        Assert.False(Cfg.TryGetProperty("optionSchemaVersion", out _));
    }

    [Fact]
    public void 文字列は300文字以内_コメントは_default_と_ja_JP()
    {
        void Walk(JsonElement e, string path)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.String: Assert.True(e.GetString()!.Length <= 300, $"{path} is longer than 300"); break;
                case JsonValueKind.Object:
                    foreach (var p in e.EnumerateObject()) Walk(p.Value, path + "." + p.Name);
                    if (e.TryGetProperty("comment", out var c))
                    {
                        Assert.False(string.IsNullOrEmpty(c.S("default")), path);
                        Assert.False(string.IsNullOrEmpty(c.S("ja-JP")), path);
                    }
                    break;
                case JsonValueKind.Array:
                    int i = 0;
                    foreach (var x in e.EnumerateArray()) Walk(x, $"{path}[{i++}]");
                    break;
            }
        }
        Walk(Cfg, "$");
    }

    [Fact]
    public void id_は大文字_GUID_で重複なし_親は存在する_id()
    {
        var ids = Classes.Select(c => c.S("id")).ToArray();
        Assert.All(ids, id => Assert.Matches(UpperGuid, id));
        Assert.Equal(ids.Length, ids.Distinct().Count());
        foreach (var c in Classes)
            foreach (var p in c.GetProperty("parents").EnumerateArray())
                Assert.True(p.GetString() == "Root" || ids.Contains(p.GetString()), c.S("typeName"));
    }

    [Fact]
    public void typeName_は実在する型_名前空間とアセンブリは公式の形式()
    {
        foreach (var c in Classes)
        {
            var name = c.S("typeName");
            Assert.Matches(@"^UzukiLab\.ORiN3\.Provider\.SwitchBot\.Meter\.O3Object\.(Controller|Variable|Event)\.[A-Za-z]+, UzukiLab\.ORiN3\.Provider\.SwitchBot\.Meter$", name);
            Assert.NotNull(Type.GetType(name));
        }
    }

    [Fact]
    public void 実装の全クラスが構成ファイルにある()
    {
        var asm = typeof(BluetoothController).Assembly;
        var concrete = asm.GetTypes().Where(t => !t.IsAbstract && t.IsPublic &&
            (typeof(ControllerBase).IsAssignableFrom(t) || typeof(VariableBase).IsAssignableFrom(t) || typeof(EventBase).IsAssignableFrom(t)))
            .Select(t => $"{t.FullName}, {asm.GetName().Name}").OrderBy(x => x).ToArray();
        Assert.Equal(concrete, Classes.Select(c => c.S("typeName")).OrderBy(x => x).ToArray());
    }

    [Theory]
    [InlineData("TemperatureVariable", "ORiN3NullableDoubleVariable", typeof(double?))]
    [InlineData("HumidityVariable", "ORiN3NullableDoubleVariable", typeof(double?))]
    [InlineData("DewPointVariable", "ORiN3NullableDoubleVariable", typeof(double?))]
    [InlineData("SaturationDeficitVariable", "ORiN3NullableDoubleVariable", typeof(double?))]
    [InlineData("AbsoluteHumidityVariable", "ORiN3NullableDoubleVariable", typeof(double?))]
    [InlineData("RssiVariable", "ORiN3NullableInt32Variable", typeof(int?))]
    [InlineData("LastReceivedVariable", "ORiN3NullableDateTimeVariable", typeof(DateTime?))]
    [InlineData("IsAliveVariable", "ORiN3BoolVariable", typeof(bool))]
    [InlineData("BatteryVariable", "ORiN3NullableInt32Variable", typeof(int?))]
    [InlineData("ModelVariable", "ORiN3StringVariable", typeof(string))]
    [InlineData("SnapshotVariable", "ORiN3ObjectVariable", typeof(object))]
    [InlineData("DiscoveredDevicesVariable", "ORiN3ObjectVariable", typeof(object))]
    [InlineData("DeviceStatusesVariable", "ORiN3ObjectVariable", typeof(object))]
    public void Variable_の型は設計書4章どおり(string cls, string orin3Type, Type valueType)
    {
        var c = Class(cls);
        Assert.Equal(orin3Type, c.S("orin3ObjectType"));
        var t = Type.GetType(c.S("typeName"))!;
        var vb = t;
        while (vb is not null && !(vb.IsGenericType && vb.GetGenericTypeDefinition() == typeof(VariableBase<>))) vb = vb.BaseType;
        Assert.Equal(valueType, vb!.GetGenericArguments()[0]);
    }

    [Fact]
    public void 親子関係は設計書3章どおり()
    {
        string bt = Class("BluetoothController").S("id"), th = Class("ThermoHygrometerController").S("id");
        string Parent(string cls) => Assert.Single(Class(cls).GetProperty("parents").EnumerateArray()).GetString()!;
        Assert.Equal("Root", Parent("BluetoothController"));
        Assert.Equal(bt, Parent("ThermoHygrometerController"));
        foreach (var v in new[] { "DiscoveredDevicesVariable", "DeviceStatusesVariable", "UnknownDeviceDetectedEvent" }) Assert.Equal(bt, Parent(v));
        foreach (var v in new[] { "TemperatureVariable", "HumidityVariable", "DewPointVariable", "SaturationDeficitVariable", "AbsoluteHumidityVariable",
                     "RssiVariable", "LastReceivedVariable", "IsAliveVariable", "BatteryVariable", "ModelVariable", "SnapshotVariable",
                     "MeasurementReceivedEvent", "AliveChangedEvent" }) Assert.Equal(th, Parent(v));
    }

    [Fact]
    public void option_のキー_既定値_範囲は実装と同じ_Version_は書かない()
    {
        var bt = Class("BluetoothController").GetProperty("options").EnumerateArray().ToDictionary(o => o.S("name"));
        Assert.Equal(new[] { BluetoothControllerOptions.ActiveScanIntervalKey, BluetoothControllerOptions.ActiveScanDurationKey, BluetoothControllerOptions.AdapterNameKey }, bt.Keys);
        Assert.Equal(BluetoothControllerOptions.DefaultActiveScanIntervalSeconds, bt[BluetoothControllerOptions.ActiveScanIntervalKey].GetProperty("default").GetInt32());
        Assert.Equal(BluetoothControllerOptions.MaxActiveScanIntervalSeconds, bt[BluetoothControllerOptions.ActiveScanIntervalKey].GetProperty("rule").GetProperty("maximum").GetInt32());
        Assert.Equal(BluetoothControllerOptions.DefaultActiveScanDurationSeconds, bt[BluetoothControllerOptions.ActiveScanDurationKey].GetProperty("default").GetInt32());
        Assert.Equal(BluetoothControllerOptions.MaxActiveScanDurationSeconds, bt[BluetoothControllerOptions.ActiveScanDurationKey].GetProperty("rule").GetProperty("maximum").GetInt32());

        var th = Class("ThermoHygrometerController").GetProperty("options").EnumerateArray().ToDictionary(o => o.S("name"));
        Assert.Equal(new[] { ThermoHygrometerControllerOptions.MacAddressKey, ThermoHygrometerControllerOptions.StaleTimeoutKey,
            ThermoHygrometerControllerOptions.TemperatureUnitKey, ThermoHygrometerControllerOptions.SaturationDeficitUnitKey }, th.Keys);
        Assert.False(th[ThermoHygrometerControllerOptions.MacAddressKey].TryGetProperty("optional", out _)); // required
        Assert.Equal(300, th[ThermoHygrometerControllerOptions.StaleTimeoutKey].GetProperty("default").GetInt32());
        Assert.Equal(10, th[ThermoHygrometerControllerOptions.StaleTimeoutKey].GetProperty("rule").GetProperty("minimum").GetInt32());
        Assert.Equal("^(Celsius|Fahrenheit)$", th[ThermoHygrometerControllerOptions.TemperatureUnitKey].GetProperty("rule").S("pattern"));
        Assert.Equal("^(g/m3|kPa)$", th[ThermoHygrometerControllerOptions.SaturationDeficitUnitKey].GetProperty("rule").S("pattern"));

        Assert.DoesNotContain("@Version", Files.Read(".orin3providerconfig"));
        foreach (var c in Classes.Where(c => c.S("orin3ObjectType") != "ORiN3Controller"))
            Assert.False(c.TryGetProperty("options", out var o) && o.GetArrayLength() > 0, c.S("typeName"));
    }

    [Theory]
    [InlineData("C1:23:45:67:89:AB", true)]
    [InlineData("c1-23-45-67-89-ab", true)]
    [InlineData("C123456789AB", true)]
    [InlineData(" C123456789AB ", true)]
    [InlineData("C1:23-45:67:89:AB", false)]
    [InlineData("C1:23:45:67:89", false)]
    public void MAC_の_pattern_は実装と同じ判定(string mac, bool ok)
    {
        var rule = Class("ThermoHygrometerController").GetProperty("options").EnumerateArray()
            .Single(o => o.S("name") == "MAC Address").GetProperty("rule");
        var r = new Rule("string", null, null, rule.S("pattern"), false);
        Assert.Equal(ok, ORiN3ProviderConfigValidator.Validate(mac, r) == ORiN3ProviderConfigValidationResult.Ok);
        Assert.Equal(ok, global::SwitchBot.Core.MacAddress.TryParse(mac, out _));
    }
}

/// <summary>機能: nuspec（公式の書き方）・ProviderID の一致・マニュアル・ライセンス</summary>
public class PackageMetadataTests
{
    private const string ProviderId = "712BDE73-863E-4146-9542-364715B7909B";
    private static readonly XNamespace N = "http://schemas.microsoft.com/packaging/2012/06/nuspec.xsd";

    private static XElement Meta() => XDocument.Parse(Files.Read("UzukiLab.ORiN3.Provider.SwitchBot.Meter.nuspec")).Root!.Element(N + "metadata")!;

    [Fact]
    public void nuspec_の_id_は_アセンブリ名_ProviderID_タグは構成ファイルと一致()
    {
        var m = Meta();
        Assert.Equal("UzukiLab.ORiN3.Provider.SwitchBot.Meter", m.Element(N + "id")!.Value);
        Assert.Equal("UzukiLab.ORiN3.Provider.SwitchBot.Meter", m.Element(N + "title")!.Value);
        var tags = m.Element(N + "tags")!.Value.Split(' ');
        Assert.Contains("ORiN3", tags);
        Assert.Contains("ORiN3SDK", tags);
        Assert.Contains("ORiN3:FD9A4E36-A886-46F1-986C-64EFF92D16E8", tags);
        Assert.Contains($"ProviderID:{ProviderId}", tags);
        Assert.Equal(ProviderId, Files.Config().S("providerId"));
    }

    [Fact]
    public void サードパーティ製で各社と無関係であることと屋号Uzuki_Labを明記_非公式とは書かない()
    {
        var root = Path.GetFullPath(Path.Combine(Files.ProjectDir, "..", ".."));
        var texts = new Dictionary<string, string>
        {
            ["nuspec description"] = Meta().Element(N + "description")!.Value,
            ["package Readme.md"] = Files.Read("Readme.md"),
            ["repository README.md"] = File.ReadAllText(Path.Combine(root, "README.md")),
            ["manual ja"] = Files.Read("_Doc/Manual/Provider/ja/index.html"),
        };
        foreach (var (name, t) in texts)
        {
            Assert.True(t.Contains("third-party", StringComparison.OrdinalIgnoreCase) || t.Contains("サードパーティ"), name);
            Assert.True(t.Contains("Not an official product") || t.Contains("公式製品ではなく"), name);
            Assert.Contains("Uzuki Lab", t);
            Assert.DoesNotContain("Azemichi", t, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("畦道", t);
            Assert.DoesNotContain("unofficial", t, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("非公式", t);
        }
        Assert.StartsWith("# UzukiLab.ORiN3.Provider.SwitchBot.Meter", texts["package Readme.md"]);
    }

    [Fact]
    public void nuspec_にGitHubリポジトリのURL()
    {
        const string url = "https://github.com/uzuki-lab/ORiN3.Provider.SwitchBot.Meter";
        var m = Meta();
        Assert.Equal(url, m.Element(N + "projectUrl")!.Value);
        var repo = m.Element(N + "repository")!;
        Assert.Equal("git", repo.Attribute("type")!.Value);
        Assert.Equal(url + ".git", repo.Attribute("url")!.Value);
    }

    [Fact]
    public void リポジトリ直下のLICENSEはMIT本文だけ_他社製はTHIRD_PARTY_NOTICES()
    {
        var root = Path.GetFullPath(Path.Combine(Files.ProjectDir, "..", ".."));
        var license = File.ReadAllText(Path.Combine(root, "LICENSE"));
        Assert.StartsWith("MIT License", license);
        Assert.Contains("Copyright (c) 2026 Hirota Touma", license);
        Assert.DoesNotContain("DENSO", license);
        var notices = File.ReadAllText(Path.Combine(root, "THIRD-PARTY-NOTICES.md"));
        Assert.Contains("DENSO WAVE", notices);
        Assert.Contains("ORiN Consortium", notices);
        Assert.True(File.Exists(Path.Combine(root, ".gitignore")));
    }

    [Fact]
    public void 旧パッケージのIDは一切使わない()
    {
        // 旧 UzukiLab.ORiN3.Provider.SwitchBot.Meter（1.0.0-beta.1）とは別プロバイダーとして並存できるように、ProviderID もクラスIDも新規。
        string[] old = ["06EC3DBE-DDB8-4457-80BA-5FFD45810E3E", "E8686B15-8F66-466C-ACDB-15ED4CEF87D9", "D2FCFB13-6171-4A57-A316-C3DE197F356F",
                        "B9D88E7D-D375-4EEA-84DC-4CB0699525E2", "CF380288-DF1C-4B60-88C4-6C42AE3FB9B8"];
        var cfg = Files.Read(".orin3providerconfig");
        foreach (var id in old) Assert.DoesNotContain(id, cfg);
    }

    [Fact]
    public void 依存は空グループで_DLL_を同梱_説明に_Core_の版()
    {
        var m = Meta();
        var g = Assert.Single(m.Element(N + "dependencies")!.Elements(N + "group"));
        Assert.Equal("net8.0", g.Attribute("targetFramework")!.Value);
        Assert.Empty(g.Elements());
        Assert.Contains("- ORiN3.Provider.Core : 1.1.3", m.Element(N + "description")!.Value);
        Assert.Contains("- ORiN3.Provider.Core.AspNetCore : 1.1.3", m.Element(N + "description")!.Value);
        Assert.Equal("LICENSE.txt", m.Element(N + "license")!.Value);
    }

    [Fact]
    public void マニュアルの配置とプロバイダーID()
    {
        // Same layout as the official provider manuals: index, one page per chapter / class, appendix and release notes.
        foreach (var lang in new[] { "ja", "en" })
        {
            foreach (var p in new[]
            {
                "index.html", "_src/Chapter-1/1_Introduction.html", "_src/Chapter-2/2_SetupForApplicationDevelopment.html",
                "_src/Chapter-3/3_1_ClassReference.html", "_src/Chapter-4/4_SwitchBotMeterProvidersErrorCode.html",
                "_src/Chapter-5/5_6_AppendixF_ProviderId.html", "ManualLicenses.html", "CommonManual.html", "ReleaseNoteLink.html",
            })
                Assert.True(File.Exists(Path.Combine(Files.ProjectDir, "_Doc", "Manual", "Provider", lang, p)), $"{lang}/{p}");
        }
        Assert.Contains(ProviderId, Files.Read("_Doc/Manual/Provider/ja/_src/Chapter-5/5_6_AppendixF_ProviderId.html"));
        Assert.Contains("数秒から 1 分程度", Files.Read("_Doc/Manual/Provider/ja/_src/Chapter-5/5_2_AppendixB_ReceptionAndStaleDetection.html"));
        Assert.Contains("1.0.0-beta.3", Files.Read("_Doc/Manual/Provider/ja/ReleaseNoteLink.html"));
    }

    [Fact]
    public void マニュアルに全クラスのページと全固有エラーコードが載っている()
    {
        var reference = Files.Read("_Doc/Manual/Provider/ja/_src/Chapter-3/3_1_ClassReference.html");
        var pages = Directory.GetFiles(Path.Combine(Files.ProjectDir, "_Doc", "Manual", "Provider", "ja", "_src", "Chapter-3"))
            .Select(Path.GetFileName).ToList();
        foreach (var c in Files.Config().GetProperty("classInfos").EnumerateArray())
        {
            var cls = c.S("typeName").Split(',')[0].Split('.').Last();
            Assert.Contains(cls, reference);
            Assert.Contains(pages, f => f!.EndsWith($"_{cls}Class.html", StringComparison.Ordinal));
        }
        var errors = Files.Read("_Doc/Manual/Provider/ja/_src/Chapter-4/4_SwitchBotMeterProvidersErrorCode.html");
        foreach (var code in new[] { "0x10100200", "0x10100201", "0x10100202", "0x10100301" }) Assert.Contains(code, errors);
    }

    [Fact]
    public void ライセンス_フォルダと_LICENSE_txt()
    {
        Assert.True(File.Exists(Path.Combine(Files.ProjectDir, "LICENSE.txt")));
        Assert.True(File.Exists(Path.Combine(Files.ProjectDir, "Readme.md")));
        Assert.True(File.Exists(Path.Combine(Files.ProjectDir, "_License", "README.txt")));
        Assert.True(File.Exists(Path.Combine(Files.ProjectDir, "_License", "Tmds.DBus.Protocol", "LICENSE.txt")));
        Assert.Contains(ProviderId, Files.Read("Readme.md"));
    }

    [Fact]
    public void 作者とライセンス_HirotaTouma_MIT()
    {
        const string author = "Hirota Touma";
        var m = Meta();
        Assert.Equal(author, m.Element(N + "authors")!.Value);
        Assert.Equal("© 2026 Hirota Touma", m.Element(N + "copyright")!.Value);
        using (var cfg = JsonDocument.Parse(Files.Read(".orin3providerconfig")))
            Assert.Equal(author, cfg.RootElement.GetProperty("author").GetString());
        var license = Files.Read("LICENSE.txt");
        Assert.StartsWith("MIT License", license.TrimStart('\uFEFF'));
        Assert.Contains("Copyright (c) 2026 Hirota Touma", license);
        Assert.DoesNotContain("TRIAL BUILD", license);
        // 同梱の DENSO WAVE 製ライブラリは MIT の対象外であることを明記する
        Assert.Contains("DENSO WAVE", license);
        Assert.Contains("DENSO WAVE", Files.Read("Readme.md"));
    }

    [Theory]
    [InlineData("Google.Protobuf/LICENSE", "Copyright 2008 Google Inc.")]
    [InlineData("NLog/LICENSE.txt", "Kowalski")]
    [InlineData("System.IO.Abstractions/LICENSE", "Tatham Oddie")]
    [InlineData("Microsoft.IdentityModel/LICENSE.txt", "Microsoft Corporation")]
    [InlineData("ORiN Consortium/LICENSE", "ORiN Consortium")]
    [InlineData("OpenTelemetry/THIRD-PARTY-NOTICES.TXT", "")]
    [InlineData("Tmds.DBus.Protocol/LICENSE.txt", "")]
    public void 同梱OSSのライセンス文がある(string path, string mustContain)
    {
        var text = Files.Read("_License/" + path);
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains(mustContain, text);
    }

    [Fact]
    public void ライセンス一覧_ORiN協議会のMITとDENSO_WAVEを区別()
    {
        var readme = Files.Read("_License/README.txt");
        Assert.Contains("Design.ORiN3.Common", readme);
        Assert.Contains("ORiN Consortium", readme);
        Assert.Contains("MIT", readme);
        Assert.Contains("Design.ORiN3.Provider.Core", readme);
        Assert.DoesNotContain("Design.ORiN3.* / Message.ORiN3.* / Colda.*  DENSO", readme);
        var license = Files.Read("LICENSE.txt");
        Assert.DoesNotContain("Design.ORiN3.*, Message.ORiN3.*", license);
    }

    [Fact]
    public void appsettings_は公式と同じ_Http2()
    {
        using var doc = JsonDocument.Parse(Files.Read("appsettings.json"));
        Assert.Equal("Http2", doc.RootElement.GetProperty("Kestrel").GetProperty("EndpointDefaults").S("Protocols"));
        Assert.Equal("Information", doc.RootElement.GetProperty("Logging").GetProperty("LogLevel").S("Default"));
    }
}

/// <summary>機能: dotnet pack の出力（out/UzukiLab.ORiN3.Provider.SwitchBot.Meter.1.0.0-beta.3.nupkg）の配置。nupkg が無いとき（pack 前）は何もしない。</summary>
public class NupkgLayoutTests
{
    private static string? NupkgPath()
    {
        var p = Path.GetFullPath(Path.Combine(Files.ProjectDir, "..", "..", "out", "UzukiLab.ORiN3.Provider.SwitchBot.Meter.1.0.0-beta.3.nupkg"));
        return File.Exists(p) ? p : null;
    }

    [Fact]
    public void 公式と同じく_lib_net8_0_に本体と依存と構成ファイル_OS_別バックエンドを両方同梱()
    {
        var path = NupkgPath();
        if (path is null) return; // pack has not been run
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        var names = zip.Entries.Select(e => e.FullName.Replace('\\', '/')).ToHashSet();
        foreach (var f in new[]
                 {
                     "UzukiLab.ORiN3.Provider.SwitchBot.Meter.nuspec", "LICENSE.txt", "Readme.md",
                     "lib/net8.0/.orin3providerconfig", "lib/net8.0/UzukiLab.ORiN3.Provider.SwitchBot.Meter.dll", "lib/net8.0/UzukiLab.ORiN3.Provider.SwitchBot.Meter.exe",
                     "lib/net8.0/UzukiLab.ORiN3.Provider.SwitchBot.Meter.runtimeconfig.json", "lib/net8.0/UzukiLab.ORiN3.Provider.SwitchBot.Meter.deps.json",
                     "lib/net8.0/appsettings.json", "lib/net8.0/ORiN3.Provider.Core.dll", "lib/net8.0/ORiN3.Provider.Core.AspNetCore.dll",
                     "lib/net8.0/SwitchBot.Meter.ProviderLogic.dll", "lib/net8.0/SwitchBot.Core.dll", "lib/net8.0/SwitchBot.Ble.Loader.dll",
                     "lib/net8.0/SwitchBot.Ble.Abstractions.dll",
                     "lib/net8.0/SwitchBot.Ble.Windows.dll", "lib/net8.0/Microsoft.Windows.SDK.NET.dll", "lib/net8.0/WinRT.Runtime.dll",
                     "lib/net8.0/SwitchBot.Ble.Linux.dll", "lib/net8.0/Tmds.DBus.Protocol.dll",
                     "lib/net8.0/_Doc/Manual/Provider/ja/index.html", "lib/net8.0/_Doc/Manual/Provider/en/index.html",
                     "lib/net8.0/_Doc/Manual/Common/ja/index.html", "lib/net8.0/_License/README.txt",
                 })
            Assert.Contains(f, names);
        Assert.DoesNotContain(names, n => n.EndsWith(".pdb") || n.StartsWith("lib/net8.0/scripts") || n.EndsWith("web.config"));
    }
}
