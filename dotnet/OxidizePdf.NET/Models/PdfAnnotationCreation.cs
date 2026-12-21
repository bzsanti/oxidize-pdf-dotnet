using System.Text.Json;
using System.Text.Json.Serialization;

namespace OxidizePdf.NET.Models;

/// <summary>
/// Common creation options shared by every annotation kind exposed through
/// <see cref="PdfPage.AddFreeText"/> and friends (#98). Maps to the
/// <c>common</c> section of the native annotation-creation DTO.
/// </summary>
public sealed class PdfAnnotationOptions
{
    /// <summary>Annotation /Contents text.</summary>
    public string? Contents { get; init; }

    /// <summary>Annotation /Subject.</summary>
    public string? Subject { get; init; }

    /// <summary>Annotation /NM modification name.</summary>
    public string? Name { get; init; }

    /// <summary>Border/appearance color; components in [0.0, 1.0].</summary>
    public (double R, double G, double B)? Color { get; init; }

    /// <summary>Border style; omitted when null.</summary>
    public PdfAnnotationBorder? Border { get; init; }

    /// <summary>ISO 32000-1 Table 165 flag bits.</summary>
    public PdfAnnotationFlags? Flags { get; init; }

    /// <summary>
    /// /CA non-normalized appearance in [0.0, 1.0]; omitted when null. Only
    /// <c>AddPolygon</c>/<c>AddPolyline</c> support it: the core has no opacity
    /// field on the base annotation, so other kinds reject the request
    /// (QR #98: no silent no-op).
    /// </summary>
    public double? Opacity { get; init; }

    internal Dictionary<string, object?> ToDto()
    {
        var dto = new Dictionary<string, object?>();
        if (Contents is not null) dto["contents"] = Contents;
        if (Subject is not null) dto["subject"] = Subject;
        if (Name is not null) dto["name"] = Name;
        if (Color is { } c) dto["color"] = new[] { c.R, c.G, c.B };
        if (Border is not null) dto["border"] = Border.ToDto();
        if (Flags is { } f)
        {
            dto["flags"] = new Dictionary<string, object>
            {
                ["invisible"] = f.HasFlag(PdfAnnotationFlags.Invisible),
                ["hidden"] = f.HasFlag(PdfAnnotationFlags.Hidden),
                ["print"] = f.HasFlag(PdfAnnotationFlags.Print),
                ["no_zoom"] = f.HasFlag(PdfAnnotationFlags.NoZoom),
                ["no_rotate"] = f.HasFlag(PdfAnnotationFlags.NoRotate),
                ["no_view"] = f.HasFlag(PdfAnnotationFlags.NoView),
                ["read_only"] = f.HasFlag(PdfAnnotationFlags.ReadOnly),
                ["locked"] = f.HasFlag(PdfAnnotationFlags.Locked),
                ["locked_contents"] = f.HasFlag(PdfAnnotationFlags.LockedContents),
            };
        }
        if (Opacity is not null) dto["opacity"] = Opacity;
        return dto;
    }
}

/// <summary>Annotation border (/BS) options.</summary>
public sealed class PdfAnnotationBorder
{
    /// <summary>Border width in points (default 1.0).</summary>
    public double Width { get; init; } = 1.0;

    /// <summary>Border style (default solid).</summary>
    public PdfAnnotationBorderStyle Style { get; init; } = PdfAnnotationBorderStyle.Solid;

    /// <summary>Dash pattern for dashed borders; null uses the viewer default.</summary>
    public double[]? DashPattern { get; init; }

    internal Dictionary<string, object?> ToDto() => new()
    {
        ["width"] = Width,
        ["style"] = Style.ToWireName(),
        ["dash_pattern"] = DashPattern,
    };
}

/// <summary>ISO 32000-1 Table 165 annotation flag bits.</summary>
[Flags]
public enum PdfAnnotationFlags
{
    /// <summary>No flag bits set.</summary>
    None = 0,
    /// <summary>Invisible flag bit.</summary>
    Invisible = 1 << 0,
    /// <summary>Hidden flag bit.</summary>
    Hidden = 1 << 1,
    /// <summary>Print flag bit.</summary>
    Print = 1 << 2,
    /// <summary>NoZoom flag bit.</summary>
    NoZoom = 1 << 3,
    /// <summary>NoRotate flag bit.</summary>
    NoRotate = 1 << 4,
    /// <summary>NoView flag bit.</summary>
    NoView = 1 << 5,
    /// <summary>ReadOnly flag bit.</summary>
    ReadOnly = 1 << 6,
    /// <summary>Locked flag bit.</summary>
    Locked = 1 << 7,
    /// <summary>LockedContents flag bit.</summary>
    LockedContents = 1 << 9,
}

