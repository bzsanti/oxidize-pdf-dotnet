using System.Text;
using OxidizePdf.NET;
using OxidizePdf.NET.Models;

namespace OxidizePdf.NET.Tests;

/// <summary>
/// #98 acceptance: typed annotation CREATION for new documents through the
/// real FFI (<c>oxidize_page_add_annotation_json</c>). Round-trips use the
/// typed read surfaces (<c>Get*AnnotationsAsync</c>, <c>GetAnnotationsAsync</c>)
/// over saved bytes where one exists, plus structural assertions on the
/// serialized dictionary for keys the readers do not project. Rejections are
/// paired with controls proving the page is untouched and still usable.
/// </summary>
public class PdfPageAnnotationCreationTests
{
    private static byte[] Save(Action<PdfPage> build)
    {
        using var doc = new PdfDocument();
        using var page = PdfPage.A4();
        build(page);
        doc.AddPage(page);
        return doc.SaveToBytes();
    }

    private static string Text(byte[] pdf) => Encoding.Latin1.GetString(pdf);

    /// <summary>Collapse writer line wrapping so assertions target values, not spacing.</summary>
    private static string Norm(byte[] pdf) =>
        string.Join(' ', Encoding.Latin1.GetString(pdf).Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));

    // ── G1: FreeText ────────────────────────────────────────────────────────────

    [Fact]
    public async Task AddFreeText_RoundTripsThroughTypedReader()
    {
        var pdf = Save(page => page.AddFreeText(
            50, 700, 200, 40, "Invoice total",
            font: "Helvetica-Bold", fontSize: 14, alignment: 1,
            common: new PdfAnnotationOptions { Name = "ft-1" }));

        var notes = await PdfOperations.GetFreeTextAnnotationsAsync(pdf);
        var note = Assert.Single(notes);
        Assert.Equal("Invoice total", note.Contents);
        Assert.Equal(PdfFreeTextAlignment.Center, note.Alignment);
        Assert.Contains("/Helvetica-Bold", note.DefaultAppearance);
    }

    [Fact]
    public void AddFreeText_RichTextAndDefaultStyle_Serialized()
    {
        var pdf = Save(page => page.AddFreeText(
            10, 10, 100, 30, "plain",
            richText: "<b>bold</b>", defaultStyle: "font-family: sans-serif;"));
        var text = Text(pdf);
        Assert.Contains("/RC", text);
        Assert.Contains("/DS", text);
    }

    [Fact]
    public async Task AddFreeText_InvalidRect_RejectedAndPageUnchanged()
    {
        using var page = PdfPage.A4();
        var error = Assert.Throws<PdfExtractionException>(() =>
            page.AddFreeText(0, 0, -5, 10, "x"));
        Assert.Contains("rect", error.Message);

        // Control: the same page still accepts a valid annotation afterwards.
        page.AddFreeText(0, 0, 50, 20, "ok");
        using var doc = new PdfDocument();
        doc.AddPage(page);
        var pdf = doc.SaveToBytes();
        var notes = await PdfOperations.GetFreeTextAnnotationsAsync(pdf);
        Assert.Equal("ok", Assert.Single(notes).Contents);
    }

    // ── G2: Ink ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AddInk_RoundTripsStrokesThroughTypedReader()
    {
        var pdf = Save(page => page.AddInk(new[]
        {
            new[] { (10.0, 20.0), (30.0, 40.0) },
            new[] { (50.0, 60.0) },
        }));

        var inks = await PdfOperations.GetInkAnnotationsAsync(pdf);
        var ink = Assert.Single(inks);
        Assert.Equal(2, ink.Strokes.Length);
        Assert.Equal(new[] { 10.0, 20.0, 30.0, 40.0 }, ink.Strokes[0]);
    }

    // ── G3: Polygon / Polyline ──────────────────────────────────────────────────

    [Fact]
    public void AddPolygon_And_Polyline_SerializesGeometryStylesAndEndings()
    {
        var pdf = Save(page =>
        {
            page.AddPolygon(
                new[] { (100.0, 600.0), (110.0, 600.0), (105.0, 609.0) },
                fillColor: (1.0, 0.0, 0.0),
                common: new PdfAnnotationOptions
                {
                    Opacity = 0.5,
                    Border = new PdfAnnotationBorder
                    {
                        Width = 2,
                        Style = PdfAnnotationBorderStyle.Dashed,
                        DashPattern = new double[] { 3, 2 },
                    },
                });
            page.AddPolyline(
                new[] { (200.0, 600.0), (210.0, 610.0), (220.0, 600.0) },
                startEnding: PdfAnnotationLineEnding.OpenArrow,
                endEnding: PdfAnnotationLineEnding.ClosedArrow);
        });

        // Serialized-dictionary assertions (#98 acceptance). The geometric
        // EDITOR readers are a separate existing-document surface with their
        // own bounds contract and are exercised by GeometricEditingTests.
        var text = Norm(pdf);
        Assert.Contains("/Subtype /Polygon", text);
        Assert.Contains("/Vertices [100 600 110 600 105 609]", text);
        Assert.Contains("/IC [1 0 0]", text);
        Assert.Contains("/CA 0.5", text);
        Assert.Contains("/BS <<", text);
        Assert.Contains("/D [3 2]", text);
        Assert.Contains("/Subtype /PolyLine", text);
        Assert.Contains("/LE [/OpenArrow /ClosedArrow]", text);
    }

    [Fact]
    public async Task AddPolygon_UnderThreeVertices_RejectedAndPageUnchanged()
    {
        using var page = PdfPage.A4();
        Assert.Throws<PdfExtractionException>(() =>
            page.AddPolygon(new[] { (0.0, 0.0), (1.0, 1.0) }));
        Assert.Throws<ArgumentException>(() => page.AddPolygon(Array.Empty<(double, double)>()));

        page.AddPolygon(new[] { (100.0, 600.0), (110.0, 600.0), (105.0, 609.0) });
        using var doc = new PdfDocument();
        doc.AddPage(page);
        var geoms = await PdfOperations.GetGeometricAnnotationsAsync(doc.SaveToBytes());
        Assert.Single(geoms); // only the valid polygon reached the page
    }

    // ── G4: FileAttachment ──────────────────────────────────────────────────────

    [Fact]
    public async Task AddFileAttachment_EmbedsExactPayload_AsIndirectFilespecStream()
    {
        var payload = new byte[] { 0x00, (byte)'a', (byte)'t', (byte)'t', 0xFF, (byte)'x' };
        var pdf = Save(page => page.AddFileAttachment(
            5, 5, 20, 20, "blob.bin", payload,
            mimeType: "application/octet-stream",
            icon: PdfFileAttachmentIcon.PushPin,
            common: new PdfAnnotationOptions { Contents = "attached" }));

        // Stored byte-exact inside an EmbeddedFile stream (core #774 shape).
        Assert.Contains(Encoding.Latin1.GetString(payload), Text(pdf));
        Assert.Contains("/Type /EmbeddedFile", Text(pdf));
        Assert.Contains("/FS <<", Text(pdf)); // filespec with /EF /F reference
        Assert.Contains("/Name /PushPin", Text(pdf));
        Assert.Contains("application#2Foctet-stream", Text(pdf)); // core #774 escaping of "/"

        var annotations = await new PdfExtractor().GetAnnotationsAsync(pdf);
        var attached = Assert.Single(annotations, a => a.Subtype == "FileAttachment");
        Assert.Equal("attached", attached.Contents);
    }

    [Fact]
    public void AddFileAttachment_PayloadIsInert_DataNeverExecutableContent()
    {
        // Payload containing action-looking bytes must be stored verbatim and
        // the document must not gain /AA or /JavaScript entries (#98 rule:
        // embedded content is stored, never executed).
        var payload = Encoding.ASCII.GetBytes("/S /JavaScript /JS (app.alert(1))");
        var pdf = Save(page => page.AddFileAttachment(0, 0, 10, 10, "p.txt", payload));
        var text = Text(pdf);
        Assert.Contains("/S /JavaScript /JS (app.alert(1))", text); // inside the stream only
        Assert.DoesNotContain("/AA", text.Replace("/AA (", "\u0000")); // no action dictionary anywhere else
        Assert.DoesNotContain("/Names 0 R", text); // no name-tree side effects
    }

    [Fact]
    public void AddFileAttachment_RejectsInvalidFileNameAndMissingPayloadArguments()
    {
        using var page = PdfPage.A4();
        Assert.Throws<ArgumentNullException>(() => page.AddFileAttachment(0, 0, 10, 10, null!, new byte[] { 1 }));
        Assert.Throws<ArgumentNullException>(() => page.AddFileAttachment(0, 0, 10, 10, "n", null!));

        // Documented behavior (core #774 scope): core validates MIME names
        // against NUL but stores file names as ordinary literals, so a NUL in
        // the name is accepted and written escaped inside (name) — the bridge
        // fabricates no extra rejection.
        page.AddFileAttachment(0, 0, 10, 10, "a\u0000b", new byte[] { 1 });
        using var doc = new PdfDocument();
        doc.AddPage(page);
        // The core writer stores the raw NUL byte inside the literal (valid in
        // PDF strings; confirmed byte-exact via probe); assert the sequence,
        // not an escaping assumption.
        Assert.Contains("a\0b", Text(doc.SaveToBytes()));
    }

    // ── G5: Popup ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task AddPopup_SerializesParentOpenAndFlags()
    {
        var pdf = Save(page =>
        {
            page.AddTextNote(10, 10, "note", open: true);
            page.AddPopup(0, 0, 100, 50, parentObjectNumber: 6, open: true,
                common: new PdfAnnotationOptions
                {
                    Contents = "help",
                    Flags = PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate,
                });
        });
        var text = Text(pdf);
        Assert.Contains("/Subtype /Popup", text);
        Assert.Contains("/Parent 6 0 R", text);
        Assert.Contains("/Open true", text);
        Assert.Contains("/F 24", text); // NoZoom | NoRotate

        var annotations = await new PdfExtractor().GetAnnotationsAsync(pdf);
        Assert.Contains(annotations, a => a.Subtype == "Popup");
        Assert.Contains(annotations, a => a.Subtype == "Text");
    }

    // ── G6: Quad-point markup incl. Squiggly ───────────────────────────────────

    [Fact]
    public void AddMarkup_ArbitraryQuads_SerializedForEveryKind()
    {
        var quads = new[]
        {
            new double[] { 100, 600, 140, 600, 140, 620, 100, 620 },
            new double[] { 105, 605, 115, 605, 115, 615, 105, 615 },
        };
        var pdf = Save(page =>
        {
            page.AddMarkup(PdfMarkupKind.Squiggly, 100, 600, 40, 20, quads, author: "reviewer");
            page.AddMarkup(PdfMarkupKind.StrikeOut, 100, 500, 40, 20, quads: null);
        });
        var text = Text(pdf);
        Assert.Contains("/Subtype /Squiggly", text);
        Assert.Contains("/Subtype /StrikeOut", text);
        Assert.Contains("/QuadPoints [100 600 140 600 140 620 100 620 105 605 115 605 115 615 105 615]", text);
        Assert.Contains("/T (reviewer)", text);
    }

    [Fact]
    public void AddMarkup_RejectsMalformedQuads()
    {
        using var page = PdfPage.A4();
        Assert.Throws<ArgumentException>(() => page.AddMarkup(
            PdfMarkupKind.Highlight, 0, 0, 10, 10,
            new[] { new double[] { 1, 2, 3 } })); // not 8 numbers
    }

    [Fact]
    public async Task AddMarkup_QuadHighlights_RoundTripThroughHighlightReader()
    {
        // The highlight EDITOR reader connects quads TL→TR→BR→BL, so the
        // round-trip fixture uses that order (ISO 32000-1 §12.5.6.11).
        var quads = new[] { new double[] { 100, 620, 140, 620, 100, 600, 140, 600 } };
        var pdf = Save(page => page.AddMarkup(PdfMarkupKind.Highlight, 100, 600, 40, 20, quads));
        var found = await PdfOperations.GetHighlightsAsync(pdf);
        var quad = Assert.Single(found);
        Assert.Equal(new double[] { 100, 620, 140, 620, 100, 600, 140, 600 }, quad.Quadrilaterals[0]);
    }

    // ── G7: Line endings on line annotations ────────────────────────────────────

    [Fact]
    public void AddAnnotationLine_WithEndings_SerializesDecorationsAndInterior()
    {
        var pdf = Save(page => page.AddAnnotationLine(
            100, 600, 130, 640,
            PdfAnnotationLineEnding.Butt,
            PdfAnnotationLineEnding.RClosedArrow,
            interiorColor: (0.5, 0.25, 0.125)));

        var text = Norm(pdf);
        Assert.Contains("/Subtype /Line", text);
        Assert.Contains("/LE [/Butt /RClosedArrow]", text);
        Assert.Contains("/IC [0.5 0.25 0.125]", text);
        Assert.Contains("/L [100 600 130 640]", text);
    }

    // ── G8: Square/Circle typed options ─────────────────────────────────────────

    [Fact]
    public void AddAnnotationShape_CloudyBorderAndInterior_Serialized()
    {
        var pdf = Save(page =>
        {
            page.AddAnnotationShape(square: true, 0, 0, 30, 30,
                interiorColor: (1, 0, 0), cloudyBorderIntensity: 1.5);
            page.AddAnnotationShape(square: false, 40, 40, 30, 30,
                common: new PdfAnnotationOptions { Border = new PdfAnnotationBorder { Width = 3 } });
        });
        var text = Text(pdf);
        Assert.Contains("/Subtype /Square", text);
        Assert.Contains("/BE <<", text); // cloudy border dictionary
        Assert.Contains("/I 1.5", text);
        Assert.Contains("/Subtype /Circle", text);
        Assert.Contains("/W 3", text); // base border style
    }

    // ── Surface behavior ────────────────────────────────────────────────────────

    [Fact]
    public void AddAnnotation_UndefinedKindValue_IsRejectedBeforeTheBoundary()
    {
        // Undefined enum values must not silently map onto a real kind; the
        // core enum-only list (caret, sound, movie, ...) and /Redact are only
        // reachable as arbitrary strings, which this typed surface rejects.
        using var page = PdfPage.A4();
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddMarkup(
            (PdfMarkupKind)99, 0, 0, 10, 10));
        page.AddFreeText(0, 0, 50, 20, "still works");
        using var doc = new PdfDocument();
        doc.AddPage(page);
        Assert.Contains("/FreeText", Text(doc.SaveToBytes()));
    }
}
