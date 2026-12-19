using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OxidizePdf.NET;

/// <summary>Bounded, lossless JBIG2 decoding from the published Rust core (#137).
/// Inputs are snapshotted before scheduling; the decoder never falls back to an
/// unbounded legacy engine, so unsupported formats fail as typed errors.
/// Sample polarity is native JBIG2: 1 = black.</summary>
public static class PdfJbig2
{
    /// <summary>Decodes a standalone JBIG2 file (annex-qualified stream). Pages come
    /// back in document order with storage independent of the input bytes.</summary>
    public static Task<PdfJbig2Document> DecodeFileAsync(byte[] jbig2,
        PdfJbig2DecodeOptions? options = null, CancellationToken ct = default)
        => CallAsync(jbig2, "file", null, options, ct);

    /// <summary>Decodes embedded JBIG2 page segments with optional already-decoded
    /// global segments.</summary>
    public static Task<PdfJbig2Document> DecodeEmbeddedAsync(byte[] data, byte[]? globals = null,
        PdfJbig2DecodeOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        var encodedGlobals = globals is null ? null : Convert.ToBase64String(globals);
        return CallAsync(data, "embedded", encodedGlobals, options, ct);
    }

    /// <summary>Synchronous decode entry point mirroring the async snapshot semantics.</summary>
    public static PdfJbig2Document DecodeFile(byte[] jbig2, PdfJbig2DecodeOptions? options = null)
        => Call(SnapshotInput(jbig2), BuildRequest("file", null, options));

    /// <summary>Synchronous embedded decode mirroring the async snapshot semantics.</summary>
    public static PdfJbig2Document DecodeEmbedded(byte[] data, byte[]? globals = null,
        PdfJbig2DecodeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        var encodedGlobals = globals is null ? null : Convert.ToBase64String(globals);
        return Call(SnapshotInput(data), BuildRequest("embedded", encodedGlobals, options));
    }

    private static byte[] SnapshotInput(byte[] input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Length > 100 * 1024 * 1024)
            throw new ArgumentException("JBIG2 input must not exceed 100 MiB", nameof(input));
        return (byte[])input.Clone();
    }

    private static string BuildRequest(string mode, string? globals, PdfJbig2DecodeOptions? options)
    {
        var effective = options ?? new PdfJbig2DecodeOptions();
        effective.Validate();
        return JsonSerializer.Serialize(new
        {
            mode,
            globals,
            limits = new
            {
                MaxInputBytes = effective.MaxInputBytes,
                MaxAllocationBytes = effective.MaxAllocationBytes,
                MaxOutputBytes = effective.MaxOutputBytes,
                MaxWork = effective.MaxWork,
                MaxSegments = effective.MaxSegments,
                MaxReferences = effective.MaxReferences,
                MaxPages = effective.MaxPages,
                MaxResultBytes = effective.MaxResultBytes
            }
        });
    }

    private static Task<PdfJbig2Document> CallAsync(byte[] input, string mode,
        string? globals, PdfJbig2DecodeOptions? options, CancellationToken ct)
    {
        var request = BuildRequest(mode, globals, options);
        var snapshot = SnapshotInput(input);
        return Task.Run(() => Call(snapshot, request), ct);
    }

    private static PdfJbig2Document Call(byte[] input, string request)
    {
        var pinned = GCHandle.Alloc(input, GCHandleType.Pinned);
        IntPtr output = IntPtr.Zero;
        try
        {
            var status = DecodeNative(pinned.AddrOfPinnedObject(), (nuint)input.Length, request, out output);
            if (status != 0)
                throw new PdfJbig2Exception(PdfJbig2ErrorKind.BadRequest,
                    NativeMethods.GetLastError() ?? "JBIG2 decode failed");
            using var envelope = JsonDocument.Parse(Marshal.PtrToStringUTF8(output)
                ?? throw new PdfJbig2Exception(PdfJbig2ErrorKind.BadRequest, "Missing JBIG2 response"));
            if (envelope.RootElement.TryGetProperty("error", out var error))
            {
                var resource = error.GetProperty("resource").ValueKind == JsonValueKind.Null
                    ? (PdfJbig2LimitKind?)null
                    : error.GetProperty("resource").GetString() switch
                    {
                        "input" => PdfJbig2LimitKind.Input,
                        "allocation" => PdfJbig2LimitKind.Allocation,
                        "output" => PdfJbig2LimitKind.Output,
                        "work" => PdfJbig2LimitKind.Work,
                        "segments" => PdfJbig2LimitKind.Segments,
                        "references" => PdfJbig2LimitKind.References,
                        "pages" => PdfJbig2LimitKind.Pages,
                        _ => throw new PdfJbig2Exception(PdfJbig2ErrorKind.BadRequest, "Unknown JBIG2 limit kind")
                    };
                var limit = error.GetProperty("limit").ValueKind == JsonValueKind.Null
                    ? (ulong?)null : error.GetProperty("limit").GetUInt64();
                var extension = error.GetProperty("extension").ValueKind == JsonValueKind.Null
                    ? (uint?)null : error.GetProperty("extension").GetUInt32();
                var detail = error.GetProperty("detail").ValueKind == JsonValueKind.Null
                    ? null : error.GetProperty("detail").GetString();
                throw new PdfJbig2Exception((PdfJbig2ErrorKind)error.GetProperty("kind").GetInt32(),
                    error.GetProperty("message").GetString()!)
                { Detail = detail, LimitKind = resource, Limit = limit, Extension = extension };
            }
            return envelope.RootElement.GetProperty("result").Deserialize<PdfJbig2Document>()
                ?? throw new PdfJbig2Exception(PdfJbig2ErrorKind.BadRequest, "Invalid JBIG2 response");
        }
        finally
        {
            if (output != IntPtr.Zero) NativeMethods.oxidize_free_string(output);
            pinned.Free();
        }
    }

    [DllImport("oxidize_pdf_ffi", EntryPoint = "oxidize_jbig2_decode", CallingConvention = CallingConvention.Cdecl)]
    private static extern int DecodeNative(IntPtr data, nuint length,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string request, out IntPtr output);
}

