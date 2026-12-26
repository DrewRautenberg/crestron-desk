using System.Linq;
using Desk;
using Xunit;

public class ExtronSisParserTests
{
    [Theory]
    [InlineData("Chn1", 1)]
    [InlineData("Chn 2", 2)]
    [InlineData("chn0", 0)]
    [InlineData("Chn2 InACT1100 OutACT1 Emul0 0", 2)]
    [InlineData("USB1", 1)]
    public void Parses_input_selection(string line, int expected)
    {
        var r = ExtronSisParser.ParseLine(line);
        Assert.Equal(SisResponseKind.InputSelected, r.Kind);
        Assert.Equal(expected, r.Value);
    }

    [Theory]
    [InlineData("E01", 1)]
    [InlineData("E10", 10)]
    [InlineData("E13", 13)]
    public void Parses_errors(string line, int code)
    {
        var r = ExtronSisParser.ParseLine(line);
        Assert.Equal(SisResponseKind.Error, r.Kind);
        Assert.Equal(code, r.Value);
    }

    [Fact]
    public void Parses_firmware_and_banner()
    {
        Assert.Equal(SisResponseKind.FirmwareVersion, ExtronSisParser.ParseLine("1.01").Kind);
        Assert.Equal(SisResponseKind.FirmwareVersion, ExtronSisParser.ParseLine("1.01.0003").Kind);
        Assert.Equal(SisResponseKind.PowerUpBanner,
            ExtronSisParser.ParseLine("(C) Copyright 2008, Extron Electronics SW2 USB Switcher Series, V1.01").Kind);
    }

    [Fact]
    public void Reassembles_lines_split_across_reads()
    {
        var p = new ExtronSisParser();
        Assert.Empty(p.Feed("Ch"));
        Assert.Empty(p.Feed("n2\r"));
        var r = p.Feed("\nE10\r\nChn");
        Assert.Equal(new[] { SisResponseKind.InputSelected, SisResponseKind.Error }, r.Select(x => x.Kind));
        Assert.Equal(1, p.Feed("1\r\n").Single().Value);
    }

    [Fact]
    public void Drops_runaway_buffer()
    {
        var p = new ExtronSisParser();
        p.Feed(new string('x', 2000));
        Assert.Equal(3, p.Feed("Chn3\r\n").Single().Value);
    }
}
