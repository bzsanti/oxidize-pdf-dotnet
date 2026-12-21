using System.Runtime.InteropServices;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OxidizePdf.NET;

/// <summary>
/// Stateless PDF manipulation operations: split, merge, rotate, and page extraction.
/// All methods accept byte arrays; native implementations may use temporary files.
/// </summary>
public static partial class PdfOperations
{
    /// <summary>
    /// Splits a PDF into individual single-page PDFs.
    /// </summary>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A list of byte arrays, one per page of the source PDF.</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="pdfBytes"/> is null.</exception>
    /// <exception cref="ArgumentException">If <paramref name="pdfBytes"/> is empty.</exception>
    /// <exception cref="OperationCanceledException">If the operation is cancelled.</exception>
    /// <exception cref="PdfExtractionException">If the native split operation fails.</exception>
    public static Task<List<byte[]>> SplitAsync(byte[] pdfBytes, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => Split(pdfBytes), ct);
    }

    /// <summary>
    /// Merges multiple PDFs into a single PDF.
    /// </summary>
    /// <param name="pdfs">Collection of PDF byte arrays to merge in order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The merged PDF as a byte array.</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="pdfs"/> is null.</exception>
    /// <exception cref="ArgumentException">If <paramref name="pdfs"/> is empty or contains a null or empty entry.</exception>
    /// <exception cref="OperationCanceledException">If the operation is cancelled.</exception>
    /// <exception cref="PdfExtractionException">If the native merge operation fails.</exception>
    public static Task<byte[]> MergeAsync(IReadOnlyList<byte[]> pdfs, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfs);
        if (pdfs.Count == 0)
            throw new ArgumentException("At least one PDF is required for merge", nameof(pdfs));

        for (var i = 0; i < pdfs.Count; i++)
        {
            if (pdfs[i] == null)
                throw new ArgumentException($"PDF at index {i} is null", nameof(pdfs));
            if (pdfs[i].Length == 0)
                throw new ArgumentException($"PDF at index {i} is empty", nameof(pdfs));
        }

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => Merge(pdfs), ct);
    }

    /// <summary>
    /// Rotates all pages of a PDF by the specified number of degrees.
    /// </summary>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="degrees">Rotation angle. Must be 0, 90, 180, or 270.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The rotated PDF as a byte array.</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="pdfBytes"/> is null.</exception>
    /// <exception cref="ArgumentException">If <paramref name="pdfBytes"/> is empty.</exception>
    /// <exception cref="OperationCanceledException">If the operation is cancelled.</exception>
    /// <exception cref="PdfExtractionException">If the native rotate operation fails or degrees is invalid.</exception>
    public static Task<byte[]> RotateAsync(byte[] pdfBytes, int degrees, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => Rotate(pdfBytes, degrees), ct);
    }

    /// <summary>
    /// Extracts specific pages from a PDF into a new PDF.
    /// </summary>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="pageIndices">0-based page indices to extract.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A new PDF containing only the specified pages.</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="pdfBytes"/> or <paramref name="pageIndices"/> is null.</exception>
    /// <exception cref="ArgumentException">If <paramref name="pdfBytes"/> is empty, or <paramref name="pageIndices"/> is empty,
    /// or any index is negative.</exception>
    /// <exception cref="OperationCanceledException">If the operation is cancelled.</exception>
    /// <exception cref="PdfExtractionException">If the native extract operation fails.</exception>
    public static Task<byte[]> ExtractPagesAsync(byte[] pdfBytes, int[] pageIndices, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentNullException.ThrowIfNull(pageIndices);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));
        if (pageIndices.Length == 0)
            throw new ArgumentException("At least one page index is required", nameof(pageIndices));

        for (var i = 0; i < pageIndices.Length; i++)
        {
            if (pageIndices[i] < 0)
                throw new ArgumentException(
                    $"Page index at position {i} is negative ({pageIndices[i]}). Indices are 0-based.",
                    nameof(pageIndices));
        }

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => ExtractPages(pdfBytes, pageIndices), ct);
    }

    /// <summary>
    /// Reorders pages in a PDF according to the specified new order.
    /// </summary>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="newOrder">Array of 0-based page indices defining the new page order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The reordered PDF as a byte array.</returns>
    public static Task<byte[]> ReorderPagesAsync(byte[] pdfBytes, int[] newOrder, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentNullException.ThrowIfNull(newOrder);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));
        if (newOrder.Length == 0)
            throw new ArgumentException("Page order cannot be empty", nameof(newOrder));

        for (var i = 0; i < newOrder.Length; i++)
        {
            if (newOrder[i] < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(newOrder),
                    $"Page index at position {i} is negative ({newOrder[i]}). Indices are 0-based.");
        }

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => ReorderPages(pdfBytes, newOrder), ct);
    }

    /// <summary>
    /// Swaps two pages in a PDF by their 0-based indices.
    /// </summary>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="pageA">0-based index of the first page.</param>
    /// <param name="pageB">0-based index of the second page.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The PDF with swapped pages as a byte array.</returns>
    public static Task<byte[]> SwapPagesAsync(byte[] pdfBytes, int pageA, int pageB, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));
        ArgumentOutOfRangeException.ThrowIfNegative(pageA);
        ArgumentOutOfRangeException.ThrowIfNegative(pageB);

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => SwapPages(pdfBytes, pageA, pageB), ct);
    }

    /// <summary>
    /// Moves a page from one position to another in a PDF.
    /// </summary>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="fromIndex">0-based index of the page to move.</param>
    /// <param name="toIndex">0-based destination index.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The PDF with the moved page as a byte array.</returns>
    public static Task<byte[]> MovePageAsync(byte[] pdfBytes, int fromIndex, int toIndex, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));
        ArgumentOutOfRangeException.ThrowIfNegative(fromIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(toIndex);

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => MovePage(pdfBytes, fromIndex, toIndex), ct);
    }

    /// <summary>
    /// Reverses the order of all pages in a PDF.
    /// </summary>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The PDF with reversed page order as a byte array.</returns>
    public static Task<byte[]> ReversePagesAsync(byte[] pdfBytes, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => ReversePages(pdfBytes), ct);
    }

    /// <summary>
    /// Extracts all images from a PDF document.
    /// </summary>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A list of <see cref="ExtractedImageInfo"/> objects, one per extracted image.</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="pdfBytes"/> is null.</exception>
    /// <exception cref="ArgumentException">If <paramref name="pdfBytes"/> is empty.</exception>
    /// <exception cref="OperationCanceledException">If the operation is cancelled.</exception>
    /// <exception cref="PdfExtractionException">If the native extraction operation fails.</exception>
    public static Task<List<ExtractedImageInfo>> ExtractImagesAsync(byte[] pdfBytes, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => ExtractImages(pdfBytes), ct);
    }

    /// <summary>Extracts images in memory while enforcing explicit resource limits.</summary>
    public static Task<List<ExtractedImageInfo>> ExtractImagesAsync(
        byte[] pdfBytes, ImageExtractionOptions options, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentNullException.ThrowIfNull(options);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));
        options.Validate();
        return Task.Run(() => ExtractImages(pdfBytes, options), ct);
    }

    /// <summary>Lists incrementally editable standard text-note annotations.</summary>
    public static Task<IReadOnlyList<PdfTextNote>> GetTextNotesAsync(
        byte[] pdfBytes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pdfBytes);
        if (pdfBytes.Length == 0) throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));
        ct.ThrowIfCancellationRequested();
        return Task.Run<IReadOnlyList<PdfTextNote>>(() => GetTextNotes(pdfBytes), ct);
    }

    /// <summary>
    /// Applies add, update and remove operations atomically as one incremental
    /// PDF revision. The original bytes remain an exact prefix of the result.
    /// </summary>
    public static Task<PdfTextNoteUpdate> EditTextNotesAsync(
        byte[] pdfBytes, IEnumerable<PdfTextNoteMutation> mutations,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentNullException.ThrowIfNull(mutations);
        if (pdfBytes.Length == 0) throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));
        var mutationList = mutations.ToList();
        if (mutationList.Count == 0)
            throw new ArgumentException("At least one text-note mutation is required", nameof(mutations));
        foreach (var mutation in mutationList) ValidateTextNoteMutation(mutation, nameof(mutations));
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => EditTextNotes(pdfBytes, mutationList), ct);
    }

    /// <summary>
    /// Overlays one PDF on top of another using default options.
    /// </summary>
    /// <param name="basePdf">The base PDF as a byte array.</param>
    /// <param name="overlayPdf">The overlay PDF as a byte array.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The combined PDF as a byte array.</returns>
    public static Task<byte[]> OverlayAsync(byte[] basePdf, byte[] overlayPdf, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(basePdf);
        ArgumentNullException.ThrowIfNull(overlayPdf);
        if (basePdf.Length == 0)
            throw new ArgumentException("Base PDF bytes cannot be empty", nameof(basePdf));
        if (overlayPdf.Length == 0)
            throw new ArgumentException("Overlay PDF bytes cannot be empty", nameof(overlayPdf));

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => Overlay(basePdf, overlayPdf), ct);
    }

    /// <summary>
    /// Splits a PDF into multiple PDFs according to the specified options.
    /// </summary>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="options">Split options controlling how the document is divided.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A list of byte arrays, one per resulting chunk.</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="pdfBytes"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">If <paramref name="pdfBytes"/> is empty.</exception>
    /// <exception cref="OperationCanceledException">If the operation is cancelled.</exception>
    /// <exception cref="PdfExtractionException">If the native split operation fails.</exception>
    public static Task<List<byte[]>> SplitAsync(byte[] pdfBytes, PdfSplitOptions options, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentNullException.ThrowIfNull(options);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));

        ct.ThrowIfCancellationRequested();
        var json = options.ToJson();
        var snapshot = pdfBytes.ToArray();
        return Task.Run(() => SplitWithOptions(snapshot, json), ct);
    }

    /// <summary>Splits into owned byte arrays with suggested filenames. No caller
    /// files are written. Input bytes and selectors are snapshotted before scheduling.
    /// Cancellation cancels queued work only. Native failures use PdfSplitException.</summary>
    public static Task<List<PdfSplitResult>> SplitNamedAsync(byte[] pdfBytes, PdfSplitOptions? options = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        if (pdfBytes.Length == 0) throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));
        var json = (options ?? new PdfSplitOptions()).ToJson(named: true);
        var snapshot = pdfBytes.ToArray();
        return Task.Run(() => JsonSerializer.Deserialize<List<PdfSplitResult>>(SplitOptionsJson(snapshot, json))
            ?? throw new PdfExtractionException("Native split returned no results"), ct);
    }

    /// <summary>
    /// Merges multiple PDFs into a single PDF, with optional per-input page range selection.
    /// </summary>
    /// <param name="inputs">Collection of <see cref="PdfMergeInput"/> entries to merge in order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The merged PDF as a byte array.</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="inputs"/> is null.</exception>
    /// <exception cref="ArgumentException">If <paramref name="inputs"/> is empty.</exception>
    /// <exception cref="OperationCanceledException">If the operation is cancelled.</exception>
    /// <exception cref="PdfExtractionException">If the native merge operation fails.</exception>
    public static Task<byte[]> MergeAsync(IReadOnlyList<PdfMergeInput> inputs, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.Count == 0)
            throw new ArgumentException("At least one PDF is required for merge", nameof(inputs));

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => MergeWithRanges(inputs), ct);
    }

    /// <summary>
    /// Rotates specific pages of a PDF by the specified number of degrees.
    /// </summary>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="degrees">Rotation angle. Must be 0, 90, 180, or 270.</param>
    /// <param name="pages">Pages to rotate. Pass <see cref="PdfPageRange.All"/> to rotate all pages.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The rotated PDF as a byte array.</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="pdfBytes"/> or <paramref name="pages"/> is null.</exception>
    /// <exception cref="ArgumentException">If <paramref name="pdfBytes"/> is empty.</exception>
    /// <exception cref="OperationCanceledException">If the operation is cancelled.</exception>
    /// <exception cref="PdfExtractionException">If the native rotate operation fails or degrees is invalid.</exception>
    public static Task<byte[]> RotatePagesAsync(byte[] pdfBytes, int degrees, PdfPageRange pages, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentNullException.ThrowIfNull(pages);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => RotatePages(pdfBytes, degrees, pages), ct);
    }

    /// <summary>
    /// Fills AcroForm fields on an existing (already-serialized) PDF and returns the updated
    /// bytes, appending an ISO 32000-1 §7.5.6 incremental update.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="PdfDocument.FillField"/> (which only fills fields created in-process
    /// through the builder), this works on any parsed PDF produced elsewhere (Acrobat, pdftk,
    /// ReportLab, …). The base bytes are preserved verbatim as the output prefix; only the
    /// touched field objects, a partial cross-reference section and a new trailer are appended.
    /// The core generates text appearances, selects button appearance states, and sets
    /// <c>/AcroForm/NeedAppearances true</c>. Effective read-only flags (including inherited
    /// flags) reject the entire batch without modifying the input. Encrypted PDFs are rejected.
    /// Preserving the original byte prefix does not establish signature validity or enforce
    /// certification and field-lock policies. Cancellation can prevent scheduling; it does not
    /// interrupt a native call already running.
    /// </remarks>
    /// <param name="pdfBytes">The source PDF as a byte array.</param>
    /// <param name="fields">Map of fully-qualified field name (e.g. <c>"address.street"</c>) to new value.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated PDF as a byte array (base bytes + appended incremental update).</returns>
    /// <exception cref="ArgumentNullException">If <paramref name="pdfBytes"/> or <paramref name="fields"/> is null.</exception>
    /// <exception cref="ArgumentException">If <paramref name="pdfBytes"/> is empty or <paramref name="fields"/> is empty.</exception>
    /// <exception cref="OperationCanceledException">If the operation is cancelled.</exception>
    /// <exception cref="PdfFormFillException">
    /// If parsing fails or the fill is rejected; <see cref="PdfFormFillException.Kind"/>
    /// distinguishes policy rejections (<see cref="PdfFormFillErrorKind.PermissionDenied"/>:
    /// DocMDP certification, FieldMDP locks, read-only fields, encrypted base) from
    /// request-level failures (<see cref="PdfFormFillErrorKind.InvalidInput"/>: unknown
    /// field, value not encodable for the synthesized appearance) and document failures.
    /// A rejected fill never returns partial bytes.
    /// </exception>
    /// <remarks>
    /// Multi-field batches: the appended incremental update (and thus the exact
    /// output bytes and trailer <c>/ID</c> second element) depends on the
    /// enumeration order of <paramref name="fields"/>. The filled document's
    /// observable field values do not. Do not fixation output bytes across
    /// differently ordered equivalent batches.
    /// </remarks>
    public static Task<byte[]> FillFormFieldsAsync(
        byte[] pdfBytes,
        IReadOnlyDictionary<string, string> fields,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentNullException.ThrowIfNull(fields);
        if (pdfBytes.Length == 0)
            throw new ArgumentException("PDF bytes cannot be empty", nameof(pdfBytes));
        if (fields.Count == 0)
            throw new ArgumentException("At least one field is required", nameof(fields));

        ct.ThrowIfCancellationRequested();
        return Task.Run(() => FillFormFields(pdfBytes, fields), ct);
    }

    // ── Private synchronous implementations ──────────────────────────────────

    private static List<byte[]> Split(byte[] pdfBytes)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr jsonPtr = IntPtr.Zero;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var result = NativeMethods.oxidize_split_pdf_bytes(
                pdfPtr,
                (nuint)pdfBytes.Length,
                out jsonPtr);

            ThrowIfError(result, "Failed to split PDF");

            var json = Marshal.PtrToStringUTF8(jsonPtr) ?? "[]";
            var base64Pages = JsonSerializer.Deserialize<List<string>>(json)
                ?? new List<string>();

            var pages = new List<byte[]>(base64Pages.Count);
            foreach (var encoded in base64Pages)
                pages.Add(Convert.FromBase64String(encoded));

            return pages;
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(pdfPtr);
            if (jsonPtr != IntPtr.Zero)
                NativeMethods.oxidize_free_string(jsonPtr);
        }
    }

    private static byte[] Merge(IReadOnlyList<byte[]> pdfs)
    {
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            var base64List = new List<string>(pdfs.Count);
            foreach (var pdf in pdfs)
                base64List.Add(Convert.ToBase64String(pdf));

            var pdfsJson = JsonSerializer.Serialize(base64List);

            var result = NativeMethods.oxidize_merge_pdfs_bytes(pdfsJson, out outPtr, out outLen);
            ThrowIfError(result, "Failed to merge PDFs");

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (outPtr != IntPtr.Zero)
                NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    private static byte[] Rotate(byte[] pdfBytes, int degrees)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var result = NativeMethods.oxidize_rotate_pdf_bytes(
                pdfPtr,
                (nuint)pdfBytes.Length,
                degrees,
                out outPtr,
                out outLen);

            ThrowIfError(result, $"Failed to rotate PDF by {degrees} degrees");

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(pdfPtr);
            if (outPtr != IntPtr.Zero)
                NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    private static byte[] ExtractPages(byte[] pdfBytes, int[] pageIndices)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var pagesJson = JsonSerializer.Serialize(pageIndices);

            var result = NativeMethods.oxidize_extract_pages_bytes(
                pdfPtr,
                (nuint)pdfBytes.Length,
                pagesJson,
                out outPtr,
                out outLen);

            ThrowIfError(result, "Failed to extract pages from PDF");

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(pdfPtr);
            if (outPtr != IntPtr.Zero)
                NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    private static byte[] ReorderPages(byte[] pdfBytes, int[] newOrder)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var orderJson = JsonSerializer.Serialize(newOrder);

            var result = NativeMethods.oxidize_reorder_pages_bytes(
                pdfPtr, (nuint)pdfBytes.Length, orderJson, out outPtr, out outLen);

            ThrowIfError(result, "Failed to reorder pages");

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero) Marshal.FreeHGlobal(pdfPtr);
            if (outPtr != IntPtr.Zero) NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    private static byte[] SwapPages(byte[] pdfBytes, int pageA, int pageB)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var result = NativeMethods.oxidize_swap_pages_bytes(
                pdfPtr, (nuint)pdfBytes.Length, (nuint)pageA, (nuint)pageB, out outPtr, out outLen);

            ThrowIfError(result, "Failed to swap pages");

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero) Marshal.FreeHGlobal(pdfPtr);
            if (outPtr != IntPtr.Zero) NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    private static byte[] MovePage(byte[] pdfBytes, int fromIndex, int toIndex)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var result = NativeMethods.oxidize_move_page_bytes(
                pdfPtr, (nuint)pdfBytes.Length, (nuint)fromIndex, (nuint)toIndex, out outPtr, out outLen);

            ThrowIfError(result, "Failed to move page");

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero) Marshal.FreeHGlobal(pdfPtr);
            if (outPtr != IntPtr.Zero) NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    private static byte[] ReversePages(byte[] pdfBytes)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var result = NativeMethods.oxidize_reverse_pages_bytes(
                pdfPtr, (nuint)pdfBytes.Length, out outPtr, out outLen);

            ThrowIfError(result, "Failed to reverse pages");

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero) Marshal.FreeHGlobal(pdfPtr);
            if (outPtr != IntPtr.Zero) NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    private static byte[] Overlay(byte[] basePdf, byte[] overlayPdf)
    {
        IntPtr basePtr = IntPtr.Zero;
        IntPtr overlayPtr = IntPtr.Zero;
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            basePtr = Marshal.AllocHGlobal(basePdf.Length);
            Marshal.Copy(basePdf, 0, basePtr, basePdf.Length);

            overlayPtr = Marshal.AllocHGlobal(overlayPdf.Length);
            Marshal.Copy(overlayPdf, 0, overlayPtr, overlayPdf.Length);

            var result = NativeMethods.oxidize_overlay_pdf_bytes(
                basePtr, (nuint)basePdf.Length,
                overlayPtr, (nuint)overlayPdf.Length,
                out outPtr, out outLen);

            ThrowIfError(result, "Failed to overlay PDFs");

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (basePtr != IntPtr.Zero) Marshal.FreeHGlobal(basePtr);
            if (overlayPtr != IntPtr.Zero) Marshal.FreeHGlobal(overlayPtr);
            if (outPtr != IntPtr.Zero) NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    private static List<ExtractedImageInfo> ExtractImages(byte[] pdfBytes, ImageExtractionOptions? options = null)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr jsonPtr = IntPtr.Zero;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var result = options is null
                ? NativeMethods.oxidize_extract_images_bytes(
                    pdfPtr, (nuint)pdfBytes.Length, out jsonPtr)
                : NativeMethods.oxidize_extract_images_bytes_with_limits(
                    pdfPtr,
                    (nuint)pdfBytes.Length,
                    (nuint)options.MaxImages,
                    (nuint)options.MaxEncodedBytesPerImage,
                    (nuint)options.MaxTotalEncodedBytes,
                    (ulong)options.MaxDecodedPixelsPerImage,
                    out jsonPtr);

            ThrowIfError(result, "Failed to extract images from PDF");

            var json = Marshal.PtrToStringUTF8(jsonPtr) ?? "[]";
            var dtos = JsonSerializer.Deserialize<List<ExtractedImageDto>>(json) ?? [];

            var images = new List<ExtractedImageInfo>(dtos.Count);
            foreach (var dto in dtos)
            {
                images.Add(new ExtractedImageInfo
                {
                    PageNumber = dto.PageNumber,
                    ImageIndex = dto.ImageIndex,
                    Width = dto.Width,
                    Height = dto.Height,
                    Format = dto.Format,
                    ImageData = Convert.FromBase64String(dto.Data),
                });
            }

            return images;
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero) Marshal.FreeHGlobal(pdfPtr);
            if (jsonPtr != IntPtr.Zero) NativeMethods.oxidize_free_string(jsonPtr);
        }
    }

    private sealed class TextNoteDto
    {
        [JsonPropertyName("object_number")]
        public uint ObjectNumber { get; set; }
        [JsonPropertyName("generation_number")]
        public ushort GenerationNumber { get; set; }
        [JsonPropertyName("page_index")]
        public uint PageIndex { get; set; }
        [JsonPropertyName("x")]
        public double X { get; set; }
        [JsonPropertyName("y")]
        public double Y { get; set; }
        [JsonPropertyName("contents")]
        public string Contents { get; set; } = string.Empty;
    }

    private static List<PdfTextNote> ParseTextNotes(string json) =>
        (JsonSerializer.Deserialize<List<TextNoteDto>>(json) ?? []).Select(note => new PdfTextNote(
            new PdfTextNoteId(note.ObjectNumber, note.GenerationNumber),
            note.PageIndex, note.X, note.Y, note.Contents)).ToList();

    private static IReadOnlyList<PdfTextNote> GetTextNotes(byte[] pdfBytes)
    {
        var pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
        IntPtr jsonPtr = IntPtr.Zero;
        try
        {
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);
            ThrowIfError(NativeMethods.oxidize_list_text_notes(
                pdfPtr, (nuint)pdfBytes.Length, out jsonPtr), "Failed to list text notes");
            return ParseTextNotes(Marshal.PtrToStringUTF8(jsonPtr) ?? "[]");
        }
        finally
        {
            Marshal.FreeHGlobal(pdfPtr);
            if (jsonPtr != IntPtr.Zero) NativeMethods.oxidize_free_string(jsonPtr);
        }
    }

    private static PdfTextNoteUpdate EditTextNotes(
        byte[] pdfBytes, IReadOnlyList<PdfTextNoteMutation> mutations)
    {
        var payload = new List<object>(mutations.Count);
        foreach (var mutation in mutations)
        {
            payload.Add(mutation switch
            {
                PdfTextNoteMutation.Add add => new { operation = "add", page_index = add.PageIndex, x = add.X, y = add.Y, contents = add.Contents },
                PdfTextNoteMutation.Update update => new { operation = "update", object_number = update.Id.ObjectNumber, generation_number = update.Id.GenerationNumber, x = update.X, y = update.Y, contents = update.Contents },
                PdfTextNoteMutation.Remove remove => new { operation = "remove", object_number = remove.Id.ObjectNumber, generation_number = remove.Id.GenerationNumber },
                _ => throw new ArgumentException("Unknown text-note mutation", nameof(mutations))
            });
        }
        var json = JsonSerializer.Serialize(payload);
        var pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
        IntPtr outPtr = IntPtr.Zero;
        IntPtr addedPtr = IntPtr.Zero;
        nuint outLen = 0;
        try
        {
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);
            ThrowIfError(NativeMethods.oxidize_edit_text_notes(
                pdfPtr, (nuint)pdfBytes.Length, json, out outPtr, out outLen, out addedPtr),
                "Failed to edit text notes");
            var result = new byte[(int)outLen];
            Marshal.Copy(outPtr, result, 0, result.Length);
            var added = ParseTextNotes(Marshal.PtrToStringUTF8(addedPtr) ?? "[]");
            return new PdfTextNoteUpdate(result, added);
        }
        finally
        {
            Marshal.FreeHGlobal(pdfPtr);
            if (outPtr != IntPtr.Zero) NativeMethods.oxidize_free_bytes(outPtr, outLen);
            if (addedPtr != IntPtr.Zero) NativeMethods.oxidize_free_string(addedPtr);
        }
    }

    private static void ValidateTextNoteMutation(PdfTextNoteMutation? mutation, string paramName)
    {
        if (mutation is null) throw new ArgumentException("Mutations cannot contain null", paramName);
        static void ValidatePosition(double x, double y, string name)
        {
            if (!double.IsFinite(x) || !double.IsFinite(y))
                throw new ArgumentOutOfRangeException(name, "Text-note coordinates must be finite");
        }
        static void ValidateContents(string? contents, string name)
        {
            if (string.IsNullOrWhiteSpace(contents))
                throw new ArgumentException("Text-note contents cannot be null, empty or whitespace", name);
        }

        switch (mutation)
        {
            case PdfTextNoteMutation.Add add:
                ValidatePosition(add.X, add.Y, paramName);
                ValidateContents(add.Contents, paramName);
                break;
            case PdfTextNoteMutation.Update update:
                ValidatePosition(update.X, update.Y, paramName);
                ValidateContents(update.Contents, paramName);
                break;
            case PdfTextNoteMutation.Remove:
                break;
            default:
                throw new ArgumentException("Unknown text-note mutation", paramName);
        }
    }

    private static List<byte[]> SplitWithOptions(byte[] pdfBytes, string optionsJson) =>
        (JsonSerializer.Deserialize<List<string>>(SplitOptionsJson(pdfBytes, optionsJson))
            ?? throw new PdfExtractionException("Native split returned no results"))
        .Select(Convert.FromBase64String).ToList();

    private static string SplitOptionsJson(byte[] pdfBytes, string optionsJson)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr jsonPtr = IntPtr.Zero;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var result = NativeMethods.oxidize_split_pdf_bytes_with_options(
                pdfPtr,
                (nuint)pdfBytes.Length,
                optionsJson,
                out jsonPtr);

            if (result != 0)
            {
                var message = NativeMethods.GetLastError() ?? "Native split failed";
                var error = (NativeMethods.ErrorCode)result switch
                {
                    NativeMethods.ErrorCode.InvalidArgument => PdfSplitError.InvalidInput,
                    NativeMethods.ErrorCode.PdfParseError => PdfSplitError.InvalidPdf,
                    NativeMethods.ErrorCode.IoError => PdfSplitError.Io,
                    NativeMethods.ErrorCode.SerializationError => PdfSplitError.Serialization,
                    _ => PdfSplitError.NativeFailure,
                };
                throw new PdfSplitException(error, message);
            }

            return Marshal.PtrToStringUTF8(jsonPtr)
                ?? throw new PdfExtractionException("Native split returned no JSON");
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(pdfPtr);
            if (jsonPtr != IntPtr.Zero)
                NativeMethods.oxidize_free_string(jsonPtr);
        }
    }

    private static byte[] MergeWithRanges(IReadOnlyList<PdfMergeInput> inputs)
    {
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            var inputObjects = inputs.Select(i => i.ToJsonObject()).ToArray();
            var inputsJson = JsonSerializer.Serialize(inputObjects);

            var result = NativeMethods.oxidize_merge_pdfs_with_ranges(inputsJson, out outPtr, out outLen);
            ThrowIfError(result, "Failed to merge PDFs with page ranges");

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (outPtr != IntPtr.Zero)
                NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    private static byte[] RotatePages(byte[] pdfBytes, int degrees, PdfPageRange pages)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            string? pagesJson = pages is PdfPageRange.All
                ? null
                : JsonSerializer.Serialize(pages.ToJsonObject());

            var result = NativeMethods.oxidize_rotate_pages_bytes(
                pdfPtr,
                (nuint)pdfBytes.Length,
                degrees,
                pagesJson,
                out outPtr,
                out outLen);

            ThrowIfError(result, $"Failed to rotate selected pages by {degrees} degrees");

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(pdfPtr);
            if (outPtr != IntPtr.Zero)
                NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    private static byte[] FillFormFields(byte[] pdfBytes, IReadOnlyDictionary<string, string> fields)
    {
        IntPtr pdfPtr = IntPtr.Zero;
        IntPtr outPtr = IntPtr.Zero;
        nuint outLen = 0;

        try
        {
            pdfPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, pdfPtr, pdfBytes.Length);

            var dtos = fields.Select(kv => new FieldFillDto { Name = kv.Key, Value = kv.Value }).ToArray();
            var fieldsJson = JsonSerializer.Serialize(dtos);

            var result = NativeMethods.oxidize_fill_existing_form_json(
                pdfPtr,
                (nuint)pdfBytes.Length,
                fieldsJson,
                out outPtr,
                out outLen);

            ThrowIfFillError(result);

            var length = (int)outLen;
            var output = new byte[length];
            Marshal.Copy(outPtr, output, 0, length);
            return output;
        }
        finally
        {
            if (pdfPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(pdfPtr);
            if (outPtr != IntPtr.Zero)
                NativeMethods.oxidize_free_bytes(outPtr, outLen);
        }
    }

    // ── Error helper ──────────────────────────────────────────────────────────

    private static void ThrowIfError(int errorCode, string message)
    {
        if (errorCode == (int)NativeMethods.ErrorCode.Success)
            return;

        throw new PdfExtractionException($"{message}: {NativeErrorDetail(errorCode)}");
    }

    /// <summary>Last-error text, falling back to the code name.</summary>
    private static string NativeErrorDetail(int errorCode)
    {
        var rustError = NativeMethods.GetLastError();
        return !string.IsNullOrEmpty(rustError) ? rustError : ((NativeMethods.ErrorCode)errorCode).ToString();
    }

    private static void ThrowIfFillError(int errorCode)
    {
        if (errorCode == (int)NativeMethods.ErrorCode.Success)
            return;

        // #92: classify native fill failures so certification (DocMDP),
        // field-lock (FieldMDP) and read-only rejections are distinguishable
        // from request-level failures without parsing message text. The native
        // message already names the operation and field, so it is not
        // re-prefixed here.
        var kind = errorCode switch
        {
            (int)NativeMethods.ErrorCode.PermissionError => PdfFormFillErrorKind.PermissionDenied,
            (int)NativeMethods.ErrorCode.InvalidArgument => PdfFormFillErrorKind.InvalidInput,
            (int)NativeMethods.ErrorCode.Panic => PdfFormFillErrorKind.NativeFailure,
            (int)NativeMethods.ErrorCode.UnsupportedFeature => PdfFormFillErrorKind.NativeFailure,
            _ => PdfFormFillErrorKind.DocumentFailure,
        };
        throw new PdfFormFillException(kind, NativeErrorDetail(errorCode));
    }

    // ── Private DTOs ──────────────────────────────────────────────────────────

    private sealed class FieldFillDto
    {
        [JsonPropertyName("name")]
        public string Name { get; init; } = string.Empty;

        [JsonPropertyName("value")]
        public string Value { get; init; } = string.Empty;
    }

    private sealed class ExtractedImageDto
    {
        [JsonPropertyName("page_number")]
        public int PageNumber { get; init; }

        [JsonPropertyName("image_index")]
        public int ImageIndex { get; init; }

        [JsonPropertyName("width")]
        public uint Width { get; init; }

        [JsonPropertyName("height")]
        public uint Height { get; init; }

        [JsonPropertyName("format")]
        public string Format { get; init; } = string.Empty;

        [JsonPropertyName("data")]
        public string Data { get; init; } = string.Empty;
    }

}
