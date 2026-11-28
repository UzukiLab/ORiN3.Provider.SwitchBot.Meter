using System.Runtime.Loader;
using SwitchBot.Ble.Loader;

namespace SwitchBot.Ble.Tests.Loader;

public class BleBackendLoaderTests
{
    private static readonly PlatformInfo Win = new(IsWindows: true, IsLinux: false, WindowsVersionSupported: true, Description: "Microsoft Windows 10.0.22631");
    private static readonly PlatformInfo Lin = new(IsWindows: false, IsLinux: true, WindowsVersionSupported: false, Description: "Ubuntu 24.04");
    private static readonly string TestDir = AppContext.BaseDirectory;

    [Fact]
    public void Select_Windows()
    {
        var d = BleBackendLoader.SelectBackend(Win);
        Assert.Equal(BleBackendKind.Windows, d.Kind);
        Assert.Equal("SwitchBot.Ble.Windows.dll", d.AssemblyFileName);
        Assert.Equal("SwitchBot.Ble.Windows.BleSourceFactory", d.FactoryTypeName);
    }

    [Fact]
    public void Select_Linux()
    {
        var d = BleBackendLoader.SelectBackend(Lin);
        Assert.Equal(BleBackendKind.Linux, d.Kind);
        Assert.Equal("SwitchBot.Ble.Linux.dll", d.AssemblyFileName);
        Assert.Equal("SwitchBot.Ble.Linux.BleSourceFactory", d.FactoryTypeName);
    }

    [Fact]
    public void Select_UnsupportedOs_ThrowsClearPlatformNotSupported()
    {
        var mac = new PlatformInfo(false, false, false, "Darwin 23.1.0");

        var ex = Assert.Throws<PlatformNotSupportedException>(() => BleBackendLoader.SelectBackend(mac));

        Assert.Contains("Darwin 23.1.0", ex.Message);
        Assert.Contains("Windows", ex.Message);
        Assert.Contains("Linux", ex.Message);
    }

    [Fact]
    public void Select_OldWindows_ThrowsWithVersionHint()
    {
        var old = new PlatformInfo(true, false, false, "Microsoft Windows 6.3.9600");

        var ex = Assert.Throws<PlatformNotSupportedException>(() => BleBackendLoader.SelectBackend(old));

        Assert.Contains("1809", ex.Message);
    }

    [Fact]
    public void Current_MatchesRuntime()
    {
        var p = PlatformInfo.Current;
        Assert.Equal(OperatingSystem.IsWindows(), p.IsWindows);
        Assert.Equal(OperatingSystem.IsLinux(), p.IsLinux);
        Assert.False(string.IsNullOrEmpty(p.Description));
    }

    [Fact]
    public void LoadFactory_Linux_FromDirectory_InIsolatedContext_SharingTheContract()
    {
        var f = BleBackendLoader.LoadFactory(new BleBackendLoaderOptions { Platform = Lin, BackendDirectory = TestDir });

        var src = f.Create(new BleSourceOptions());
        Assert.Equal("BlueZ", src.BackendName);
        Assert.False(src.SupportsPassive);
        var alc = AssemblyLoadContext.GetLoadContext(f.GetType().Assembly);
        Assert.NotSame(AssemblyLoadContext.Default, alc);
        Assert.IsAssignableFrom<IBleAdvertisementSource>(src); // same contract type identity
    }

    [Fact]
    public void LoadFactory_Windows_FromDirectory_CreatesWinRtSourceWithoutStarting()
    {
        var f = BleBackendLoader.LoadFactory(new BleBackendLoaderOptions { Platform = Win, BackendDirectory = TestDir });

        var src = f.Create(new BleSourceOptions());

        Assert.Equal("WinRT", src.BackendName);
        Assert.True(src.SupportsPassive);
    }

    [Fact]
    public void LoadFactory_Twice_ReusesLoadedAssembly()
    {
        var o = new BleBackendLoaderOptions { Platform = Lin, BackendDirectory = TestDir };
        var a = BleBackendLoader.LoadFactory(o);
        var b = BleBackendLoader.LoadFactory(o);
        Assert.Same(a.GetType().Assembly, b.GetType().Assembly);
    }

    [Fact]
    public async Task LoadedLinuxBackend_ResolvesItsDependencies_FromBackendDirectory()
    {
        // Starting touches Tmds.DBus.Protocol; in the container there is no bluetoothd, so the result is
        // Unavailable — but only after the dependency was resolved inside the backend context.
        var f = BleBackendLoader.LoadFactory(new BleBackendLoaderOptions { Platform = Lin, BackendDirectory = TestDir });
        await using var src = f.Create(new BleSourceOptions { RetryDelays = new[] { TimeSpan.FromSeconds(30) } });

        await src.StartAsync(BleScanMode.Active).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.NotEqual(BleAdapterState.Unknown, src.AdapterState);
        var alc = AssemblyLoadContext.GetLoadContext(f.GetType().Assembly)!;
        Assert.Contains(alc.Assemblies, a => a.GetName().Name == "Tmds.DBus.Protocol");
    }

    [Fact]
    public void MissingBackendFile_ThrowsLoadExceptionNamingFileAndDirectory()
    {
        var dir = Directory.CreateTempSubdirectory("sbload").FullName;

        var ex = Assert.Throws<BleBackendLoadException>(() =>
            BleBackendLoader.LoadFactory(new BleBackendLoaderOptions { Platform = Lin, BackendDirectory = dir }));

        Assert.Equal(BleBackendKind.Linux, ex.Kind);
        Assert.Contains("SwitchBot.Ble.Linux.dll", ex.Message);
        Assert.Contains(dir, ex.Message);
    }

    [Fact]
    public void FileWithoutFactory_ThrowsLoadException()
    {
        var dir = Directory.CreateTempSubdirectory("sbload").FullName;
        File.Copy(Path.Combine(TestDir, "SwitchBot.Ble.Abstractions.dll"), Path.Combine(dir, "SwitchBot.Ble.Linux.dll"));

        var ex = Assert.Throws<BleBackendLoadException>(() =>
            BleBackendLoader.LoadFactory(new BleBackendLoaderOptions { Platform = Lin, BackendDirectory = dir }));

        Assert.Contains("SwitchBot.Ble.Linux.BleSourceFactory", ex.Message);
    }

    [Fact]
    public void NotAnAssembly_ThrowsLoadException()
    {
        var dir = Directory.CreateTempSubdirectory("sbload").FullName;
        File.WriteAllBytes(Path.Combine(dir, "SwitchBot.Ble.Linux.dll"), new byte[] { 1, 2, 3, 4 });

        var ex = Assert.Throws<BleBackendLoadException>(() =>
            BleBackendLoader.LoadFactory(new BleBackendLoaderOptions { Platform = Lin, BackendDirectory = dir }));

        Assert.IsType<BadImageFormatException>(ex.InnerException);
    }

    [Fact]
    public void Create_PassesOptionsToBackend()
    {
        var src = BleBackendLoader.Create(new BleSourceOptions { AdapterName = "hci1" },
            new BleBackendLoaderOptions { Platform = Lin, BackendDirectory = TestDir });
        Assert.Equal("BlueZ", src.BackendName);
    }

    [Fact]
    public void DefaultDirectory_IsLoaderAssemblyDirectory()
        => Assert.Equal(Path.GetDirectoryName(typeof(BleBackendLoader).Assembly.Location), BleBackendLoader.DefaultBackendDirectory);
}
