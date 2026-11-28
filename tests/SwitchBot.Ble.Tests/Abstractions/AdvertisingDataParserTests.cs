namespace SwitchBot.Ble.Tests.Abstractions;

public class AdvertisingDataParserTests
{
    // Real 'T' ADV_IND (flags + manufacturer data, 仕様書 2.2) and SCAN_RSP (service data, 仕様書 2.3).
    private const string RealTAdv = "02 01 06 0E FF 69 09 C1 23 45 67 89 AB 24 03 09 94 30";
    private const string RealTScanRsp = "09 16 3D FD 54 00 64 09 94 30";

    [Fact]
    public void SplitSections_ReturnsTypeAndDataOfEachStructure()
    {
        var sections = AdvertisingDataParser.SplitSections(Hex.Bytes(RealTAdv));

        Assert.Equal(2, sections.Count);
        Assert.Equal(0x01, sections[0].Type);
        Assert.Equal(new byte[] { 0x06 }, sections[0].Data);
        Assert.Equal(0xFF, sections[1].Type);
        Assert.Equal(Hex.Bytes("69 09 C1 23 45 67 89 AB 24 03 09 94 30"), sections[1].Data);
    }

    [Fact]
    public void SplitSections_StopsAtZeroLengthPadding()
    {
        var sections = AdvertisingDataParser.SplitSections(Hex.Bytes("02 01 06 00 00 00 05 FF 01 02 03 04"));
        Assert.Single(sections);
    }

    [Fact]
    public void SplitSections_IgnoresTruncatedLastStructure()
    {
        // Second structure claims 9 bytes but only 3 follow.
        var sections = AdvertisingDataParser.SplitSections(Hex.Bytes("02 01 06 09 16 3D FD"));
        Assert.Single(sections);
    }

    [Fact]
    public void SplitSections_EmptyInput_ReturnsEmpty()
        => Assert.Empty(AdvertisingDataParser.SplitSections(ReadOnlySpan<byte>.Empty));

    [Fact]
    public void Collect_ManufacturerData_KeyedByLittleEndianCompanyId_PayloadWithoutId()
    {
        var sections = AdvertisingDataParser.SplitSections(Hex.Bytes(RealTAdv));

        AdvertisingDataParser.Collect(sections, out var mfg, out var svc);

        Assert.Empty(svc);
        var payload = Assert.Contains((ushort)0x0969, (IDictionary<ushort, byte[]>)mfg);
        Assert.Equal(Hex.Bytes("C1 23 45 67 89 AB 24 03 09 94 30"), payload);
    }

    [Fact]
    public void Collect_ServiceData16_ExpandedToBaseUuid()
    {
        var sections = AdvertisingDataParser.SplitSections(Hex.Bytes(RealTScanRsp));

        AdvertisingDataParser.Collect(sections, out var mfg, out var svc);

        Assert.Empty(mfg);
        var payload = Assert.Contains(BluetoothUuid.FromShort(0xFD3D), (IDictionary<Guid, byte[]>)svc);
        Assert.Equal(Hex.Bytes("54 00 64 09 94 30"), payload);
    }

    [Fact]
    public void Collect_ServiceData32_ExpandedToBaseUuid()
    {
        var sections = new[] { new AdSection(0x20, Hex.Bytes("3D FD 00 00 77 80 60")) };

        AdvertisingDataParser.Collect(sections, out _, out var svc);

        Assert.Equal(Hex.Bytes("77 80 60"), svc[BluetoothUuid.FromShort(0xFD3D)]);
    }

    [Fact]
    public void Collect_ServiceData128_LittleEndianUuidBytes()
    {
        // cba20d00-224d-11e6-9fb8-0002a5d5c51b (SwitchBot service) in AD (little endian) order, then 2 data bytes.
        var le = Hex.Bytes("1B C5 D5 A5 02 00 B8 9F E6 11 4D 22 00 0D A2 CB");
        var sections = new[] { new AdSection(0x21, le.Concat(new byte[] { 0xAA, 0xBB }).ToArray()) };

        AdvertisingDataParser.Collect(sections, out _, out var svc);

        Assert.Equal(new byte[] { 0xAA, 0xBB }, svc[Guid.Parse("cba20d00-224d-11e6-9fb8-0002a5d5c51b")]);
    }

    [Theory]
    [InlineData(0xFF, "69")]            // manufacturer without full company id
    [InlineData(0x16, "3D")]            // 16-bit service data without full uuid
    [InlineData(0x20, "3D FD 00")]      // 32-bit
    [InlineData(0x21, "1B C5 D5 A5 02")] // 128-bit
    public void Collect_TooShortSections_AreIgnored(byte type, string hex)
    {
        AdvertisingDataParser.Collect(new[] { new AdSection(type, Hex.Bytes(hex)) }, out var mfg, out var svc);
        Assert.Empty(mfg);
        Assert.Empty(svc);
    }

    [Fact]
    public void Collect_DuplicateKeys_FirstOccurrenceWins()
    {
        var sections = new[]
        {
            new AdSection(0xFF, Hex.Bytes("69 09 01")),
            new AdSection(0xFF, Hex.Bytes("69 09 02")),
        };

        AdvertisingDataParser.Collect(sections, out var mfg, out _);

        Assert.Equal(new byte[] { 0x01 }, mfg[0x0969]);
    }

    [Fact]
    public void Collect_EmptyCompanyPayload_IsKept()
    {
        AdvertisingDataParser.Collect(new[] { new AdSection(0xFF, Hex.Bytes("69 09")) }, out var mfg, out _);
        Assert.Empty(mfg[0x0969]);
    }
}
