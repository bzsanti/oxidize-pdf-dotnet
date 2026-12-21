using System.Runtime.InteropServices;
using System.Text.Json;
using OxidizePdf.NET.Models;

namespace OxidizePdf.NET;

/// <summary>
/// Represents a single PDF page. Provides fluent methods for text and graphics operations.
/// Implements <see cref="IDisposable"/> to ensure native resources are freed.
/// </summary>
/// <remarks>
/// Pages are typically added to a <see cref="PdfDocument"/> via
/// <see cref="PdfDocument.AddPage"/>. The native page is cloned when added, so the
/// <see cref="PdfPage"/> can be disposed after adding it to a document.
/// </remarks>
public sealed class PdfPage : IDisposable
{
    private readonly PageSafeHandle _safeHandle;

    // Bridge: existing call sites read `_handle` as an IntPtr unchanged.
    private IntPtr _handle => _safeHandle.DangerousGetHandle();

    // Set once the page is added to a document. AddPage snapshots (clones) the
    // page natively, so any later mutation would be silently dropped; reject it
    // instead (issue #58).
    private bool _consumed;

    /// <summary>
    /// Marks this page as added to a document. Subsequent mutating operations
    /// throw <see cref="InvalidOperationException"/>.
    /// </summary>
    internal void MarkConsumed() => _consumed = true;

    // P/Invoke pins the SafeHandle while the native callback snapshot is cloned.
    internal IntPtr CloneForGeneration() => NativeMethods.oxidize_generation_clone_page(_safeHandle);

    /// <summary>
    /// Exposes the native page handle for use by <see cref="PdfDocument.AddPage"/>.
    /// </summary>
    internal IntPtr Handle
    {
        get
        {
            ThrowIfDisposed();
            return _handle;
        }
    }

    /// <summary>
    /// Creates a new page with explicit dimensions in PDF points (1 point = 1/72 inch).
    /// </summary>
    /// <param name="width">Page width in PDF points.</param>
    /// <param name="height">Page height in PDF points.</param>
    /// <exception cref="PdfExtractionException">If native page creation fails.</exception>
    public PdfPage(double width, double height)
    {
        _safeHandle = new PageSafeHandle(NativeMethods.oxidize_page_create(width, height));
        if (_handle == IntPtr.Zero)
            throw new PdfExtractionException("Failed to create page");
    }

    internal PdfPage(IntPtr handle)
    {
        _safeHandle = new PageSafeHandle(handle);
        if (_handle == IntPtr.Zero)
            throw new PdfExtractionException("Failed to create page from preset");
    }

