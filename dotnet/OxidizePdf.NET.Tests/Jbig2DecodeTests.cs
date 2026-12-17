using OxidizePdf.NET;
using Xunit;

namespace OxidizePdf.NET.Tests;

/// <summary>Issue #137: bounded JBIG2 decode parity with the Python bridge (#326).
/// Streams are built from the segment layout in-test — no external fixture files,
/// no C/C++ encoders — mirroring tests/test_jbig2_parity.py.</summary>
public class Jbig2DecodeTests
{
    private const uint OneMiB = 1024 * 1024;

    private static byte[] Segment(uint number, byte kind, byte page, byte[]? body = null)
    {
        body ??= [];
        var outBytes = new List<byte>();
        outBytes.AddRange(BitConverter.GetBytes(number).Reverse());
        outBytes.Add(kind);
        outBytes.Add(0);
        outBytes.Add(page);
        outBytes.AddRange(BitConverter.GetBytes((uint)body.Length).Reverse());
        outBytes.AddRange(body);
        return [.. outBytes];
    }

    private static byte[] PageInfo(uint width, uint height, bool color = false)
    {
        var outBytes = new List<byte>();
        outBytes.AddRange(BitConverter.GetBytes(width).Reverse());
        outBytes.AddRange(BitConverter.GetBytes(height).Reverse());
        outBytes.AddRange(new byte[8]);
        outBytes.Add(color ? (byte)0x80 : (byte)0);
        outBytes.Add(0);
        outBytes.Add(0);
        return [.. outBytes];
    }

    private static byte[] EmbeddedPage(bool color = false)
        => [.. Segment(1, 48, 1, PageInfo(8, 2, color)), .. Segment(2, 49, 1)];

    // Deliberately encodes page 2 before page 1; the result order is by page number.
    private static byte[] StandaloneTwoPages()
    {
        var data = new List<byte> { 0x97, (byte)'J', (byte)'B', (byte)'2', 0x0D, 0x0A, 0x1A, 0x0A, 0x03 };
        data.AddRange(Segment(1, 48, 2, PageInfo(16, 1)));
        data.AddRange(Segment(2, 49, 2));
        data.AddRange(Segment(3, 48, 1, PageInfo(8, 1)));
        data.AddRange(Segment(4, 49, 1));
        data.AddRange(Segment(5, 51, 0));
        return [.. data];
    }

    [Fact]
    public void StandalonePagesAreOwnedOrderedAndBilevel()
    {
        var document = PdfJbig2.DecodeFile(StandaloneTwoPages());
        Assert.Equal(2, document.Pages.Length);
        Assert.Equal(1u, document.Pages[0].Number);
        Assert.Equal((8u, 1u), (document.Pages[0].Width, document.Pages[0].Height));
        Assert.Equal((16u, 1u), (document.Pages[1].Width, document.Pages[1].Height));
        Assert.Equal("bilevel", document.Pages[0].PixelsKind);
        Assert.Equal([0x00], document.Pages[0].Data);
        Assert.Equal([0x00, 0x00], document.Pages[1].Data);
        Assert.Null(document.Pages[0].Palette);
        var pages = document.Pages;
        pages[0] = null!; // a consumer mutating its handle cannot corrupt the snapshot
        Assert.Equal(2, document.Pages.Length);
    }

    [Fact]
    public void EmbeddedColorPreservesTransparencyAndNativeIndices()
    {
        var page = PdfJbig2.DecodeEmbedded(EmbeddedPage(color: true)).Pages.Single();
        Assert.Equal((8u, 2u), (page.Width, page.Height));
        Assert.Equal("color", page.PixelsKind);
        Assert.Null(page.Data);
        Assert.Empty(page.Palette!);
        Assert.Equal(Enumerable.Repeat(0u, 16), page.Indices!);
        Assert.Equal(Enumerable.Repeat(false, 16), page.Coverage!);
        Assert.Equal((0u, 0u), (page.XResolution, page.YResolution));
    }

    [Theory]
    [InlineData("input", 4UL)]
    [InlineData("allocation", 0UL)]
    [InlineData("output", 0UL)]
    [InlineData("work", 0UL)]
    [InlineData("segments", 0UL)]
    [InlineData("pages", 0UL)]
    public void EveryCoreBudgetTripsWithItsResourceAndLimit(string resource, ulong limit)
    {
        var options = new PdfJbig2DecodeOptions();
        switch (resource)
        {
            case "input": options.MaxInputBytes = limit; break;
            case "allocation": options.MaxAllocationBytes = limit; break;
            case "output": options.MaxOutputBytes = limit; break;
            case "work": options.MaxWork = limit; break;
            case "segments": options.MaxSegments = limit; break;
            case "pages": options.MaxPages = limit; break;
        }
        var error = Assert.Throws<PdfJbig2Exception>(
            () => PdfJbig2.DecodeEmbedded(EmbeddedPage(), [], options));
        Assert.Equal(PdfJbig2ErrorKind.ResourceLimit, error.Kind);
        Assert.Equal(Enum.Parse<PdfJbig2LimitKind>(resource, ignoreCase: true), error.LimitKind);
        Assert.Equal(limit, error.Limit);
    }

    [Fact]
    public void InvalidFileHeaderIsTypedAndDoesNotFallBack()
    {
        var error = Assert.Throws<PdfJbig2Exception>(
            () => PdfJbig2.DecodeFile(System.Text.Encoding.UTF8.GetBytes("not a JBIG2 file")));
        Assert.Equal(PdfJbig2ErrorKind.InvalidData, error.Kind);
        Assert.Contains("header", error.Detail!);
    }

    [Fact]
    public void ResultMaterializationBudgetTripsAsAllocationFailure()
    {
        var options = new PdfJbig2DecodeOptions { MaxResultBytes = 1 };
        var error = Assert.Throws<PdfJbig2Exception>(
            () => PdfJbig2.DecodeFile(StandaloneTwoPages(), options));
        Assert.Equal(PdfJbig2ErrorKind.AllocationFailed, error.Kind);
        Assert.Equal(1UL, error.Limit);
    }

    [Fact]
    public void ZeroResultBudgetIsRejectedBeforeNativeCall()
        => Assert.Throws<ArgumentOutOfRangeException>(
            () => PdfJbig2.DecodeFile(StandaloneTwoPages(), new PdfJbig2DecodeOptions { MaxResultBytes = 0 }));

    [Fact]
    public void NullInputsAreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => PdfJbig2.DecodeFile(null!));
        Assert.Throws<ArgumentNullException>(() => PdfJbig2.DecodeEmbedded(null!));
    }
}