/// <summary>Core budgets plus the managed materialization guard (Python parity:
/// max_python_result_bytes). Budgets accept zero; a tripped budget fails without
/// partial success. Defaults mirror the published core DecodeLimits::default().</summary>
public sealed class PdfJbig2DecodeOptions
{
    /// <summary>Maximum input bytes (core default 64 MiB).</summary>
    public ulong MaxInputBytes { get; set; } = 64 * 1024 * 1024;
    /// <summary>Maximum checked allocation bytes (core default 256 MiB).</summary>
    public ulong MaxAllocationBytes { get; set; } = 256 * 1024 * 1024;
    /// <summary>Maximum decoded output bytes (core default 256 MiB).</summary>
    public ulong MaxOutputBytes { get; set; } = 256 * 1024 * 1024;
    /// <summary>Maximum working bytes (core default 256 MiB).</summary>
    public ulong MaxWork { get; set; } = 256 * 1024 * 1024;
    /// <summary>Maximum segments (core default 65 536).</summary>
    public ulong MaxSegments { get; set; } = 65_536;
    /// <summary>Maximum segment references (core default 1 048 576).</summary>
    public ulong MaxReferences { get; set; } = 1_048_576;
    /// <summary>Maximum pages (core default 10 000).</summary>
    public ulong MaxPages { get; set; } = 10_000;
    /// <summary>Maximum estimated managed-materialization bytes for the returned
    /// document (default 256 MiB). Enforced by the bridge, not the core.</summary>
    public ulong MaxResultBytes { get; set; } = 256 * 1024 * 1024;

    /// <summary>Rejects settings outside the supported range before any native call.</summary>
    public void Validate()
    {
        if (MaxResultBytes == 0)
            throw new ArgumentOutOfRangeException(nameof(MaxResultBytes), "result budget must be positive");
    }
}

/// <summary>A decoded JBIG2 document: pages in document order, owned storage.</summary>
public sealed class PdfJbig2Document
{
    /// <summary>Pages in document order.</summary>
    [JsonPropertyName("pages")] public PdfJbig2Page[] Pages { get; init; } = [];
}