    /// <summary>
    /// PAGE-010: Opens an existing PDF and converts the page at
    /// <paramref name="pageIndex"/> into a writable page that preserves the
    /// original content streams and resources (fonts resolved/embedded). New
    /// content drawn on the returned page is overlaid alongside the original;
    /// after saving and re-parsing, both the original and the overlay are
    /// present in the document.
    /// </summary>
    /// <param name="pdfBytes">Raw bytes of the source PDF.</param>
    /// <param name="pageIndex">Zero-based index of the page to edit.</param>
    /// <returns>A writable <see cref="PdfPage"/> seeded with the original content.</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="pdfBytes"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">If <paramref name="pageIndex"/> is negative.</exception>
    /// <exception cref="PdfExtractionException">If the PDF cannot be parsed or the page does not exist.</exception>
    public static PdfPage FromParsedBytes(byte[] pdfBytes, int pageIndex)
    {
        ArgumentNullException.ThrowIfNull(pdfBytes);
        if (pageIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(pageIndex), pageIndex, "Page index must be non-negative.");

        IntPtr pdfPtr = IntPtr.Zero;
        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var handle = NativeMethods.oxidize_page_from_parsed_bytes(
                pdfPtr,
                (nuint)pdfBytes.Length,
                (uint)pageIndex);

            if (handle == IntPtr.Zero)
            {
                var rustError = NativeMethods.GetLastError();
                var detail = !string.IsNullOrEmpty(rustError) ? rustError : "unknown error";
                throw new PdfExtractionException(
                    $"Failed to create editable page {pageIndex} from PDF: {detail}");
            }

            return new PdfPage(handle);
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(pdfPtr);
        }
    }

    /// <summary>
    /// PAGE-011: Switches this page to a screen-space coordinate system: the
    /// origin moves to the top-left corner and Y grows downward, with an
    /// optional uniform <paramref name="scale"/> (1.0 = 1 unit per PDF point).
    /// Emits a single transformation matrix at the head of the page's graphics
    /// stream, so all subsequent draw operations use screen-space coordinates.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="scale">Uniform scale factor; must be finite and non-zero.</param>
    /// <remarks>
    /// The Y-flip also mirrors text glyphs vertically, so this is intended for
    /// shape, line, and path draw operations. Text drawn after
    /// <see cref="BeginScreenSpace"/> renders upside-down unless a compensating
    /// per-text transform is applied.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage BeginScreenSpace(double scale = 1.0)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_begin_screen_space(_handle, scale),
            "Failed to switch page to screen-space coordinates");
        return this;
    }

    /// <summary>
    /// PAGE-009: Begins a marked-content sequence (Tagged PDF), emitting a
    /// <c>/{tag} &lt;&lt;/MCID n&gt;&gt; BDC</c> operator and returning the
    /// auto-assigned marked-content identifier (MCID). Link the MCID to a
    /// structure element (via <see cref="Models.PdfStructureTree"/>) so the
    /// tagged content is reachable from the document's structure tree. Close the
    /// sequence with <see cref="EndMarkedContent"/>; sequences may nest.
    /// </summary>
    /// <param name="tag">The structure tag, e.g. "P", "H1", "Figure".</param>
    /// <returns>The MCID assigned to this sequence.</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="tag"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public int BeginMarkedContent(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_begin_marked_content(_handle, tag, out var mcid),
            "Failed to begin marked content");
        return (int)mcid;
    }

    /// <summary>
    /// Begins tagged marked content with an <c>/ActualText</c> replacement used
    /// by accessibility tools, search, copy/paste and text extraction while the
    /// enclosed drawing remains unchanged.
    /// </summary>
    public int BeginMarkedContent(string tag, string actualText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        ArgumentNullException.ThrowIfNull(actualText);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_begin_marked_content_with_actual_text(
                _handle, tag, actualText, out var mcid),
            "Failed to begin marked content with ActualText");
        return (int)mcid;
    }

    /// <summary>
    /// PAGE-009: Ends the most recently opened marked-content sequence, emitting
    /// an <c>EMC</c> operator. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If no sequence is open or the native call fails.</exception>
    public PdfPage EndMarkedContent()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_end_marked_content(_handle),
            "Failed to end marked content");
        return this;
    }

    /// <summary>
    /// TXT-014: Flows <paramref name="options"/>.Text across multiple columns on
    /// this page, emitting positioned text per column into the content stream.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="options">Column count/widths, geometry, font and alignment.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="options"/> or its text is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage RenderColumns(Models.ColumnTextOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Text);
        ThrowIfDisposed();

        var payload = new Dictionary<string, object?>
        {
            ["text"] = options.Text,
            ["column_count"] = options.ColumnCount,
            ["total_width"] = options.TotalWidth,
            ["column_gap"] = options.ColumnGap,
            ["start_x"] = options.StartX,
            ["start_y"] = options.StartY,
            ["column_height"] = options.ColumnHeight,
        };
        if (options.CustomWidths is { Count: > 0 })
            payload["custom_widths"] = options.CustomWidths;
        if (options.Font is { } font)
            payload["font"] = font.ToString();
        if (options.FontSize is { } size)
            payload["font_size"] = size;
        if (options.LineHeight is { } lh)
            payload["line_height"] = lh;
        if (options.TextAlign is { } align)
            payload["text_align"] = align.ToString().ToLowerInvariant();
        if (options.BalanceColumns is { } balance)
            payload["balance_columns"] = balance;
        if (options.ShowSeparators is { } sep)
            payload["show_separators"] = sep;
        if (options.Color is { } c)
            payload["color"] = new[] { c.R, c.G, c.B };

        string json = JsonSerializer.Serialize(payload);
        ThrowIfError(
            NativeMethods.oxidize_page_render_columns_json(_handle, json),
            "Failed to render column layout");
        return this;
    }

    /// <summary>
    /// Draws a pre-shaped, positioned glyph run over a CID-keyed font registered
    /// via <see cref="PdfDocument.AddCidKeyedFont"/> (upstream issue #358). Selects
    /// <paramref name="fontName"/> at <paramref name="size"/> on the page's graphics
    /// context and emits a <c>TJ</c> array at <c>(x, y)</c>. Returns <c>this</c> for
    /// fluent chaining.
    /// </summary>
    /// <param name="fontName">Name the CID-keyed font was registered under.</param>
    /// <param name="size">Font size in points.</param>
    /// <param name="glyphs">The shaped run: glyph CIDs with optional kerning/offset.</param>
    /// <param name="x">Pen X position (PDF points).</param>
    /// <param name="y">Pen Y position (PDF points).</param>
    /// <exception cref="ArgumentNullException">If <paramref name="fontName"/> or <paramref name="glyphs"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage ShowCidArray(
        string fontName, double size, IReadOnlyList<Models.CidGlyph> glyphs, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(fontName);
        ArgumentNullException.ThrowIfNull(glyphs);
        ThrowIfDisposed();

        var elements = new List<Dictionary<string, object?>>(glyphs.Count);
        foreach (var g in glyphs)
        {
            elements.Add(new Dictionary<string, object?>
            {
                ["cid"] = g.Cid,
                ["adjust"] = g.Adjust,
                ["x_offset"] = g.XOffset,
            });
        }
        string json = JsonSerializer.Serialize(elements);

        ThrowIfError(
            NativeMethods.oxidize_page_show_cid_array(_handle, fontName, size, json, x, y),
            "Failed to draw CID glyph run");
        return this;
    }

    // ── Static factory methods for page presets ───────────────────────────────

    /// <summary>Creates an A4 page (595 x 842 points).</summary>
    public static PdfPage A4() =>
        new(NativeMethods.oxidize_page_create_preset(NativeMethods.PagePreset.A4));

    /// <summary>Creates an A4 Landscape page (842 x 595 points).</summary>
    public static PdfPage A4Landscape() =>
        new(NativeMethods.oxidize_page_create_preset(NativeMethods.PagePreset.A4Landscape));

    /// <summary>Creates a US Letter page (612 x 792 points).</summary>
    public static PdfPage Letter() =>
        new(NativeMethods.oxidize_page_create_preset(NativeMethods.PagePreset.Letter));

    /// <summary>Creates a US Letter Landscape page (792 x 612 points).</summary>
    public static PdfPage LetterLandscape() =>
        new(NativeMethods.oxidize_page_create_preset(NativeMethods.PagePreset.LetterLandscape));

    /// <summary>Creates a US Legal page (612 x 1008 points).</summary>
    public static PdfPage Legal() =>
        new(NativeMethods.oxidize_page_create_preset(NativeMethods.PagePreset.Legal));

    /// <summary>Creates a US Legal Landscape page (1008 x 612 points).</summary>
    public static PdfPage LegalLandscape() =>
        new(NativeMethods.oxidize_page_create_preset(NativeMethods.PagePreset.LegalLandscape));

    // ── Properties ────────────────────────────────────────────────────────────

    /// <summary>Gets the page width in PDF points.</summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public double Width
    {
        get
        {
            ThrowIfDisposed();
            ThrowIfError(
                NativeMethods.oxidize_page_get_width(_handle, out var value),
                "Failed to get page width");
            return value;
        }
    }

    /// <summary>Gets the page height in PDF points.</summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public double Height
    {
        get
        {
            ThrowIfDisposed();
            ThrowIfError(
                NativeMethods.oxidize_page_get_height(_handle, out var value),
                "Failed to get page height");
            return value;
        }
    }

    // ── Rotation ──────────────────────────────────────────────────────────────

    /// <summary>Gets the page rotation in degrees (0, 90, 180, or 270).</summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public int Rotation
    {
        get
        {
            ThrowIfDisposed();
            ThrowIfError(
                NativeMethods.oxidize_page_get_rotation(_handle, out var degrees),
                "Failed to get page rotation");
            return degrees;
        }
    }

    /// <summary>
    /// Sets the page rotation in degrees (0, 90, 180, or 270).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="degrees">Rotation angle in degrees.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetRotation(int degrees)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_rotation(_handle, degrees),
            "Failed to set page rotation");
        return this;
    }

    // ── Margins ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Sets page margins in PDF points. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="top">Top margin in PDF points.</param>
    /// <param name="right">Right margin in PDF points.</param>
    /// <param name="bottom">Bottom margin in PDF points.</param>
    /// <param name="left">Left margin in PDF points.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetMargins(double top, double right, double bottom, double left)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_margins(_handle, top, right, bottom, left),
            "Failed to set page margins");
        return this;
    }

    /// <summary>
    /// Gets the page margins in PDF points as a tuple (top, right, bottom, left).
    /// </summary>
    /// <returns>A tuple with top, right, bottom, and left margin values.</returns>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public (double Top, double Right, double Bottom, double Left) GetMargins()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_get_margins(
                _handle, out var top, out var right, out var bottom, out var left),
            "Failed to get page margins");
        return (top, right, bottom, left);
    }

    /// <summary>
    /// Gets the content width in PDF points (page width minus left and right margins).
    /// </summary>
    public double ContentWidth
    {
        get
        {
            var (_, right, _, left) = GetMargins();
            return Width - left - right;
        }
    }

    /// <summary>
    /// Gets the content height in PDF points (page height minus top and bottom margins).
    /// </summary>
    public double ContentHeight
    {
        get
        {
            var (top, _, bottom, _) = GetMargins();
            return Height - top - bottom;
        }
    }

    /// <summary>
    /// Gets the content area in PDF points squared (ContentWidth * ContentHeight).
    /// </summary>
    public double ContentArea => ContentWidth * ContentHeight;

    // ── Text operations ───────────────────────────────────────────────────────

    /// <summary>
    /// Sets the current font and size for text operations. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="font">One of the 14 standard PDF fonts.</param>
    /// <param name="size">Font size in PDF points.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetFont(StandardFont font, double size)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_font(_handle, (NativeMethods.StandardFont)(int)font, size),
            "Failed to set font");
        return this;
    }

    /// <summary>
    /// Sets the text fill color using RGB components (each in range 0.0–1.0).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetTextColor(double r, double g, double b)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_text_color_rgb(_handle, r, g, b),
            "Failed to set text color");
        return this;
    }

    /// <summary>
    /// Sets the text fill color using a gray value (0.0 = black, 1.0 = white).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetTextColorGray(double value)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_text_color_gray(_handle, value),
            "Failed to set text color (gray)");
        return this;
    }

    /// <summary>
    /// Sets the text fill color using CMYK components (each in range 0.0–1.0).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetTextColorCmyk(double c, double m, double y, double k)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_text_color_cmyk(_handle, c, m, y, k),
            "Failed to set text color (CMYK)");
        return this;
    }

    /// <summary>
    /// Sets the text stroke color using RGB components (each in range 0.0–1.0).
    /// Use with <see cref="SetTextRenderingMode"/> set to Stroke or FillStroke to see the effect.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    public PdfPage SetTextStrokeColor(double r, double g, double b)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_text_stroke_color_rgb(_handle, r, g, b),
            "Failed to set text stroke color (RGB)");
        return this;
    }

    /// <summary>
    /// Sets the text stroke color using a gray value (0.0 = black, 1.0 = white).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    public PdfPage SetTextStrokeColorGray(double value)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_text_stroke_color_gray(_handle, value),
            "Failed to set text stroke color (gray)");
        return this;
    }

    /// <summary>
    /// Sets the text stroke color using CMYK components (each in range 0.0–1.0).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    public PdfPage SetTextStrokeColorCmyk(double c, double m, double y, double k)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_text_stroke_color_cmyk(_handle, c, m, y, k),
            "Failed to set text stroke color (CMYK)");
        return this;
    }

    /// <summary>
    /// Sets character spacing for subsequent text operations. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetCharacterSpacing(double spacing)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_character_spacing(_handle, spacing),
            "Failed to set character spacing");
        return this;
    }

    /// <summary>
    /// Sets word spacing for subsequent text operations. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetWordSpacing(double spacing)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_word_spacing(_handle, spacing),
            "Failed to set word spacing");
        return this;
    }

    /// <summary>
    /// Sets text leading (line height) for subsequent text operations.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetLeading(double leading)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_leading(_handle, leading),
            "Failed to set leading");
        return this;
    }

    /// <summary>
    /// Writes text at the given position (in PDF points). Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="x">X coordinate in PDF points from the left edge.</param>
    /// <param name="y">Y coordinate in PDF points from the bottom edge.</param>
    /// <param name="text">The text to render.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="text"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage TextAt(double x, double y, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_text_at(_handle, x, y, text),
            "Failed to write text");
        return this;
    }

    /// <summary>
    /// Sets a custom (embedded) font by name and size. The font must have been
    /// previously registered via <see cref="PdfDocument.AddFont"/>.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="fontName">The name used when registering the font.</param>
    /// <param name="size">Font size in PDF points.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="fontName"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetCustomFont(string fontName, double size)
    {
        ArgumentNullException.ThrowIfNull(fontName);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_custom_font(_handle, fontName, size),
            "Failed to set custom font");
        return this;
    }

    // ── Text operations (advanced) ─────────────────────────────────────────────

    /// <summary>
    /// Sets horizontal scaling for text. A value of 100 is normal width; 50 compresses to half width.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="scale">Scaling percentage (100 = normal).</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetHorizontalScaling(double scale)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_horizontal_scaling(_handle, scale),
            "Failed to set horizontal scaling");
        return this;
    }

    /// <summary>
    /// Sets text rise (vertical offset from the baseline) in PDF points.
    /// Positive values move text up; negative values move it down.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="rise">Vertical offset in PDF points.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetTextRise(double rise)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_text_rise(_handle, rise),
            "Failed to set text rise");
        return this;
    }

    /// <summary>
    /// Sets the text rendering mode (fill, stroke, invisible, clip, or combinations).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="mode">The rendering mode to apply.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetTextRenderingMode(TextRenderingMode mode)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_rendering_mode(_handle, (NativeMethods.TextRenderingMode)(int)mode),
            "Failed to set text rendering mode");
        return this;
    }

    // ── Text flow operations ─────────────────────────────────────────────────

    /// <summary>
    /// Creates a new text flow context initialized with this page's dimensions and margins.
    /// Use the returned <see cref="PdfTextFlow"/> to set font, alignment, and write wrapped text,
    /// then call <see cref="AddTextFlow"/> to render it on the page.
    /// </summary>
    /// <returns>A new <see cref="PdfTextFlow"/> instance that must be disposed after use.</returns>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If native creation fails.</exception>
    public PdfTextFlow CreateTextFlow()
    {
        ThrowIfDisposed();
        return new PdfTextFlow(this);
    }

    /// <summary>
    /// Adds a text flow's rendered operations to this page.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="textFlow">The text flow to add.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="textFlow"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage AddTextFlow(PdfTextFlow textFlow)
    {
        ArgumentNullException.ThrowIfNull(textFlow);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_add_text_flow(_handle, textFlow.Handle),
            "Failed to add text flow to page");
        return this;
    }

    // ── Graphics operations ───────────────────────────────────────────────────

    /// <summary>
    /// Sets the fill color using RGB components (each in range 0.0–1.0).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetFillColor(double r, double g, double b)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_fill_color_rgb(_handle, r, g, b),
            "Failed to set fill color");
        return this;
    }

    /// <summary>
    /// Sets the fill color using a gray value (0.0 = black, 1.0 = white).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetFillColorGray(double value)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_fill_color_gray(_handle, value),
            "Failed to set fill color (gray)");
        return this;
    }

    /// <summary>
    /// Sets the fill color using CMYK components (each in range 0.0–1.0).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetFillColorCmyk(double c, double m, double y, double k)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_fill_color_cmyk(_handle, c, m, y, k),
            "Failed to set fill color (CMYK)");
        return this;
    }

    /// <summary>
    /// Sets the stroke color using RGB components (each in range 0.0–1.0).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetStrokeColor(double r, double g, double b)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_stroke_color_rgb(_handle, r, g, b),
            "Failed to set stroke color");
        return this;
    }

    /// <summary>
    /// Sets the stroke color using a gray value (0.0 = black, 1.0 = white).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetStrokeColorGray(double value)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_stroke_color_gray(_handle, value),
            "Failed to set stroke color (gray)");
        return this;
    }

    /// <summary>
    /// Sets the stroke color using CMYK components (each in range 0.0–1.0).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetStrokeColorCmyk(double c, double m, double y, double k)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_stroke_color_cmyk(_handle, c, m, y, k),
            "Failed to set stroke color (CMYK)");
        return this;
    }

    /// <summary>
    /// Sets the stroke line width. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetLineWidth(double width)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_line_width(_handle, width),
            "Failed to set line width");
        return this;
    }

    /// <summary>
    /// Sets fill opacity (0.0 = transparent, 1.0 = opaque). Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetFillOpacity(double opacity)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_fill_opacity(_handle, opacity),
            "Failed to set fill opacity");
        return this;
    }

    /// <summary>
    /// Sets stroke opacity (0.0 = transparent, 1.0 = opaque). Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetStrokeOpacity(double opacity)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_stroke_opacity(_handle, opacity),
            "Failed to set stroke opacity");
        return this;
    }

    /// <summary>
    /// Adds a rectangle to the current path (does not paint automatically).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="x">Left edge in PDF points.</param>
    /// <param name="y">Bottom edge in PDF points.</param>
    /// <param name="width">Rectangle width in PDF points.</param>
    /// <param name="height">Rectangle height in PDF points.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage DrawRect(double x, double y, double width, double height)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_rect(_handle, x, y, width, height),
            "Failed to draw rect");
        return this;
    }

    /// <summary>
    /// Adds a circle to the current path (does not paint automatically).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="cx">Centre X in PDF points.</param>
    /// <param name="cy">Centre Y in PDF points.</param>
    /// <param name="radius">Radius in PDF points.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage DrawCircle(double cx, double cy, double radius)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_circle(_handle, cx, cy, radius),
            "Failed to draw circle");
        return this;
    }

    /// <summary>
    /// Moves the current drawing point to (x, y) without drawing a line.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage MoveTo(double x, double y)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_move_to(_handle, x, y),
            "Failed to move to point");
        return this;
    }

    /// <summary>
    /// Draws a straight line from the current point to (x, y).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage LineTo(double x, double y)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_line_to(_handle, x, y),
            "Failed to draw line");
        return this;
    }

    /// <summary>
    /// Draws a cubic Bezier curve from the current point using two control points and an endpoint.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="x1">First control point X.</param>
    /// <param name="y1">First control point Y.</param>
    /// <param name="x2">Second control point X.</param>
    /// <param name="y2">Second control point Y.</param>
    /// <param name="x3">Endpoint X.</param>
    /// <param name="y3">Endpoint Y.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage CurveTo(double x1, double y1, double x2, double y2, double x3, double y3)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_curve_to(_handle, x1, y1, x2, y2, x3, y3),
            "Failed to draw curve");
        return this;
    }

    /// <summary>
    /// Closes the current path by drawing a line back to its starting point.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage ClosePath()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_close_path(_handle),
            "Failed to close path");
        return this;
    }

    /// <summary>
    /// Fills the current path using the current fill color.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage Fill()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_fill(_handle),
            "Failed to fill path");
        return this;
    }

    /// <summary>
    /// Strokes the current path using the current stroke color.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage Stroke()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_stroke(_handle),
            "Failed to stroke path");
        return this;
    }

    /// <summary>
    /// Fills and then strokes the current path.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage FillAndStroke()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_fill_and_stroke(_handle),
            "Failed to fill and stroke path");
        return this;
    }

    // ── Line style (advanced) ────────────────────────────────────────────────

    /// <summary>
    /// Sets the line cap style for stroke endpoints. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="cap">The cap style to apply.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetLineCap(LineCap cap)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_line_cap(_handle, (NativeMethods.LineCap)(int)cap),
            "Failed to set line cap");
        return this;
    }

    /// <summary>
    /// Sets the line join style where path segments meet. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="join">The join style to apply.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetLineJoin(LineJoin join)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_line_join(_handle, (NativeMethods.LineJoin)(int)join),
            "Failed to set line join");
        return this;
    }

    /// <summary>
    /// Sets the miter limit for line joins. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="limit">The miter limit value (minimum 1.0).</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetMiterLimit(double limit)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_miter_limit(_handle, limit),
            "Failed to set miter limit");
        return this;
    }

    /// <summary>
    /// Sets a dash pattern for stroke operations. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="dashLength">Length of each dash in PDF points.</param>
    /// <param name="gapLength">Length of each gap in PDF points.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetDashPattern(double dashLength, double gapLength)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_dash_pattern(_handle, dashLength, gapLength),
            "Failed to set dash pattern");
        return this;
    }

    /// <summary>
    /// Resets the stroke to a solid line (removes any dash pattern).
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetLineSolid()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_line_solid(_handle),
            "Failed to set line solid");
        return this;
    }

    // ── Graphics state ───────────────────────────────────────────────────────

    /// <summary>
    /// Saves the current graphics state onto an internal stack.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SaveGraphicsState()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_save_state(_handle),
            "Failed to save graphics state");
        return this;
    }

    /// <summary>
    /// Restores the most recently saved graphics state.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage RestoreGraphicsState()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_restore_state(_handle),
            "Failed to restore graphics state");
        return this;
    }

    // ── Coordinate transforms ──────────────────────────────────────────────

    /// <summary>
    /// Translates the coordinate system by (tx, ty). Returns <c>this</c> for fluent chaining.
    /// </summary>
    public PdfPage Translate(double tx, double ty)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_translate(_handle, tx, ty),
            "Failed to translate coordinate system");
        return this;
    }

    /// <summary>
    /// Scales the coordinate system by (sx, sy). Returns <c>this</c> for fluent chaining.
    /// </summary>
    public PdfPage Scale(double sx, double sy)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_scale(_handle, sx, sy),
            "Failed to scale coordinate system");
        return this;
    }

    /// <summary>
    /// Rotates the coordinate system by the given angle in radians. Returns <c>this</c> for fluent chaining.
    /// </summary>
    public PdfPage RotateRadians(double angle)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_rotate_radians(_handle, angle),
            "Failed to rotate coordinate system");
        return this;
    }

    /// <summary>
    /// Rotates the coordinate system by the given angle in degrees. Returns <c>this</c> for fluent chaining.
    /// </summary>
    public PdfPage RotateDegrees(double degrees) => RotateRadians(degrees * Math.PI / 180.0);

    /// <summary>
    /// Applies a 6-element CTM transformation matrix [a b c d e f]. Returns <c>this</c> for fluent chaining.
    /// </summary>
    public PdfPage Transform(double a, double b, double c, double d, double e, double f)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_transform(_handle, a, b, c, d, e, f),
            "Failed to apply transformation matrix");
        return this;
    }

    // ── Clipping ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Sets a rectangular clipping region. All subsequent drawing is confined to this rectangle.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="x">Left edge in PDF points.</param>
    /// <param name="y">Bottom edge in PDF points.</param>
    /// <param name="width">Width in PDF points.</param>
    /// <param name="height">Height in PDF points.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage ClipRect(double x, double y, double width, double height)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_clip_rect(_handle, x, y, width, height),
            "Failed to set clipping rect");
        return this;
    }

    /// <summary>
    /// Sets a circular clipping region. All subsequent drawing is confined to this circle.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="cx">Centre X in PDF points.</param>
    /// <param name="cy">Centre Y in PDF points.</param>
    /// <param name="radius">Radius in PDF points.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage ClipCircle(double cx, double cy, double radius)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_clip_circle(_handle, cx, cy, radius),
            "Failed to set clipping circle");
        return this;
    }

    /// <summary>
    /// Clears all clipping regions. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage ClearClipping()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_clear_clipping(_handle),
            "Failed to clear clipping");
        return this;
    }

    // ── Shadings / gradients ───────────────────────────────────────────────────

    /// <summary>
    /// Registers an axial (linear) gradient shading on this page under
    /// <paramref name="name"/>. Paint it with <see cref="PaintShading"/>. The
    /// gradient runs along the line from (<paramref name="x1"/>, <paramref name="y1"/>)
    /// to (<paramref name="x2"/>, <paramref name="y2"/>). Returns <c>this</c>.
    /// </summary>
    /// <param name="name">Resource name used to reference the shading when painting.</param>
    /// <param name="x1">X of the gradient start point, in PDF points.</param>
    /// <param name="y1">Y of the gradient start point, in PDF points.</param>
    /// <param name="x2">X of the gradient end point, in PDF points.</param>
    /// <param name="y2">Y of the gradient end point, in PDF points.</param>
    /// <param name="stops">Color stops (at least two), ordered by position.</param>
    /// <param name="extendStart">Whether to extend the gradient before the start point.</param>
    /// <param name="extendEnd">Whether to extend the gradient beyond the end point.</param>
    /// <exception cref="ArgumentException">If <paramref name="name"/> is null/empty/whitespace or fewer than two stops are given.</exception>
    /// <exception cref="ArgumentNullException">If <paramref name="stops"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage AddAxialShading(
        string name,
        double x1,
        double y1,
        double x2,
        double y2,
        IEnumerable<GradientStop> stops,
        bool extendStart = false,
        bool extendEnd = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(stops);
        var stopList = ToStopPayload(stops);
        if (stopList.Count < 2)
            throw new ArgumentException("A gradient requires at least two stops", nameof(stops));
        string json = JsonSerializer.Serialize(new
        {
            kind = "axial",
            start = new[] { x1, y1 },
            end = new[] { x2, y2 },
            stops = stopList,
            extend_start = extendStart,
            extend_end = extendEnd,
        });
        return AddShading(name, json);
    }

    /// <summary>
    /// Registers a radial gradient shading on this page under
    /// <paramref name="name"/>. Paint it with <see cref="PaintShading"/>. The
    /// gradient interpolates between two circles. Returns <c>this</c>.
    /// </summary>
    /// <param name="name">Resource name used to reference the shading when painting.</param>
    /// <param name="startCenterX">X of the start circle center, in PDF points.</param>
    /// <param name="startCenterY">Y of the start circle center, in PDF points.</param>
    /// <param name="startRadius">Radius of the start circle, in PDF points.</param>
    /// <param name="endCenterX">X of the end circle center, in PDF points.</param>
    /// <param name="endCenterY">Y of the end circle center, in PDF points.</param>
    /// <param name="endRadius">Radius of the end circle, in PDF points.</param>
    /// <param name="stops">Color stops (at least two), ordered by position.</param>
    /// <param name="extendStart">Whether to extend the gradient before the start circle.</param>
    /// <param name="extendEnd">Whether to extend the gradient beyond the end circle.</param>
    /// <exception cref="ArgumentException">If <paramref name="name"/> is null/empty/whitespace or fewer than two stops are given.</exception>
    /// <exception cref="ArgumentNullException">If <paramref name="stops"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage AddRadialShading(
        string name,
        double startCenterX,
        double startCenterY,
        double startRadius,
        double endCenterX,
        double endCenterY,
        double endRadius,
        IEnumerable<GradientStop> stops,
        bool extendStart = false,
        bool extendEnd = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(stops);
        var stopList = ToStopPayload(stops);
        if (stopList.Count < 2)
            throw new ArgumentException("A gradient requires at least two stops", nameof(stops));
        string json = JsonSerializer.Serialize(new
        {
            kind = "radial",
            start_center = new[] { startCenterX, startCenterY },
            start_radius = startRadius,
            end_center = new[] { endCenterX, endCenterY },
            end_radius = endRadius,
            stops = stopList,
            extend_start = extendStart,
            extend_end = extendEnd,
        });
        return AddShading(name, json);
    }

    /// <summary>Registers an exact conic (angular) gradient.</summary>
    public PdfPage AddConicShading(
        string name, double centerX, double centerY,
        double minX, double maxX, double minY, double maxY,
        IEnumerable<GradientStop> stops, double[]? matrix = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(stops);
        if (matrix is not null && matrix.Length != 6)
            throw new ArgumentException("A shading matrix must contain six values", nameof(matrix));
        ValidateFinite(centerX, centerY, minX, maxX, minY, maxY);
        if (minX >= maxX || minY >= maxY)
            throw new ArgumentException("Conic shading bounds must have min < max");
        if (matrix is not null && matrix.Any(value => !double.IsFinite(value)))
            throw new ArgumentException("A shading matrix must contain only finite values", nameof(matrix));
        var stopList = ToStopPayload(stops);
        if (stopList.Count < 2)
            throw new ArgumentException("A conic gradient requires at least two stops", nameof(stops));
        return AddShading(name, JsonSerializer.Serialize(new
        {
            kind = "conic",
            center = new[] { centerX, centerY },
            domain = new[] { minX, maxX, minY, maxY },
            matrix,
            stops = stopList
        }));
    }

    /// <summary>Registers a Type 4 free-form Gouraud triangle mesh.</summary>
    public PdfPage AddGouraudMeshShading(
        string name, IEnumerable<GouraudVertex> vertices,
        double minX, double maxX, double minY, double maxY,
        byte bitsPerCoordinate = 16, byte bitsPerComponent = 8, byte bitsPerFlag = 8)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(vertices);
        ValidateFinite(minX, maxX, minY, maxY);
        if (minX >= maxX || minY >= maxY)
            throw new ArgumentException("Mesh decode bounds must have min < max");
        if (bitsPerCoordinate is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32))
            throw new ArgumentOutOfRangeException(nameof(bitsPerCoordinate));
        if (bitsPerComponent is not (1 or 2 or 4 or 8 or 12 or 16))
            throw new ArgumentOutOfRangeException(nameof(bitsPerComponent));
        if (bitsPerFlag is not (2 or 4 or 8))
            throw new ArgumentOutOfRangeException(nameof(bitsPerFlag));
        var verticesList = vertices.ToList();
        if (verticesList.Count < 3)
            throw new ArgumentException("A mesh requires at least three vertices", nameof(vertices));
        if (verticesList[0].Flag != 0 || verticesList.Any(v => v.Flag > 2))
            throw new ArgumentException("The first mesh flag must be 0 and all flags must be in [0,2]", nameof(vertices));
        foreach (var vertex in verticesList)
        {
            ValidateFinite(vertex.X, vertex.Y, vertex.Red, vertex.Green, vertex.Blue);
            if (!IsUnit(vertex.Red) || !IsUnit(vertex.Green) || !IsUnit(vertex.Blue))
                throw new ArgumentOutOfRangeException(nameof(vertices), "Mesh colors must be in [0,1]");
        }
        var vertexList = verticesList.Select(v => new
        {
            flag = v.Flag,
            x = v.X,
            y = v.Y,
            color = new[] { v.Red, v.Green, v.Blue }
        }).ToList();
        return AddShading(name, JsonSerializer.Serialize(new
        {
            kind = "mesh",
            color_space = "DeviceRGB",
            decode = new[] { minX, maxX, minY, maxY, 0d, 1d, 0d, 1d, 0d, 1d },
            vertices = vertexList,
            bits_per_coordinate = bitsPerCoordinate,
            bits_per_component = bitsPerComponent,
            bits_per_flag = bitsPerFlag,
            stops = Array.Empty<object>()
        }));
    }

    /// <summary>
    /// Paints a previously registered shading with the <c>sh</c> operator,
    /// filling the current clip region (the whole page if unclipped). To bound
    /// a gradient, wrap the call: <c>SaveGraphicsState().ClipRect(..).PaintShading(name).RestoreGraphicsState()</c>.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="name">Name of a shading registered via <see cref="AddAxialShading"/> or <see cref="AddRadialShading"/>.</param>
    /// <exception cref="ArgumentException">If <paramref name="name"/> is null/empty/whitespace.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage PaintShading(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_paint_shading(_handle, name),
            "Failed to paint shading");
        return this;
    }

    /// <summary>
    /// Ends the current path without filling or stroking (the <c>n</c> operator).
    /// Used to terminate a manually constructed clipping path before painting.
    /// For rectangular clips, prefer <see cref="ClipRect"/>. Returns <c>this</c>.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage EndPath()
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_end_path(_handle),
            "Failed to end path");
        return this;
    }

    private PdfPage AddShading(string name, string json)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_add_shading_json(_handle, name, json),
            $"Failed to add shading '{name}'");
        return this;
    }

    private static List<object> ToStopPayload(IEnumerable<GradientStop> stops) =>
        stops.Select(s =>
        {
            ValidateFinite(s.Position, s.Red, s.Green, s.Blue);
            if (!IsUnit(s.Position) || !IsUnit(s.Red) || !IsUnit(s.Green) || !IsUnit(s.Blue))
                throw new ArgumentOutOfRangeException(nameof(stops), "Gradient positions and colors must be in [0,1]");
            return (object)new
            {
                position = s.Position,
                color = new[] { s.Red, s.Green, s.Blue },
            };
        }).ToList();

    private static bool IsUnit(double value) => value is >= 0 and <= 1;

    private static void ValidateFinite(params double[] values)
    {
        if (values.Any(value => !double.IsFinite(value)))
            throw new ArgumentOutOfRangeException(nameof(values), "Shading values must be finite");
    }

    // ── Blend mode ───────────────────────────────────────────────────────────

    /// <summary>
    /// Sets the blend mode for compositing overlapping elements.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="mode">The blend mode to apply.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetBlendMode(BlendMode mode)
    {
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_blend_mode(_handle, (NativeMethods.BlendMode)(int)mode),
            "Failed to set blend mode");
        return this;
    }

    // ── Table operations ──────────────────────────────────────────────────

    /// <summary>
    /// Builds and renders a table on this page. The table is consumed by this call.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="table">The table to render. It cannot be used after this call.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="table"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage AddTable(PdfTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        ThrowIfDisposed();
        var builderHandle = table.ConsumeHandle();
        ThrowIfError(
            NativeMethods.oxidize_page_add_table(_handle, builderHandle),
            "Failed to add table to page");
        return this;
    }

    // ── Header/Footer operations ─────────────────────────────────────────

    /// <summary>
    /// Sets a header on this page with the specified content, font, and size.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="content">The header text content.</param>
    /// <param name="font">The font to use.</param>
    /// <param name="size">Font size in PDF points.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="content"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetHeader(string content, StandardFont font, double size)
    {
        ArgumentNullException.ThrowIfNull(content);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_header(_handle, content, (NativeMethods.StandardFont)(int)font, size),
            "Failed to set header");
        return this;
    }

    /// <summary>
    /// Sets a footer on this page with the specified content, font, and size.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="content">The footer text content.</param>
    /// <param name="font">The font to use.</param>
    /// <param name="size">Font size in PDF points.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="content"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage SetFooter(string content, StandardFont font, double size)
    {
        ArgumentNullException.ThrowIfNull(content);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_footer(_handle, content, (NativeMethods.StandardFont)(int)font, size),
            "Failed to set footer");
        return this;
    }

    // ── List operations ──────────────────────────────────────────────────

    /// <summary>
    /// Adds an ordered (numbered) list to this page.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="items">The list item texts.</param>
    /// <param name="x">Left edge in PDF points.</param>
    /// <param name="y">Top edge in PDF points.</param>
    /// <param name="style">The numbering style.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="items"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage AddOrderedList(string[] items, double x, double y, OrderedListStyle style = OrderedListStyle.Decimal)
    {
        ArgumentNullException.ThrowIfNull(items);
        ThrowIfDisposed();
        var itemsJson = System.Text.Json.JsonSerializer.Serialize(items);
        ThrowIfError(
            NativeMethods.oxidize_page_add_ordered_list(_handle, itemsJson, x, y, (NativeMethods.OrderedListStyle)(int)style),
            "Failed to add ordered list");
        return this;
    }

    /// <summary>
    /// Adds an unordered (bulleted) list to this page.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="items">The list item texts.</param>
    /// <param name="x">Left edge in PDF points.</param>
    /// <param name="y">Top edge in PDF points.</param>
    /// <param name="style">The bullet style.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="items"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage AddUnorderedList(string[] items, double x, double y, BulletStyle style = BulletStyle.Disc)
    {
        ArgumentNullException.ThrowIfNull(items);
        ThrowIfDisposed();
        var itemsJson = System.Text.Json.JsonSerializer.Serialize(items);
        ThrowIfError(
            NativeMethods.oxidize_page_add_unordered_list(_handle, itemsJson, x, y, (NativeMethods.BulletStyle)(int)style),
            "Failed to add unordered list");
        return this;
    }

    // ── Image operations ────────────────────────────────────────────────────

    /// <summary>
    /// Registers an image on this page by name. The image is cloned internally.
    /// Use <see cref="DrawImage"/> to render it at a specific position.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="name">A unique name to identify the image on this page.</param>
    /// <param name="image">The image to register.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="name"/> or <paramref name="image"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage AddImage(string name, PdfImage image)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(image);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_add_image(_handle, name, image.Handle),
            "Failed to add image to page");
        return this;
    }

    /// <summary>
    /// Draws a previously registered image at the specified position and dimensions.
    /// Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="name">The name used when registering the image via <see cref="AddImage"/>.</param>
    /// <param name="x">Left edge in PDF points.</param>
    /// <param name="y">Bottom edge in PDF points.</param>
    /// <param name="width">Display width in PDF points.</param>
    /// <param name="height">Display height in PDF points.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="name"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails (e.g. image name not found).</exception>
    public PdfPage DrawImage(string name, double x, double y, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(name);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_draw_image(_handle, name, x, y, width, height),
            "Failed to draw image");
        return this;
    }

    /// <summary>
    /// Draws a previously registered image through the graphics context (GFX-023),
    /// bracketed by <c>q</c>/<c>Q</c> with a placement matrix and an optional luminosity
    /// soft mask. When <paramref name="maskName"/> is given, the image is masked by the
    /// Form XObject registered under that name (its alpha/luminosity becomes the mask);
    /// the writer resolves it to an indirect <c>/SMask /G</c> reference.
    /// </summary>
    /// <param name="imageName">Name the image was registered under via <see cref="AddImage"/>.</param>
    /// <param name="x">Left edge in PDF points.</param>
    /// <param name="y">Bottom edge in PDF points.</param>
    /// <param name="width">Display width in PDF points.</param>
    /// <param name="height">Display height in PDF points.</param>
    /// <param name="maskName">
    /// Name of a Form XObject (registered via <see cref="AddFormXObject"/>) to use as the
    /// soft-mask source, or null for no mask. Must be registered before the document is saved.
    /// </param>
    /// <exception cref="ArgumentNullException">If <paramref name="imageName"/> is null.</exception>
    public PdfPage DrawImageWithTransparency(
        string imageName, double x, double y, double width, double height, string? maskName = null)
    {
        ArgumentNullException.ThrowIfNull(imageName);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_draw_image_with_transparency(
                _handle, imageName, x, y, width, height, maskName),
            "Failed to draw image with transparency");
        return this;
    }

    // ── IDisposable ───────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public void Dispose()
    {
        // SafeHandle releases the native handle exactly once, atomically,
        // even under concurrent Dispose or finalization (issue #54).
        _safeHandle.Dispose();
    }

    // ── Form widgets (AcroForm write-path) ─────────────────────────────────────

    /// <summary>
    /// Places the widget annotation for an AcroForm field on this page, using
    /// the rectangle supplied when the field was created. Must be called before
    /// the page is added to its document. Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="field">A field reference returned by one of the
    /// <see cref="PdfDocument"/> <c>Add*</c> form factories.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage AddFormWidget(FormFieldRef field) =>
        AddFormWidget(field, field.X1, field.Y1, field.X2, field.Y2);

    /// <summary>
    /// Places a widget annotation for an AcroForm field at an explicit rectangle,
    /// linked to the field via <c>/Parent</c>. Use this overload to add extra
    /// widgets for a single field (for example, the individual buttons of a
    /// radio group). Returns <c>this</c> for fluent chaining.
    /// </summary>
    /// <param name="field">A field reference returned by a <see cref="PdfDocument"/> form factory.</param>
    /// <param name="x1">Lower-left X of the widget rectangle, in PDF points.</param>
    /// <param name="y1">Lower-left Y of the widget rectangle, in PDF points.</param>
    /// <param name="x2">Upper-right X of the widget rectangle, in PDF points.</param>
    /// <param name="y2">Upper-right Y of the widget rectangle, in PDF points.</param>
    /// <exception cref="ObjectDisposedException">If this page has been disposed.</exception>
    /// <exception cref="PdfExtractionException">If the native call fails.</exception>
    public PdfPage AddFormWidget(FormFieldRef field, double x1, double y1, double x2, double y2)
    {
        ThrowIfDisposed();
        string json = JsonSerializer.Serialize(new { rect = new[] { x1, y1, x2, y2 } });
        ThrowIfError(
            NativeMethods.oxidize_page_add_form_widget_json(_handle, json, field.ObjectNumber),
            "Failed to add form widget to page");
        return this;
    }

    // ── Annotations ──────────────────────────────────────────────────────────

    /// <summary>Add a URI link annotation.</summary>
    public PdfPage AddLinkUri(double x, double y, double width, double height, string uri)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(uri);
        ThrowIfError(NativeMethods.oxidize_page_add_link_uri(_handle, x, y, width, height, uri),
            "Failed to add link URI annotation");
        return this;
    }

    /// <summary>Add a GoTo-page link annotation (named destination).</summary>
    public PdfPage AddLinkGoToPage(double x, double y, double width, double height, int targetPage)
    {
        ThrowIfDisposed();
        if (targetPage < 1)
            throw new ArgumentOutOfRangeException(nameof(targetPage), targetPage,
                "Target page must be 1 or greater (pages are 1-based).");
        ThrowIfError(NativeMethods.oxidize_page_add_link_goto(_handle, x, y, width, height, (uint)targetPage),
            "Failed to add GoTo link annotation");
        return this;
    }

    /// <summary>Add a highlight markup annotation.</summary>
    /// <remarks>Color components r, g, b must be in the range [0.0, 1.0].</remarks>
    public PdfPage AddHighlight(double x, double y, double width, double height,
        double r = 1.0, double g = 1.0, double b = 0.0)
    {
        ThrowIfDisposed();
        ThrowIfError(NativeMethods.oxidize_page_add_highlight(_handle, x, y, width, height, r, g, b),
            "Failed to add highlight annotation");
        return this;
    }

    /// <summary>Add an underline markup annotation.</summary>
    public PdfPage AddUnderline(double x, double y, double width, double height)
    {
        ThrowIfDisposed();
        ThrowIfError(NativeMethods.oxidize_page_add_underline(_handle, x, y, width, height),
            "Failed to add underline annotation");
        return this;
    }

    /// <summary>Add a strikeout markup annotation.</summary>
    public PdfPage AddStrikeOut(double x, double y, double width, double height)
    {
        ThrowIfDisposed();
        ThrowIfError(NativeMethods.oxidize_page_add_strikeout(_handle, x, y, width, height),
            "Failed to add strikeout annotation");
        return this;
    }

    /// <summary>Add a text note (sticky note) annotation.</summary>
    public PdfPage AddTextNote(double x, double y, string contents,
        TextNoteIcon icon = TextNoteIcon.Note, bool open = false)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(contents);
        ThrowIfError(NativeMethods.oxidize_page_add_text_note(_handle, x, y, contents, (NativeMethods.TextAnnotationIcon)icon, open),
            "Failed to add text note annotation");
        return this;
    }

    /// <summary>Add a standard stamp annotation.</summary>
    public PdfPage AddStamp(double x, double y, double width, double height, StampType stamp)
    {
        ThrowIfDisposed();
        ThrowIfError(NativeMethods.oxidize_page_add_stamp(_handle, x, y, width, height, (NativeMethods.StampNameFFI)stamp, null),
            "Failed to add stamp annotation");
        return this;
    }

    /// <summary>Add a custom stamp annotation.</summary>
    public PdfPage AddCustomStamp(double x, double y, double width, double height, string customName)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(customName);
        ThrowIfError(NativeMethods.oxidize_page_add_stamp(_handle, x, y, width, height,
            NativeMethods.StampNameFFI.Custom, customName),
            "Failed to add custom stamp annotation");
        return this;
    }

    /// <summary>Add a line annotation.</summary>
    /// <remarks>Color components r, g, b must be in the range [0.0, 1.0].</remarks>
    public PdfPage AddAnnotationLine(double x1, double y1, double x2, double y2,
        double r = 0.0, double g = 0.0, double b = 0.0)
    {
        ThrowIfDisposed();
        ThrowIfError(NativeMethods.oxidize_page_add_annotation_line(_handle, x1, y1, x2, y2, r, g, b),
            "Failed to add line annotation");
        return this;
    }

    /// <summary>Add a rectangle annotation.</summary>
    /// <remarks>Color components (stroke and fill) must be in the range [0.0, 1.0].</remarks>
    public PdfPage AddAnnotationRect(double x, double y, double width, double height,
        double strokeR = 0.0, double strokeG = 0.0, double strokeB = 0.0,
        double? fillR = null, double? fillG = null, double? fillB = null)
    {
        ThrowIfDisposed();
        bool hasFill = fillR.HasValue && fillG.HasValue && fillB.HasValue;
        ThrowIfError(NativeMethods.oxidize_page_add_annotation_rect(_handle, x, y, width, height,
            strokeR, strokeG, strokeB, fillR ?? 0, fillG ?? 0, fillB ?? 0, hasFill),
            "Failed to add rectangle annotation");
        return this;
    }

    /// <summary>Add a circle annotation.</summary>
    /// <remarks>Color components (stroke and fill) must be in the range [0.0, 1.0].</remarks>
    public PdfPage AddAnnotationCircle(double x, double y, double width, double height,
        double strokeR = 0.0, double strokeG = 0.0, double strokeB = 0.0,
        double? fillR = null, double? fillG = null, double? fillB = null)
    {
        ThrowIfDisposed();
        bool hasFill = fillR.HasValue && fillG.HasValue && fillB.HasValue;
        ThrowIfError(NativeMethods.oxidize_page_add_annotation_circle(_handle, x, y, width, height,
            strokeR, strokeG, strokeB, fillR ?? 0, fillG ?? 0, fillB ?? 0, hasFill),
            "Failed to add circle annotation");
        return this;
    }

    // ── Calibrated color spaces ───────────────────────────────────────────────

    /// <summary>Sets fill color using a calibrated color space (hardcoded name).
    /// Mirrors python <c>page.set_fill_color_calibrated(color)</c>.</summary>
    public PdfPage SetFillColorCalibrated(Graphics.CalibratedColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        ThrowIfDisposed();
        return color.IsCalGray
            ? SetFillColorCalGray(color.GrayValue, color.GrayColorSpace!)
            : SetFillColorCalRgb(color.RgbValues![0], color.RgbValues[1], color.RgbValues[2], color.RgbColorSpace!);
    }

    /// <summary>Sets stroke color using a calibrated color space (hardcoded name).
    /// Mirrors python <c>page.set_stroke_color_calibrated(color)</c>.</summary>
    public PdfPage SetStrokeColorCalibrated(Graphics.CalibratedColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        ThrowIfDisposed();
        return color.IsCalGray
            ? SetStrokeColorCalGray(color.GrayValue, color.GrayColorSpace!)
            : SetStrokeColorCalRgb(color.RgbValues![0], color.RgbValues[1], color.RgbValues[2], color.RgbColorSpace!);
    }

    /// <summary>Sets fill color using a calibrated gray (CalGray) color space (hardcoded name "CalGray1").</summary>
    /// <remarks>This emits a reference to the default resource slot (<c>CalGray1</c>) without registering it in the page resource dictionary, so the resulting page is not self-contained. For a spec-valid standalone result, register the space with <see cref="AddColorSpace"/> and draw with the corresponding <c>*Named</c> method.</remarks>
    public PdfPage SetFillColorCalGray(double value, Graphics.CalGrayColorSpace colorSpace)
    {
        ArgumentNullException.ThrowIfNull(colorSpace);
        ThrowIfDisposed();
        colorSpace.Validate();
        ThrowIfError(NativeMethods.oxidize_page_set_fill_color_cal_gray(
            _handle, value,
            colorSpace.WhitePoint[0], colorSpace.WhitePoint[1], colorSpace.WhitePoint[2],
            colorSpace.BlackPoint[0], colorSpace.BlackPoint[1], colorSpace.BlackPoint[2],
            colorSpace.Gamma), "Failed to set fill color (CalGray)");
        return this;
    }

    /// <summary>Sets stroke color using a calibrated gray (CalGray) color space (hardcoded name "CalGray1").</summary>
    /// <remarks>This emits a reference to the default resource slot (<c>CalGray1</c>) without registering it in the page resource dictionary, so the resulting page is not self-contained. For a spec-valid standalone result, register the space with <see cref="AddColorSpace"/> and draw with the corresponding <c>*Named</c> method.</remarks>
    public PdfPage SetStrokeColorCalGray(double value, Graphics.CalGrayColorSpace colorSpace)
    {
        ArgumentNullException.ThrowIfNull(colorSpace);
        ThrowIfDisposed();
        colorSpace.Validate();
        ThrowIfError(NativeMethods.oxidize_page_set_stroke_color_cal_gray(
            _handle, value,
            colorSpace.WhitePoint[0], colorSpace.WhitePoint[1], colorSpace.WhitePoint[2],
            colorSpace.BlackPoint[0], colorSpace.BlackPoint[1], colorSpace.BlackPoint[2],
            colorSpace.Gamma), "Failed to set stroke color (CalGray)");
        return this;
    }

    /// <summary>Sets fill color using a calibrated RGB (CalRGB) color space (hardcoded name "CalRGB1").</summary>
    /// <remarks>This emits a reference to the default resource slot (<c>CalRGB1</c>) without registering it in the page resource dictionary, so the resulting page is not self-contained. For a spec-valid standalone result, register the space with <see cref="AddColorSpace"/> and draw with the corresponding <c>*Named</c> method.</remarks>
    public PdfPage SetFillColorCalRgb(double r, double g, double b, Graphics.CalRgbColorSpace colorSpace)
    {
        ArgumentNullException.ThrowIfNull(colorSpace);
        ThrowIfDisposed();
        colorSpace.Validate();
        ThrowIfError(NativeMethods.oxidize_page_set_fill_color_cal_rgb(
            _handle, r, g, b,
            colorSpace.WhitePoint[0], colorSpace.WhitePoint[1], colorSpace.WhitePoint[2],
            colorSpace.BlackPoint[0], colorSpace.BlackPoint[1], colorSpace.BlackPoint[2],
            colorSpace.Gamma.R, colorSpace.Gamma.G, colorSpace.Gamma.B,
            colorSpace.Matrix[0], colorSpace.Matrix[1], colorSpace.Matrix[2],
            colorSpace.Matrix[3], colorSpace.Matrix[4], colorSpace.Matrix[5],
            colorSpace.Matrix[6], colorSpace.Matrix[7], colorSpace.Matrix[8]),
            "Failed to set fill color (CalRGB)");
        return this;
    }

    /// <summary>Sets stroke color using a calibrated RGB (CalRGB) color space (hardcoded name "CalRGB1").</summary>
    /// <remarks>This emits a reference to the default resource slot (<c>CalRGB1</c>) without registering it in the page resource dictionary, so the resulting page is not self-contained. For a spec-valid standalone result, register the space with <see cref="AddColorSpace"/> and draw with the corresponding <c>*Named</c> method.</remarks>
    public PdfPage SetStrokeColorCalRgb(double r, double g, double b, Graphics.CalRgbColorSpace colorSpace)
    {
        ArgumentNullException.ThrowIfNull(colorSpace);
        ThrowIfDisposed();
        colorSpace.Validate();
        ThrowIfError(NativeMethods.oxidize_page_set_stroke_color_cal_rgb(
            _handle, r, g, b,
            colorSpace.WhitePoint[0], colorSpace.WhitePoint[1], colorSpace.WhitePoint[2],
            colorSpace.BlackPoint[0], colorSpace.BlackPoint[1], colorSpace.BlackPoint[2],
            colorSpace.Gamma.R, colorSpace.Gamma.G, colorSpace.Gamma.B,
            colorSpace.Matrix[0], colorSpace.Matrix[1], colorSpace.Matrix[2],
            colorSpace.Matrix[3], colorSpace.Matrix[4], colorSpace.Matrix[5],
            colorSpace.Matrix[6], colorSpace.Matrix[7], colorSpace.Matrix[8]),
            "Failed to set stroke color (CalRGB)");
        return this;
    }

    /// <summary>Sets fill color using L*a*b* (hardcoded name "Lab1").
    /// Mirrors python <c>page.set_fill_color_lab(color)</c>.</summary>
    /// <remarks>This emits a reference to the default resource slot (<c>Lab1</c>) without registering it in the page resource dictionary, so the resulting page is not self-contained. For a spec-valid standalone result, register the space with <see cref="AddColorSpace"/> and draw with the corresponding <c>*Named</c> method.</remarks>
    public PdfPage SetFillColorLab(Graphics.LabColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        ThrowIfDisposed();
        color.ColorSpace.Validate();
        ThrowIfError(NativeMethods.oxidize_page_set_fill_color_lab(
            _handle, color.L, color.A, color.B,
            color.ColorSpace.WhitePoint[0], color.ColorSpace.WhitePoint[1], color.ColorSpace.WhitePoint[2],
            color.ColorSpace.BlackPoint[0], color.ColorSpace.BlackPoint[1], color.ColorSpace.BlackPoint[2],
            color.ColorSpace.Range[0], color.ColorSpace.Range[1],
            color.ColorSpace.Range[2], color.ColorSpace.Range[3]),
            "Failed to set fill color (Lab)");
        return this;
    }

    /// <summary>Sets stroke color using L*a*b* (hardcoded name "Lab1").
    /// Mirrors python <c>page.set_stroke_color_lab(color)</c>.</summary>
    /// <remarks>This emits a reference to the default resource slot (<c>Lab1</c>) without registering it in the page resource dictionary, so the resulting page is not self-contained. For a spec-valid standalone result, register the space with <see cref="AddColorSpace"/> and draw with the corresponding <c>*Named</c> method.</remarks>
    public PdfPage SetStrokeColorLab(Graphics.LabColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        ThrowIfDisposed();
        color.ColorSpace.Validate();
        ThrowIfError(NativeMethods.oxidize_page_set_stroke_color_lab(
            _handle, color.L, color.A, color.B,
            color.ColorSpace.WhitePoint[0], color.ColorSpace.WhitePoint[1], color.ColorSpace.WhitePoint[2],
            color.ColorSpace.BlackPoint[0], color.ColorSpace.BlackPoint[1], color.ColorSpace.BlackPoint[2],
            color.ColorSpace.Range[0], color.ColorSpace.Range[1],
            color.ColorSpace.Range[2], color.ColorSpace.Range[3]),
            "Failed to set stroke color (Lab)");
        return this;
    }

    // ── Named variants + registration ─────────────────────────────────────────

    /// <summary>Registers a color space under <paramref name="name"/> on this page.
    /// Required before calling the *Named draw methods.
    /// Mirrors python <c>page.add_color_space(name, cs)</c>.</summary>
    public PdfPage AddColorSpace(string name, Graphics.PageColorSpace colorSpace)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(colorSpace);
        ThrowIfDisposed();
        int result = colorSpace.Kind switch
        {
            Graphics.PageColorSpaceKind.CalGray => NativeMethods.oxidize_page_add_color_space_cal_gray(
                _handle, name,
                colorSpace.CalGrayCs!.WhitePoint[0], colorSpace.CalGrayCs.WhitePoint[1], colorSpace.CalGrayCs.WhitePoint[2],
                colorSpace.CalGrayCs.BlackPoint[0], colorSpace.CalGrayCs.BlackPoint[1], colorSpace.CalGrayCs.BlackPoint[2],
                colorSpace.CalGrayCs.Gamma),
            Graphics.PageColorSpaceKind.CalRgb => NativeMethods.oxidize_page_add_color_space_cal_rgb(
                _handle, name,
                colorSpace.CalRgbCs!.WhitePoint[0], colorSpace.CalRgbCs.WhitePoint[1], colorSpace.CalRgbCs.WhitePoint[2],
                colorSpace.CalRgbCs.BlackPoint[0], colorSpace.CalRgbCs.BlackPoint[1], colorSpace.CalRgbCs.BlackPoint[2],
                colorSpace.CalRgbCs.Gamma.R, colorSpace.CalRgbCs.Gamma.G, colorSpace.CalRgbCs.Gamma.B,
                colorSpace.CalRgbCs.Matrix[0], colorSpace.CalRgbCs.Matrix[1], colorSpace.CalRgbCs.Matrix[2],
                colorSpace.CalRgbCs.Matrix[3], colorSpace.CalRgbCs.Matrix[4], colorSpace.CalRgbCs.Matrix[5],
                colorSpace.CalRgbCs.Matrix[6], colorSpace.CalRgbCs.Matrix[7], colorSpace.CalRgbCs.Matrix[8]),
            Graphics.PageColorSpaceKind.Lab => NativeMethods.oxidize_page_add_color_space_lab(
                _handle, name,
                colorSpace.LabCs!.WhitePoint[0], colorSpace.LabCs.WhitePoint[1], colorSpace.LabCs.WhitePoint[2],
                colorSpace.LabCs.BlackPoint[0], colorSpace.LabCs.BlackPoint[1], colorSpace.LabCs.BlackPoint[2],
                colorSpace.LabCs.Range[0], colorSpace.LabCs.Range[1],
                colorSpace.LabCs.Range[2], colorSpace.LabCs.Range[3]),
            Graphics.PageColorSpaceKind.IccBased => NativeMethods.oxidize_page_add_color_space_icc_based(
                _handle, name, colorSpace.IccN, colorSpace.IccAlternate!),
            _ => throw new ArgumentException($"Unsupported PageColorSpace kind: {colorSpace.Kind}", nameof(colorSpace)),
        };
        ThrowIfError(result, $"Failed to register color space '{name}'");
        return this;
    }

    /// <summary>Sets fill color using a named calibrated color space.
    /// Mirrors python <c>page.set_fill_color_calibrated_named(name, color)</c>.</summary>
    public PdfPage SetFillColorCalibratedNamed(string name, Graphics.CalibratedColor color)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(color);
        ThrowIfDisposed();
        int result;
        if (color.IsCalGray)
        {
            color.GrayColorSpace!.Validate();
            result = NativeMethods.oxidize_page_set_fill_color_cal_gray_named(
                _handle, name, color.GrayValue,
                color.GrayColorSpace.WhitePoint[0], color.GrayColorSpace.WhitePoint[1], color.GrayColorSpace.WhitePoint[2],
                color.GrayColorSpace.BlackPoint[0], color.GrayColorSpace.BlackPoint[1], color.GrayColorSpace.BlackPoint[2],
                color.GrayColorSpace.Gamma);
        }
        else
        {
            color.RgbColorSpace!.Validate();
            result = NativeMethods.oxidize_page_set_fill_color_cal_rgb_named(
                _handle, name,
                color.RgbValues![0], color.RgbValues[1], color.RgbValues[2],
                color.RgbColorSpace.WhitePoint[0], color.RgbColorSpace.WhitePoint[1], color.RgbColorSpace.WhitePoint[2],
                color.RgbColorSpace.BlackPoint[0], color.RgbColorSpace.BlackPoint[1], color.RgbColorSpace.BlackPoint[2],
                color.RgbColorSpace.Gamma.R, color.RgbColorSpace.Gamma.G, color.RgbColorSpace.Gamma.B,
                color.RgbColorSpace.Matrix[0], color.RgbColorSpace.Matrix[1], color.RgbColorSpace.Matrix[2],
                color.RgbColorSpace.Matrix[3], color.RgbColorSpace.Matrix[4], color.RgbColorSpace.Matrix[5],
                color.RgbColorSpace.Matrix[6], color.RgbColorSpace.Matrix[7], color.RgbColorSpace.Matrix[8]);
        }
        ThrowIfError(result, $"Failed to set fill color calibrated named '{name}'");
        return this;
    }

    /// <summary>Sets stroke color using a named calibrated color space.
    /// Mirrors python <c>page.set_stroke_color_calibrated_named(name, color)</c>.</summary>
    public PdfPage SetStrokeColorCalibratedNamed(string name, Graphics.CalibratedColor color)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(color);
        ThrowIfDisposed();
        int result;
        if (color.IsCalGray)
        {
            color.GrayColorSpace!.Validate();
            result = NativeMethods.oxidize_page_set_stroke_color_cal_gray_named(
                _handle, name, color.GrayValue,
                color.GrayColorSpace.WhitePoint[0], color.GrayColorSpace.WhitePoint[1], color.GrayColorSpace.WhitePoint[2],
                color.GrayColorSpace.BlackPoint[0], color.GrayColorSpace.BlackPoint[1], color.GrayColorSpace.BlackPoint[2],
                color.GrayColorSpace.Gamma);
        }
        else
        {
            color.RgbColorSpace!.Validate();
            result = NativeMethods.oxidize_page_set_stroke_color_cal_rgb_named(
                _handle, name,
                color.RgbValues![0], color.RgbValues[1], color.RgbValues[2],
                color.RgbColorSpace.WhitePoint[0], color.RgbColorSpace.WhitePoint[1], color.RgbColorSpace.WhitePoint[2],
                color.RgbColorSpace.BlackPoint[0], color.RgbColorSpace.BlackPoint[1], color.RgbColorSpace.BlackPoint[2],
                color.RgbColorSpace.Gamma.R, color.RgbColorSpace.Gamma.G, color.RgbColorSpace.Gamma.B,
                color.RgbColorSpace.Matrix[0], color.RgbColorSpace.Matrix[1], color.RgbColorSpace.Matrix[2],
                color.RgbColorSpace.Matrix[3], color.RgbColorSpace.Matrix[4], color.RgbColorSpace.Matrix[5],
                color.RgbColorSpace.Matrix[6], color.RgbColorSpace.Matrix[7], color.RgbColorSpace.Matrix[8]);
        }
        ThrowIfError(result, $"Failed to set stroke color calibrated named '{name}'");
        return this;
    }

    /// <summary>Sets fill color using a named Lab color space.
    /// Mirrors python <c>page.set_fill_color_lab_named(name, color)</c>.</summary>
    public PdfPage SetFillColorLabNamed(string name, Graphics.LabColor color)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(color);
        ThrowIfDisposed();
        color.ColorSpace.Validate();
        ThrowIfError(NativeMethods.oxidize_page_set_fill_color_lab_named(
            _handle, name, color.L, color.A, color.B,
            color.ColorSpace.WhitePoint[0], color.ColorSpace.WhitePoint[1], color.ColorSpace.WhitePoint[2],
            color.ColorSpace.BlackPoint[0], color.ColorSpace.BlackPoint[1], color.ColorSpace.BlackPoint[2],
            color.ColorSpace.Range[0], color.ColorSpace.Range[1],
            color.ColorSpace.Range[2], color.ColorSpace.Range[3]),
            $"Failed to set fill color Lab named '{name}'");
        return this;
    }

    /// <summary>Sets stroke color using a named Lab color space.
    /// Mirrors python <c>page.set_stroke_color_lab_named(name, color)</c>.</summary>
    public PdfPage SetStrokeColorLabNamed(string name, Graphics.LabColor color)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(color);
        ThrowIfDisposed();
        color.ColorSpace.Validate();
        ThrowIfError(NativeMethods.oxidize_page_set_stroke_color_lab_named(
            _handle, name, color.L, color.A, color.B,
            color.ColorSpace.WhitePoint[0], color.ColorSpace.WhitePoint[1], color.ColorSpace.WhitePoint[2],
            color.ColorSpace.BlackPoint[0], color.ColorSpace.BlackPoint[1], color.ColorSpace.BlackPoint[2],
            color.ColorSpace.Range[0], color.ColorSpace.Range[1],
            color.ColorSpace.Range[2], color.ColorSpace.Range[3]),
            $"Failed to set stroke color Lab named '{name}'");
        return this;
    }

    /// <summary>Sets fill color using an ICC color space registered under <paramref name="name"/>.
    /// <paramref name="components"/> must not be empty.
    /// Mirrors python <c>page.set_fill_color_icc(name, components)</c>.</summary>
    public unsafe PdfPage SetFillColorIcc(string name, double[] components)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(components);
        if (components.Length == 0)
            throw new ArgumentException("ICC fill color components must not be empty.", nameof(components));
        ThrowIfDisposed();
        fixed (double* ptr = components)
        {
            ThrowIfError(NativeMethods.oxidize_page_set_fill_color_icc(
                _handle, name, (IntPtr)ptr, (nuint)components.Length),
                $"Failed to set fill color ICC '{name}'");
        }
        return this;
    }

    /// <summary>Sets stroke color using an ICC color space registered under <paramref name="name"/>.
    /// <paramref name="components"/> must not be empty.
    /// Mirrors python <c>page.set_stroke_color_icc(name, components)</c>.</summary>
    public unsafe PdfPage SetStrokeColorIcc(string name, double[] components)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(components);
        if (components.Length == 0)
            throw new ArgumentException("ICC stroke color components must not be empty.", nameof(components));
        ThrowIfDisposed();
        fixed (double* ptr = components)
        {
            ThrowIfError(NativeMethods.oxidize_page_set_stroke_color_icc(
                _handle, name, (IntPtr)ptr, (nuint)components.Length),
                $"Failed to set stroke color ICC '{name}'");
        }
        return this;
    }

    /// <summary>
    /// Registers an embedded ICC profile color space under <paramref name="name"/>.
    /// This is a .NET superset not present in the Python bridge.
    /// Use <see cref="AddColorSpace"/> with <see cref="Graphics.PageColorSpace.IccBased"/> for the
    /// inline (no binary) variant that mirrors python.
    /// </summary>
    public unsafe PdfPage AddIccColorSpace(string name, Graphics.IccProfile profile)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(profile);
        ThrowIfDisposed();
        profile.Validate();
        int colorSpaceKind = (int)profile.ColorSpace;
        // Remap Lab sentinel (33) to upstream component count 3 for the native layer.
        // The native side maps 1=Gray, 3=Rgb, 4=Cmyk; Lab not separately handled — use Rgb count.
        if (colorSpaceKind == 33) colorSpaceKind = 3;
        fixed (byte* ptr = profile.Data)
        {
            ThrowIfError(NativeMethods.oxidize_page_add_icc_color_space(
                _handle, name, (IntPtr)ptr, (nuint)profile.Data.Length, colorSpaceKind),
                $"Failed to add ICC color space '{name}'");
        }
        return this;
    }

    // ── Tiling patterns (GFX-016) ─────────────────────────────────────────────

    /// <summary>
    /// Registers a tiling pattern (GFX-016) on this page. After registering, select it
    /// as the paint colour with <see cref="SetFillPattern"/> or <see cref="SetStrokePattern"/>.
    /// </summary>
    public unsafe PdfPage AddTilingPattern(Graphics.PdfTilingPattern pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ThrowIfDisposed();
        fixed (byte* contentPtr = pattern.ContentStream)
        fixed (double* matrixPtr = pattern.Matrix)
        {
            ThrowIfError(NativeMethods.oxidize_page_add_tiling_pattern(
                _handle,
                pattern.Name,
                (int)pattern.PaintType,
                (int)pattern.TilingType,
                pattern.BBoxX, pattern.BBoxY, pattern.BBoxWidth, pattern.BBoxHeight,
                pattern.XStep, pattern.YStep,
                (IntPtr)contentPtr, (nuint)pattern.ContentStream.Length,
                (IntPtr)matrixPtr),
                $"Failed to add tiling pattern '{pattern.Name}'");
        }
        return this;
    }

    /// <summary>Selects a registered tiling pattern as the fill colour (emits <c>/Pattern cs /name scn</c>).</summary>
    public PdfPage SetFillPattern(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_fill_pattern(_handle, name),
            $"Failed to set fill pattern '{name}'");
        return this;
    }

    /// <summary>Selects a registered tiling pattern as the stroke colour (emits <c>/Pattern CS /name SCN</c>).</summary>
    public PdfPage SetStrokePattern(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_set_stroke_pattern(_handle, name),
            $"Failed to set stroke pattern '{name}'");
        return this;
    }

    // ── Form XObjects (GFX-018) ───────────────────────────────────────────────

    /// <summary>
    /// Registers a reusable Form XObject (GFX-018) on this page under <paramref name="name"/>.
    /// After registering, paint it one or more times with <see cref="InvokeXObject"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="form"/> is null.</exception>
    public unsafe PdfPage AddFormXObject(string name, Graphics.PdfFormXObject form)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(form);
        ThrowIfDisposed();
        fixed (byte* contentPtr = form.Content)
        fixed (double* matrixPtr = form.Matrix)
        {
            ThrowIfError(NativeMethods.oxidize_page_add_form_xobject(
                _handle,
                name,
                form.X, form.Y, form.Width, form.Height,
                (IntPtr)contentPtr, (nuint)form.Content.Length,
                (IntPtr)matrixPtr,
                form.Group?.ColorSpace,
                form.Group is { Isolated: true } ? 1 : 0,
                form.Group is { Knockout: true } ? 1 : 0),
                $"Failed to add form XObject '{name}'");
        }
        return this;
    }

    /// <summary>Paints a registered Form XObject by emitting the <c>/name Do</c> operator.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public PdfPage InvokeXObject(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_invoke_xobject(_handle, name),
            $"Failed to invoke form XObject '{name}'");
        return this;
    }

    /// <summary>
    /// Applies a soft mask (GFX-021) via an ExtGState <c>/SMask</c> entry, emitting the
    /// corresponding <c>gs</c> operator. For <see cref="Graphics.SoftMaskKind.Alpha"/>/<see cref="Graphics.SoftMaskKind.Luminosity"/>
    /// the mask's <see cref="Graphics.PdfSoftMask.GroupReference"/> must name a Form XObject registered
    /// on this page (via <see cref="AddFormXObject"/>) before the document is saved.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="mask"/> is null.</exception>
    public PdfPage ApplySoftMask(Graphics.PdfSoftMask mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_apply_soft_mask(_handle, (int)mask.Kind, mask.GroupReference),
            "Failed to apply soft mask");
        return this;
    }

    /// <summary>
    /// Draws text through the graphics context (GFX-022), emitting a
    /// <c>BT … Tf … Td (text) Tj ET</c> sequence. Unlike <see cref="TextAt"/> (text-layout
    /// flow), the drawn text participates in the graphics-state stack: the fill colour,
    /// clipping paths, soft masks, transparency groups and transforms set on this page's
    /// graphics context all apply to it.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public PdfPage DrawTextAt(StandardFont font, double size, double x, double y, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_draw_text_at(
                _handle, (NativeMethods.StandardFont)(int)font, size, x, y, text),
            "Failed to draw text");
        return this;
    }

    /// <summary>
    /// Intersects the current clipping region with an ellipse (GFX-024), emitting the
    /// path (<c>m</c>, four <c>c</c> Bézier quarters, <c>h</c>) followed by <c>W n</c>.
    /// Subsequent drawing is confined to the ellipse centred at (<paramref name="cx"/>,
    /// <paramref name="cy"/>) with radii <paramref name="rx"/>/<paramref name="ry"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rx"/> or <paramref name="ry"/> is not strictly positive.</exception>
    public PdfPage ClipEllipse(double cx, double cy, double rx, double ry)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rx);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ry);
        ThrowIfDisposed();
        ThrowIfError(
            NativeMethods.oxidize_page_clip_ellipse(_handle, cx, cy, rx, ry),
            "Failed to set elliptical clip");
        return this;
    }

    /// <summary>Intersects the current clip with a custom path. Emits the path
    /// followed by W n or W* n. Use SaveGraphicsState/RestoreGraphicsState to
    /// limit its scope. End any existing drawing path before calling this method.</summary>
    /// <remarks>Copies the path synchronously. Empty paths and invalid winding
    /// rules are rejected before changing the page. A move-only or zero-area path
    /// is valid and clips to an empty region. The core serializes coordinates to
    /// three decimal places. Existing clipping convenience methods are unchanged.</remarks>
    public PdfPage ClipPath(PdfClippingPath path, PdfWindingRule windingRule = PdfWindingRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!Enum.IsDefined(windingRule))
            throw new ArgumentOutOfRangeException(nameof(windingRule));
        ThrowIfDisposed();
        var commands = path.Snapshot();
        ThrowIfError(NativeMethods.oxidize_page_clip_path(_safeHandle, commands, (nuint)commands.Length, (int)windingRule),
            "Failed to set clipping path");
        return this;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private void ThrowIfDisposed()
    {
        if (_consumed)
            throw new InvalidOperationException(
                "This page has already been added to a document and cannot be modified. "
                + "AddPage snapshots the page; create a new page for further content.");
        if (_safeHandle.IsClosed)
            throw new ObjectDisposedException(nameof(PdfPage));
    }

    // ── #98 typed annotation creation (JSON DTO, single native export) ────────

    /// <summary>
    /// Add a FreeText annotation (ISO 32000-1 §12.5.6.7): <paramref name="text"/>
    /// becomes /Contents; the font triple builds /DA. Core generates no /AP at
    /// creation; viewers render the appearance.
    /// </summary>
    /// <param name="x">Lower-left X of the annotation rectangle.</param>
    /// <param name="y">Lower-left Y of the annotation rectangle.</param>
    /// <param name="width">Rectangle width; must be positive.</param>
    /// <param name="height">Rectangle height; must be positive.</param>
    /// <param name="text">Visible text (/Contents).</param>
    /// <param name="font">Standard-14 font name (e.g. "Helvetica-Bold").</param>
    /// <param name="fontSize">Font size in points; positive; null uses the native
    /// default (12). Ignored when <paramref name="font"/> is null.</param>
    /// <param name="alignment">Quadding: 0 left, 1 center, 2 right.</param>
    /// <param name="richText">Optional /RC rich text string.</param>
    /// <param name="defaultStyle">Optional /DS default style string.</param>
    /// <param name="common">Common annotation options.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="alignment"/> outside 0..2.</exception>
    /// <exception cref="PdfExtractionException">The native validator rejected the
    /// request (rect geometry, font name, size). Rect/size validation lives in the
    /// native layer, so those failures surface here, not as CLR argument exceptions.</exception>
    public PdfPage AddFreeText(
        double x, double y, double width, double height, string text,
        string? font = null, double? fontSize = null, int alignment = 0,
        string? richText = null, string? defaultStyle = null,
        PdfAnnotationOptions? common = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(text);
        if (alignment is < 0 or > 2)
            throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Alignment must be 0, 1 or 2.");
        var fields = new Dictionary<string, object?>
        {
            ["text"] = text,
            ["font"] = font,
            ["alignment"] = alignment,
        };
        if (font is not null && fontSize is { } size) fields["font_size"] = size;
        if (richText is not null) fields["rich_text"] = richText;
        if (defaultStyle is not null) fields["default_style"] = defaultStyle;
        AddAnnotation("free_text", new[] { x, y, width, height }, fields, common);
        return this;
    }

    /// <summary>
    /// Add an Ink annotation from strokes; /Rect becomes the tight bbox of all
    /// stroke points (core semantics), so the caller-supplied rectangle is not
    /// used. Stroke count is bounded 1..4096.
    /// </summary>
    public PdfPage AddInk(
        IEnumerable<IEnumerable<(double X, double Y)>> strokes,
        PdfAnnotationOptions? common = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(strokes);
        var wire = strokes
            .Select(stroke => (object)stroke.Select(p => new[] { p.X, p.Y }).ToArray())
            .ToArray();
        if (wire.Length == 0)
            throw new ArgumentException("Ink needs at least one stroke.", nameof(strokes));
        AddAnnotation("ink", null, new Dictionary<string, object?> { ["strokes"] = wire }, common);
        return this;
    }

    /// <summary>
    /// Add a Polygon annotation (§12.5.6.16): at least three finite vertices;
    /// core validates geometry and returns a typed rejection otherwise.
    /// </summary>
    public PdfPage AddPolygon(
        IEnumerable<(double X, double Y)> vertices,
        (double R, double G, double B)? fillColor = null,
        PdfAnnotationOptions? common = null)
    {
        ThrowIfDisposed();
        var fields = VertexFields(vertices, "polygon");
        if (fillColor is { } fill) fields["fill_color"] = new[] { fill.R, fill.G, fill.B };
        AddAnnotation("polygon", null, fields, common);
        return this;
    }

    /// <summary>
    /// Add a PolyLine annotation (§12.5.6.15): at least two finite vertices,
    /// optional start/end line endings and interior color. Endpoints of the
    /// polyline path (distinct from the line-segment overload).
    /// </summary>
    public PdfPage AddPolyline(
        IEnumerable<(double X, double Y)> vertices,
        PdfAnnotationLineEnding? startEnding = null,
        PdfAnnotationLineEnding? endEnding = null,
        (double R, double G, double B)? interiorColor = null,
        PdfAnnotationOptions? common = null)
    {
        ThrowIfDisposed();
        var fields = VertexFields(vertices, "polyline");
        if (startEnding is { } s) fields["start_ending"] = s.ToWireName();
        if (endEnding is { } e) fields["end_ending"] = e.ToWireName();
        if (interiorColor is { } interior) fields["interior_color"] = new[] { interior.R, interior.G, interior.B };
        AddAnnotation("polyline", null, fields, common);
        return this;
    }

    /// <summary>
    /// Add a FileAttachment annotation (§12.5.6.17): the payload is embedded as
    /// an indirect EmbeddedFile stream (/FS filespec + /EF, core #774).
    /// Attachment content is stored only — never executed, rendered or
    /// extracted as an action by this library.
    /// </summary>
    /// <param name="x">Lower-left X of the icon rectangle.</param>
    /// <param name="y">Lower-left Y of the icon rectangle.</param>
    /// <param name="width">Icon width; positive.</param>
    /// <param name="height">Icon height; positive.</param>
    /// <param name="fileName">Displayed file name (/F, /UF).</param>
    /// <param name="payload">Exact attachment bytes; stored as-is.</param>
    /// <param name="mimeType">Optional MIME type; null stores no /Subtype.</param>
    /// <param name="icon">Appearance icon; null uses the viewer default.</param>
    /// <param name="common">Common annotation options.</param>
    /// <exception cref="ArgumentNullException">Null file name or payload.</exception>
    /// <exception cref="PdfExtractionException">The native validator rejected the request.</exception>
    public PdfPage AddFileAttachment(
        double x, double y, double width, double height,
        string fileName, byte[] payload,
        string? mimeType = null,
        PdfFileAttachmentIcon? icon = null,
        PdfAnnotationOptions? common = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(payload);
        var fields = new Dictionary<string, object?>
        {
            ["file_name"] = fileName,
            ["payload_base64"] = Convert.ToBase64String(payload),
            ["mime_type"] = mimeType,
            ["icon"] = icon?.ToWireName(),
        };
        AddAnnotation("file_attachment", new[] { x, y, width, height }, fields, common);
        return this;
    }

    /// <summary>
    /// Add a Popup annotation linked to an existing object number via /Parent.
    /// Ceiling (#98, documented): object ids are assigned by the writer at save
    /// time, so a pre-save caller-provided id is stored as given; core creates
    /// no /Popup back-link on the parent annotation.
    /// </summary>
    public PdfPage AddPopup(
        double x, double y, double width, double height,
        uint parentObjectNumber, ushort parentGeneration = 0, bool open = false,
        PdfAnnotationOptions? common = null)
    {
        ThrowIfDisposed();
        var fields = new Dictionary<string, object?>
        {
            ["parent_object"] = parentObjectNumber,
            ["parent_generation"] = parentGeneration,
            ["open"] = open,
        };
        AddAnnotation("popup", new[] { x, y, width, height }, fields, common);
        return this;
    }

    /// <summary>
    /// Add a markup annotation (highlight/underline/strikeout/squiggly) with
    /// arbitrary quad points (§12.5.6.11): <paramref name="quads"/> are
    /// 4-point groups of [x1,y1,…,x4,y4]; null/empty uses the rectangle as a
    /// single quad (matching the legacy rectangle constructors).
    /// </summary>
    public PdfPage AddMarkup(
        PdfMarkupKind kind,
        double x, double y, double width, double height,
        IReadOnlyList<double[]>? quads = null,
        string? author = null,
        PdfAnnotationOptions? common = null)
    {
        ThrowIfDisposed();
        Dictionary<string, object?>? fields = null;
        if (quads is { Count: > 0 } list)
        {
            if (list.Any(q => q.Length != 8))
                throw new ArgumentException("Each quad must carry exactly 8 numbers.", nameof(quads));
            fields = new Dictionary<string, object?>
            {
                ["quads"] = list.SelectMany(q => q).ToArray(),
            };
        }
        if (author is not null)
            (fields ??= new Dictionary<string, object?>())["author"] = author;
        AddAnnotation(kind.ToWireName(), new[] { x, y, width, height }, fields, common);
        return this;
    }

    /// <summary>
    /// Add a Line annotation with explicit start/end line endings and interior
    /// color (the legacy <c>AddAnnotationLine</c> primitive overload is
    /// unchanged).
    /// </summary>
    public PdfPage AddAnnotationLine(
        double x1, double y1, double x2, double y2,
        PdfAnnotationLineEnding startEnding,
        PdfAnnotationLineEnding endEnding,
        (double R, double G, double B)? interiorColor = null,
        PdfAnnotationOptions? common = null)
    {
        ThrowIfDisposed();
        var fields = new Dictionary<string, object?>
        {
            ["start"] = new[] { x1, y1 },
            ["end"] = new[] { x2, y2 },
            ["start_ending"] = startEnding.ToWireName(),
            ["end_ending"] = endEnding.ToWireName(),
            ["interior_color"] = interiorColor is { } i ? new[] { i.R, i.G, i.B } : null,
        };
        AddAnnotation("line", null, fields, common);
        return this;
    }

    /// <summary>
    /// Add a Square or Circle annotation with typed options (interior color,
    /// cloudy border, border style). The legacy color-only overloads are
    /// unchanged.
    /// </summary>
    public PdfPage AddAnnotationShape(
        PdfShapeKind kind,
        double x, double y, double width, double height,
        (double R, double G, double B)? interiorColor = null,
        double? cloudyBorderIntensity = null,
        PdfAnnotationOptions? common = null)
    {
        ThrowIfDisposed();
        var fields = new Dictionary<string, object?>
        {
            ["interior_color"] = interiorColor is { } i ? new[] { i.R, i.G, i.B } : null,
            ["cloudy"] = cloudyBorderIntensity,
        };
        AddAnnotation(kind.ToWireName(), new[] { x, y, width, height }, fields, common);
        return this;
    }

    private static Dictionary<string, object?> VertexFields(
        IEnumerable<(double X, double Y)> vertices, string kindName)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        var wire = vertices.Select(v => new[] { v.X, v.Y }).ToArray();
        if (wire.Length == 0)
            throw new ArgumentException($"At least one vertex is required for {kindName}.", nameof(vertices));
        return new Dictionary<string, object?> { ["vertices"] = wire };
    }

    private void AddAnnotation(
        string kind,
        double[]? rect,
        Dictionary<string, object?>? fields,
        PdfAnnotationOptions? common)
    {
        var json = PdfAnnotationJson.Build(kind, rect, fields, common);
        ThrowIfError(NativeMethods.oxidize_page_add_annotation_json(_handle, json),
            $"Failed to add {kind} annotation");
    }

    private static void ThrowIfError(int errorCode, string message)
    {
        if (errorCode == (int)NativeMethods.ErrorCode.Success)
            return;

        var rustError = NativeMethods.GetLastError();
        var detail = !string.IsNullOrEmpty(rustError) ? rustError : ((NativeMethods.ErrorCode)errorCode).ToString();
        throw new PdfExtractionException($"{message}: {detail}");
    }
}