/// <summary>Border style types (/BS /S).</summary>
public enum PdfAnnotationBorderStyle
{
    /// <summary>Solid border (/S /S).</summary>
    Solid,
    /// <summary>Dashed border with optional dash pattern.</summary>
    Dashed,
    /// <summary>Beveled border.</summary>
    Beveled,
    /// <summary>Inset border.</summary>
    Inset,
    /// <summary>Underline border.</summary>
    Underline,
}

/// <summary>Markup kinds selectable at creation (#98 G6).</summary>
public enum PdfMarkupKind
{
    /// <summary>Highlight markup.</summary>
    Highlight,
    /// <summary>Underline markup.</summary>
    Underline,
    /// <summary>Strikeout markup.</summary>
    StrikeOut,
    /// <summary>Squiggly underline markup.</summary>
    Squiggly,
}

/// <summary>Geometric shape kinds for <see cref="PdfPage.AddAnnotationShape"/>.</summary>
public enum PdfShapeKind
{
    /// <summary>Closed rectangle (/Subtype /Square).</summary>
    Square,
    /// <summary>Closed ellipse (/Subtype /Circle).</summary>
    Circle,
}

/// <summary>FileAttachment appearance icon (/Name).</summary>
public enum PdfFileAttachmentIcon
{
    /// <summary>Graph icon.</summary>
    Graph,
    /// <summary>Paperclip icon.</summary>
    Paperclip,
    /// <summary>Push-pin icon.</summary>
    PushPin,
    /// <summary>Tag icon.</summary>
    Tag,
}

internal static class PdfAnnotationWireNames
{
    public static string ToWireName(this PdfAnnotationBorderStyle style) => style switch
    {
        PdfAnnotationBorderStyle.Solid => "solid",
        PdfAnnotationBorderStyle.Dashed => "dashed",
        PdfAnnotationBorderStyle.Beveled => "beveled",
        PdfAnnotationBorderStyle.Inset => "inset",
        PdfAnnotationBorderStyle.Underline => "underline",
        _ => throw new ArgumentOutOfRangeException(nameof(style), style, "Undefined border style."),
    };

    /// <summary>Wire name for the creation DTO; reuses the editor-side
    /// <see cref="PdfAnnotationLineEnding"/> enum (single managed concept).</summary>
    public static string ToWireName(this PdfAnnotationLineEnding ending) => ending switch
    {
        PdfAnnotationLineEnding.None => "none",
        PdfAnnotationLineEnding.Square => "square",
        PdfAnnotationLineEnding.Circle => "circle",
        PdfAnnotationLineEnding.Diamond => "diamond",
        PdfAnnotationLineEnding.OpenArrow => "open_arrow",
        PdfAnnotationLineEnding.ClosedArrow => "closed_arrow",
        PdfAnnotationLineEnding.Butt => "butt",
        PdfAnnotationLineEnding.ROpenArrow => "r_open_arrow",
        PdfAnnotationLineEnding.RClosedArrow => "r_closed_arrow",
        PdfAnnotationLineEnding.Slash => "slash",
        _ => throw new ArgumentOutOfRangeException(nameof(ending), ending, "Undefined line ending."),
    };

    public static string ToWireName(this PdfMarkupKind kind) => kind switch
    {
        PdfMarkupKind.Highlight => "highlight",
        PdfMarkupKind.Underline => "underline",
        PdfMarkupKind.StrikeOut => "strikeout",
        PdfMarkupKind.Squiggly => "squiggly",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind,
            "Undefined markup kind; only the four core-creation kinds are supported."),
    };

    public static string ToWireName(this PdfShapeKind kind) => kind switch
    {
        PdfShapeKind.Square => "square",
        PdfShapeKind.Circle => "circle",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Undefined shape kind."),
    };

    public static string ToWireName(this PdfFileAttachmentIcon icon) => icon switch
    {
        PdfFileAttachmentIcon.Graph => "graph",
        PdfFileAttachmentIcon.Paperclip => "paperclip",
        PdfFileAttachmentIcon.PushPin => "pushpin",
        PdfFileAttachmentIcon.Tag => "tag",
        _ => throw new ArgumentOutOfRangeException(nameof(icon), icon, "Undefined attachment icon."),
    };
}

/// <summary>
/// Builds the kind-tagged JSON payload for
/// <c>oxidize_page_add_annotation_json</c>. Internal so the wire schema stays
/// owned by one place; public surfaces only take typed options.
/// </summary>
internal static class PdfAnnotationJson
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Build(
        string kind,
        double[]? rect,
        Dictionary<string, object?>? fields,
        PdfAnnotationOptions? common)
    {
        var payload = new Dictionary<string, object?> { ["kind"] = kind };
        if (rect is not null) payload["rect"] = rect;
        if (fields is not null)
        {
            foreach (var (key, value) in fields) payload[key] = value;
        }
        if (common is not null)
        {
            var commonDto = common.ToDto();
            if (commonDto.Count > 0) payload["common"] = commonDto;
        }
        return JsonSerializer.Serialize(payload, SerializerOptions);
    }
}