/// <summary>One decoded page with native polarity (1 = black) samples.</summary>
public sealed class PdfJbig2Page
{
    /// <summary>JBIG2 page number.</summary>
    [JsonPropertyName("number")] public uint Number { get; init; }
    /// <summary>Page width in samples.</summary>
    [JsonPropertyName("width")] public uint Width { get; init; }
    /// <summary>Page height in rows.</summary>
    [JsonPropertyName("height")] public uint Height { get; init; }
    /// <summary>T.88 x resolution in pixels per metre; zero means unspecified.</summary>
    [JsonPropertyName("x_resolution")] public uint XResolution { get; init; }
    /// <summary>T.88 y resolution in pixels per metre; zero means unspecified.</summary>
    [JsonPropertyName("y_resolution")] public uint YResolution { get; init; }
    /// <summary>"bilevel" or "color".</summary>
    [JsonPropertyName("pixels_kind")] public string PixelsKind { get; init; } = "bilevel";
    /// <summary>Packed bilevel rows, MSB first, 1 = black; null for color pages.</summary>
    [JsonPropertyName("data")] public byte[]? Data { get; init; }
    /// <summary>Palette entries for color pages; null for bilevel pages.</summary>
    [JsonPropertyName("palette")] public PdfJbig2PaletteColor[]? Palette { get; init; }
    /// <summary>Row-major palette indices for color pages; null for bilevel pages.</summary>
    [JsonPropertyName("indices")] public uint[]? Indices { get; init; }
    /// <summary>Per-index coverage; false means a transparent pixel.</summary>
    [JsonPropertyName("coverage")] public bool[]? Coverage { get; init; }
}

/// <summary>One palette entry retaining source space and component precision.</summary>
public sealed class PdfJbig2PaletteColor
{
    /// <summary>"rgb", "srgb" or "adobe_rgb".</summary>
    [JsonPropertyName("color_space")] public string ColorSpace { get; init; } = "rgb";
    /// <summary>Component precision preserved exactly: 8, 16 or 32.</summary>
    [JsonPropertyName("sample_bits")] public int SampleBits { get; init; }
    /// <summary>The three component values at native precision.</summary>
    [JsonPropertyName("samples")] public uint[] Samples { get; init; } = [];
}

/// <summary>Decoder failure classification; 0..=3 mirror core DecodeError.</summary>
public enum PdfJbig2ErrorKind
{
    /// <summary>The input does not satisfy the supported JBIG2 profile.</summary>
    InvalidData,
    /// <summary>A per-call input, allocation, output, work or count budget was exceeded.</summary>
    ResourceLimit,
    /// <summary>A checked decoder allocation could not be satisfied, including the
    /// bridge-side managed materialization guard.</summary>
    AllocationFailed,
    /// <summary>The input requires an unknown necessary JBIG2 extension.</summary>
    UnknownNecessaryExtension,
    /// <summary>Request-shape failure (malformed JSON, unknown mode, non-base64 globals).</summary>
    BadRequest
}

/// <summary>Core LimitKind discriminants, matching the Python resource strings.</summary>
public enum PdfJbig2LimitKind
{
    /// <summary>Input bytes.</summary>
    Input,
    /// <summary>Checked allocation bytes.</summary>
    Allocation,
    /// <summary>Output bytes.</summary>
    Output,
    /// <summary>Working bytes.</summary>
    Work,
    /// <summary>Segment count.</summary>
    Segments,
    /// <summary>Reference count.</summary>
    References,
    /// <summary>Page count.</summary>
    Pages
}

/// <summary>Typed JBIG2 failure preserving the core detail fields.</summary>
public sealed class PdfJbig2Exception : Exception
{
    /// <summary>Failure classification.</summary>
    public PdfJbig2ErrorKind Kind { get; }
    /// <summary>Decoder diagnostic for InvalidData failures.</summary>
    public string? Detail { get; init; }
    /// <summary>Tripped budget for ResourceLimit failures.</summary>
    public PdfJbig2LimitKind? LimitKind { get; init; }
    /// <summary>The limit value that was exceeded.</summary>
    public ulong? Limit { get; init; }
    /// <summary>Segment number for UnknownNecessaryExtension failures.</summary>
    public uint? Extension { get; init; }
    /// <summary>Creates a typed JBIG2 error.</summary>
    public PdfJbig2Exception(PdfJbig2ErrorKind kind, string message) : base(message) => Kind = kind;
}
