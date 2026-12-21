//! Typed annotation CREATION for new documents (#98).
//!
//! One kind-tagged export complements the primitive-signature constructors in
//! `annotations.rs` without touching them: `oxidize_page_add_annotation_json`
//! accepts a JSON DTO and reaches the core creation types the bridge did not
//! expose (FreeText, Ink, Polygon, Polyline, FileAttachment, Popup, arbitrary
//! QuadPoints markup incl. Squiggly, Line endings, Square/Circle border
//! effects) plus the common `Annotation` options (contents/subject/name/color/
//! border/flags). Opacity (`/CA`) is accepted for polygon/polyline only, the
//! kinds whose core builders support it; other kinds reject it.
//!
//! Complex inputs cross the boundary as JSON (serde), mirroring `forms.rs`.
//! Attachment payloads are base64. Embedded actions and attachment content are
//! stored only: this module never executes, renders or launches anything.
//!
//! Failure classification (C-ABI codes, see `lib.rs`): `NullPointer`,
//! `InvalidUtf8`, `SerializationError` (malformed JSON, unknown enumeration
//! tokens, numeric literals serde_json cannot represent as finite `f64`),
//! `InvalidArgument` (unknown kind, missing/invalid per-kind fields, base64
//! failure, geometry rejected by the core validators). A rejected request has
//! no side effect — nothing is appended to the page.

use std::ffi::CStr;
use std::os::raw::{c_char, c_int};

use base64::{engine::general_purpose::STANDARD, Engine as _};
use oxidize_pdf::annotations::{
    Annotation, AnnotationFlags, BorderStyle, BorderStyleType, CircleAnnotation,
    FileAttachmentAnnotation, FileAttachmentIcon, FreeTextAnnotation, InkAnnotation,
    LineAnnotation, LineEndingStyle, MarkupAnnotation, MarkupType, PolygonAnnotation,
    PolygonBorderStyle, PolygonBorderStyleType, PolylineAnnotation, PolylineLineEndingStyle,
    PopupAnnotation, QuadPoints, SquareAnnotation,
};
use oxidize_pdf::objects::ObjectId;
use oxidize_pdf::text::Font;
use oxidize_pdf::Color;
use serde::Deserialize;

use crate::page::PageHandle;
use crate::{clear_last_error, set_last_error, ErrorCode};

// ── DTOs ──────────────────────────────────────────────────────────────────────

type PointArray = [f64; 2];
type RectArray = [f64; 4];
type RgbArray = [f64; 3];

/// Common `Annotation` options applied after the kind-specific construction.
/// `border` for polygon/polyline routes through the kind's own border style
/// (polygon-local `/BS`, never doubled on the base annotation).
#[derive(Deserialize, Default, Clone)]
struct CommonJson {
    #[serde(default)]
    contents: Option<String>,
    #[serde(default)]
    subject: Option<String>,
    #[serde(default)]
    name: Option<String>,
    #[serde(default)]
    color: Option<RgbArray>,
    #[serde(default)]
    border: Option<BorderJson>,
    #[serde(default)]
    flags: Option<FlagsJson>,
    /// /CA (non-normalized appearance), clamped 0.0..=1.0.
    #[serde(default)]
    opacity: Option<f64>,
}

#[derive(Deserialize, Clone)]
struct BorderJson {
    #[serde(default = "default_border_width")]
    width: f64,
    /// Wire vocabulary; unknown tokens are a `SerializationError` at parse.
    #[serde(default = "default_border_style")]
    style: BorderWire,
    #[serde(default)]
    dash_pattern: Option<Vec<f64>>,
}

/// One wire table per vocabulary (QR #98 finding 3): `rename_all` emits the
/// exact snake_case tokens the previous hand-written tables matched.
#[derive(Deserialize, Clone, Copy)]
#[serde(rename_all = "snake_case")]
enum BorderWire {
    Solid,
    Dashed,
    Beveled,
    Inset,
    Underline,
}

#[derive(Deserialize, Copy, Clone)]
#[serde(rename_all = "snake_case")]
enum EndingWire {
    None,
    Square,
    Circle,
    Diamond,
    OpenArrow,
    ClosedArrow,
    Butt,
    ROpenArrow,
    RClosedArrow,
    Slash,
}

#[derive(Deserialize, Copy, Clone)]
#[serde(rename_all = "snake_case")]
enum IconWire {
    Graph,
    Paperclip,
    #[serde(rename = "pushpin")]
    PushPin,
    Tag,
}

fn default_border_width() -> f64 {
    1.0
}
fn default_border_style() -> BorderWire {
    BorderWire::Solid
}

/// ISO 32000-1 Table 165 flag bits carried as explicit booleans.
#[derive(Deserialize, Default, Clone)]
struct FlagsJson {
    #[serde(default)]
    invisible: bool,
    #[serde(default)]
    hidden: bool,
    #[serde(default)]
    print: bool,
    #[serde(default)]
    no_zoom: bool,
    #[serde(default)]
    no_rotate: bool,
    #[serde(default)]
    no_view: bool,
    #[serde(default)]
    read_only: bool,
    #[serde(default)]
    locked: bool,
    #[serde(default)]
    locked_contents: bool,
}

/// Kind-tagged creation request. Fields irrelevant to a kind are ignored,
/// exactly like `forms.rs::CreateFieldJson`.
#[derive(Deserialize)]
struct AddAnnotationJson {
    /// free_text | ink | polygon | polyline | file_attachment | popup |
    /// highlight | underline | strikeout | squiggly | line | square | circle
    kind: String,
    /// [x, y, width, height] in PDF points. Required except `ink` (the core
    /// recomputes the bbox from the strokes).
    #[serde(default)]
    rect: Option<RectArray>,
    #[serde(default)]
    common: Option<CommonJson>,

    // free_text
    #[serde(default)]
    text: Option<String>,
    #[serde(default)]
    font: Option<String>,
    #[serde(default)]
    font_size: Option<f64>,
    /// 0 left, 1 center, 2 right
    #[serde(default)]
    alignment: Option<i32>,
    #[serde(default)]
    rich_text: Option<String>,
    #[serde(default)]
    default_style: Option<String>,

    // ink / polygon / polyline / line
    #[serde(default)]
    strokes: Option<Vec<Vec<PointArray>>>,
    #[serde(default)]
    vertices: Option<Vec<PointArray>>,
    #[serde(default)]
    start: Option<PointArray>,
    #[serde(default)]
    end: Option<PointArray>,
    #[serde(default)]
    start_ending: Option<EndingWire>,
    #[serde(default)]
    end_ending: Option<EndingWire>,
    #[serde(default)]
    interior_color: Option<RgbArray>,
    #[serde(default)]
    fill_color: Option<RgbArray>,
    #[serde(default)]
    line_width: Option<f64>,

    // file_attachment
    #[serde(default)]
    file_name: Option<String>,
    #[serde(default)]
    payload_base64: Option<String>,
    #[serde(default)]
    mime_type: Option<String>,
    #[serde(default)]
    icon: Option<IconWire>,

    // popup
    #[serde(default)]
    parent_object: Option<u32>,
    #[serde(default)]
    parent_generation: Option<u16>,
    #[serde(default)]
    open: Option<bool>,

    // markup
    /// 8 numbers per quad; when absent, the rect is used as a single quad.
    #[serde(default)]
    quads: Option<Vec<f64>>,
    #[serde(default)]
    author: Option<String>,

    // square / circle
    #[serde(default)]
    cloudy: Option<f64>,
}

// ── Limits ───────────────────────────────────────────────────────────────────

/// Ink strokes per annotation, mirroring the incremental ink editor.
const MAX_INK_STROKES: usize = 4096;
/// Points per ink stroke (matches the incremental ink editor).
const MAX_STROKE_POINTS: usize = 1_000_000;
/// Quad numbers per markup annotation (1024 quads).
const MAX_QUAD_NUMBERS: usize = 8 * 1024;
/// Vertices per polygon/polyline, symmetric with the stroke/quad caps.
const MAX_VERTICES: usize = 65_536;

// ── Mapping helpers ───────────────────────────────────────────────────────────

fn bad_request(message: impl Into<String>) -> c_int {
    set_last_error(message);
    ErrorCode::InvalidArgument as c_int
}

fn rgb(color: &RgbArray) -> Color {
    Color::rgb(color[0], color[1], color[2])
}

impl From<BorderWire> for BorderStyleType {
    fn from(w: BorderWire) -> Self {
        match w {
            BorderWire::Solid => BorderStyleType::Solid,
            BorderWire::Dashed => BorderStyleType::Dashed,
            BorderWire::Beveled => BorderStyleType::Beveled,
            BorderWire::Inset => BorderStyleType::Inset,
            BorderWire::Underline => BorderStyleType::Underline,
        }
    }
}

impl From<BorderWire> for PolygonBorderStyleType {
    fn from(w: BorderWire) -> Self {
        match w {
            BorderWire::Solid => PolygonBorderStyleType::Solid,
            BorderWire::Dashed => PolygonBorderStyleType::Dashed,
            BorderWire::Beveled => PolygonBorderStyleType::Beveled,
            BorderWire::Inset => PolygonBorderStyleType::Inset,
            BorderWire::Underline => PolygonBorderStyleType::Underline,
        }
    }
}

impl From<EndingWire> for LineEndingStyle {
    fn from(w: EndingWire) -> Self {
        match w {
            EndingWire::None => LineEndingStyle::None,
            EndingWire::Square => LineEndingStyle::Square,
            EndingWire::Circle => LineEndingStyle::Circle,
            EndingWire::Diamond => LineEndingStyle::Diamond,
            EndingWire::OpenArrow => LineEndingStyle::OpenArrow,
            EndingWire::ClosedArrow => LineEndingStyle::ClosedArrow,
            EndingWire::Butt => LineEndingStyle::Butt,
            EndingWire::ROpenArrow => LineEndingStyle::ROpenArrow,
            EndingWire::RClosedArrow => LineEndingStyle::RClosedArrow,
            EndingWire::Slash => LineEndingStyle::Slash,
        }
    }
}

impl From<EndingWire> for PolylineLineEndingStyle {
    fn from(w: EndingWire) -> Self {
        match w {
            EndingWire::None => PolylineLineEndingStyle::None,
            EndingWire::Square => PolylineLineEndingStyle::Square,
            EndingWire::Circle => PolylineLineEndingStyle::Circle,
            EndingWire::Diamond => PolylineLineEndingStyle::Diamond,
            EndingWire::OpenArrow => PolylineLineEndingStyle::OpenArrow,
            EndingWire::ClosedArrow => PolylineLineEndingStyle::ClosedArrow,
            EndingWire::Butt => PolylineLineEndingStyle::Butt,
            EndingWire::ROpenArrow => PolylineLineEndingStyle::ROpenArrow,
            EndingWire::RClosedArrow => PolylineLineEndingStyle::RClosedArrow,
            EndingWire::Slash => PolylineLineEndingStyle::Slash,
        }
    }
}

impl From<IconWire> for FileAttachmentIcon {
    fn from(w: IconWire) -> Self {
        match w {
            IconWire::Graph => FileAttachmentIcon::Graph,
            IconWire::Paperclip => FileAttachmentIcon::Paperclip,
            IconWire::PushPin => FileAttachmentIcon::PushPin,
            IconWire::Tag => FileAttachmentIcon::Tag,
        }
    }
}

fn standard_font(name: &str) -> Option<Font> {
    match name {
        "Helvetica" => Some(Font::Helvetica),
        "Helvetica-Bold" => Some(Font::HelveticaBold),
        "Helvetica-Oblique" => Some(Font::HelveticaOblique),
        "Helvetica-BoldOblique" => Some(Font::HelveticaBoldOblique),
        "Times-Roman" => Some(Font::TimesRoman),
        "Times-Bold" => Some(Font::TimesBold),
        "Times-Italic" => Some(Font::TimesItalic),
        "Times-BoldItalic" => Some(Font::TimesBoldItalic),
        "Courier" => Some(Font::Courier),
        "Courier-Bold" => Some(Font::CourierBold),
        "Courier-Oblique" => Some(Font::CourierOblique),
        "Courier-BoldOblique" => Some(Font::CourierBoldOblique),
        "Symbol" => Some(Font::Symbol),
        "ZapfDingbats" => Some(Font::ZapfDingbats),
        _ => None,
    }
}

fn points(list: &[PointArray]) -> Vec<oxidize_pdf::Point> {
    list.iter()
        .map(|p| oxidize_pdf::Point::new(p[0], p[1]))
        .collect()
}

fn opacity_for(kind: &str, common: &Option<CommonJson>) -> Result<Option<f64>, String> {
    match common.as_ref().and_then(|c| c.opacity) {
        None => Ok(None),
        Some(v) if !(0.0..=1.0).contains(&v) => Err("opacity must be within 0.0..=1.0".to_string()),
        // QR #98: /CA exists only on the polygon builders (the base core
        // Annotation has no opacity field); other kinds reject instead of
        // accepting a silent no-op.
        Some(_) if !matches!(kind, "polygon" | "polyline") => Err(format!(
            "opacity is only supported for polygon/polyline (kind {kind:?})"
        )),
        Some(v) => Ok(Some(v)),
    }
}

fn rect_of(dto: &AddAnnotationJson) -> Result<oxidize_pdf::Rectangle, String> {
    let r = dto
        .rect
        .ok_or_else(|| "rect is required for this annotation kind".to_string())?;
    // serde_json guarantees finite components (non-finite literals are a
    // `SerializationError` at parse); only the range needs checking here.
    if r[2] <= 0.0 || r[3] <= 0.0 {
        return Err("rect must have positive width and height".to_string());
    }
    Ok(oxidize_pdf::Rectangle::new(
        oxidize_pdf::Point::new(r[0], r[1]),
        oxidize_pdf::Point::new(r[0] + r[2], r[1] + r[3]),
    ))
}

fn polygon_border(b: &BorderJson) -> PolygonBorderStyle {
    PolygonBorderStyle {
        width: b.width,
        style: b.style.into(),
        dash_pattern: b.dash_pattern.clone(),
    }
}

fn line_width_of(dto: &AddAnnotationJson) -> Result<Option<f64>, String> {
    match dto.line_width {
        Some(w) if w < 0.0 => Err("line_width must be non-negative".to_string()),
        other => Ok(other),
    }
}

// ── Per-kind builders ─────────────────────────────────────────────────────────
//
// Kind-local fields only; contents/subject/name/color/flags are applied once
// centrally (single home per option). Border is applied centrally except for
// polygon/polyline, whose kind-local /BS is written by their builders.

fn build_free_text(
    dto: &AddAnnotationJson,
    common: &Option<CommonJson>,
) -> Result<Annotation, String> {
    let rect = rect_of(dto)?;
    let text = dto
        .text
        .as_deref()
        .ok_or_else(|| "free_text requires text".to_string())?;
    let mut ft = FreeTextAnnotation::new(rect, text);
    if let Some(name) = &dto.font {
        let font = standard_font(name)
            .ok_or_else(|| format!("font must be a Standard-14 name, got {name:?}"))?;
        if dto.font_size.is_some_and(|size| size <= 0.0) {
            return Err("font_size must be positive".to_string());
        }
        // For FreeText the common color drives both the /DA text color and
        // the base /C border color applied centrally.
        let color = common
            .as_ref()
            .and_then(|c| c.color.as_ref())
            .map(rgb)
            .unwrap_or_else(|| Color::rgb(0.0, 0.0, 0.0));
        ft = ft.with_font(font, dto.font_size.unwrap_or(12.0), color);
    }
    if let Some(q) = dto.alignment {
        ft = ft.with_justification(q);
    }
    // rich_text / default_style are public fields without builders.
    ft.rich_text = dto.rich_text.clone();
    ft.default_style = dto.default_style.clone();
    Ok(ft.to_annotation())
}

fn build_ink(dto: &AddAnnotationJson) -> Result<Annotation, String> {
    let strokes = dto
        .strokes
        .as_ref()
        .ok_or_else(|| "ink requires strokes".to_string())?;
    if strokes.is_empty() {
        return Err(format!("ink requires 1..={MAX_INK_STROKES} strokes"));
    }
    if strokes.len() > MAX_INK_STROKES {
        return Err(format!("ink exceeds the {MAX_INK_STROKES}-stroke limit"));
    }
    for stroke in strokes {
        if stroke.is_empty() {
            return Err("ink strokes must not be empty".to_string());
        }
        if stroke.len() > MAX_STROKE_POINTS {
            return Err(format!(
                "an ink stroke exceeds the {MAX_STROKE_POINTS}-point limit"
            ));
        }
    }
    let mut ink = InkAnnotation::new();
    for stroke in strokes {
        ink = ink.add_stroke(points(stroke));
    }
    Ok(ink.to_annotation())
}

fn build_polygonish(
    dto: &AddAnnotationJson,
    kind: &str,
    common: &Option<CommonJson>,
    opacity: Option<f64>,
) -> Result<Annotation, String> {
    let vertices = dto
        .vertices
        .as_ref()
        .ok_or_else(|| format!("{kind} requires vertices"))?;
    if vertices.is_empty() || vertices.len() > MAX_VERTICES {
        return Err(format!("vertices must be 1..={MAX_VERTICES} for {kind}"));
    }
    let width = line_width_of(dto)?;
    let border = common.as_ref().and_then(|c| c.border.as_ref());
    let annotation = match kind {
        "polygon" => {
            let mut poly = PolygonAnnotation::new(points(vertices));
            if let Some(f) = &dto.fill_color {
                poly = poly.with_fill_color(Some(rgb(f)));
            }
            if let Some(w) = width {
                poly = poly.with_line_width(w);
            }
            if let Some(op) = opacity {
                poly = poly.with_opacity(op);
            }
            if let Some(b) = border {
                poly = poly.with_border_style(polygon_border(b));
            }
            poly.to_annotation()
                .map_err(|e| format!("polygon rejected: {e}"))?
        }
        _ => {
            let mut line = PolylineAnnotation::new(points(vertices));
            if let Some(i) = &dto.interior_color {
                line = line.with_interior_color(Some(rgb(i)));
            }
            if let Some(w) = width {
                line = line.with_line_width(w);
            }
            if let Some(op) = opacity {
                line = line.with_opacity(op);
            }
            if let Some(b) = border {
                line = line.with_border_style(polygon_border(b));
            }
            if let (Some(start), Some(end)) = (dto.start_ending, dto.end_ending) {
                line = line.with_endings(start.into(), end.into());
            }
            line.to_annotation()
                .map_err(|e| format!("polyline rejected: {e}"))?
        }
    };
    Ok(annotation)
}

fn build_file_attachment(dto: &AddAnnotationJson) -> Result<Annotation, String> {
    let rect = rect_of(dto)?;
    let file_name = dto
        .file_name
        .as_deref()
        .ok_or_else(|| "file_attachment requires file_name".to_string())?;
    if file_name.is_empty() {
        return Err("file_name must not be empty".to_string());
    }
    if dto.mime_type.as_deref().is_some_and(|m| m.contains('\0')) {
        return Err("mime_type must not contain NUL".to_string());
    }
    let payload = dto
        .payload_base64
        .as_deref()
        .ok_or_else(|| "file_attachment requires payload_base64".to_string())?;
    let bytes = STANDARD
        .decode(payload)
        .map_err(|e| format!("payload_base64 is not valid base64: {e}"))?;
    let mut fa = FileAttachmentAnnotation::new(rect, file_name.to_string(), bytes);
    if let Some(m) = &dto.mime_type {
        fa = fa.with_mime_type(m.clone());
    }
    if let Some(icon) = dto.icon {
        fa = fa.with_icon(icon.into());
    }
    Ok(fa.to_annotation())
}

fn build_popup(dto: &AddAnnotationJson) -> Result<Annotation, String> {
    let rect = rect_of(dto)?;
    let parent = dto
        .parent_object
        .ok_or_else(|| "popup requires parent_object".to_string())?;
    let popup = PopupAnnotation::new(rect)
        .with_parent(ObjectId::new(parent, dto.parent_generation.unwrap_or(0)))
        .with_open(dto.open.unwrap_or(false));
    // QR #98: the popup-local /F carries only the 2-bit NoZoom/NoRotate
    // projection and shadows the base /F during serialization, so color and
    // flags must NOT be routed through the popup builder; the central pass
    // writes the complete flag set on the base annotation.
    popup
        .to_annotation()
        .map_err(|e| format!("popup rejected: {e}"))
}

fn build_markup(dto: &AddAnnotationJson, kind: &str) -> Result<Annotation, String> {
    let rect = rect_of(dto)?;
    let markup_type = match kind {
        "highlight" => MarkupType::Highlight,
        "underline" => MarkupType::Underline,
        "strikeout" => MarkupType::StrikeOut,
        _ => MarkupType::Squiggly,
    };
    let quads = match &dto.quads {
        Some(values) => {
            if values.is_empty() {
                return Err("quads must contain at least one 8-number quad".to_string());
            }
            if values.len() % 8 != 0 {
                return Err("quads must carry exactly 8 numbers per quad".to_string());
            }
            if values.len() > MAX_QUAD_NUMBERS {
                return Err(format!("quads exceed the {MAX_QUAD_NUMBERS}-number limit"));
            }
            QuadPoints {
                points: values.clone(),
            }
        }
        None => QuadPoints::from_rect(&rect),
    };
    let mut m = MarkupAnnotation::new(markup_type, rect, quads);
    if let Some(a) = &dto.author {
        m = m.with_author(a.clone());
    }
    Ok(m.to_annotation())
}

fn build_line(dto: &AddAnnotationJson) -> Result<Annotation, String> {
    let s = dto
        .start
        .ok_or_else(|| "line requires start [x, y]".to_string())?;
    let e = dto
        .end
        .ok_or_else(|| "line requires end [x, y]".to_string())?;
    let mut line = LineAnnotation::new(
        oxidize_pdf::Point::new(s[0], s[1]),
        oxidize_pdf::Point::new(e[0], e[1]),
    );
    if let (Some(start), Some(end)) = (dto.start_ending, dto.end_ending) {
        line = line.with_endings(start.into(), end.into());
    }
    if let Some(i) = &dto.interior_color {
        line = line.with_interior_color(rgb(i));
    }
    Ok(line.to_annotation())
}

fn build_shape(dto: &AddAnnotationJson, kind: &str) -> Result<Annotation, String> {
    let rect = rect_of(dto)?;
    let annotation = match kind {
        "square" => {
            let mut s = SquareAnnotation::new(rect);
            if let Some(i) = &dto.interior_color {
                s = s.with_interior_color(rgb(i));
            }
            if let Some(c) = dto.cloudy {
                s = s.with_cloudy_border(c);
            }
            s.to_annotation()
        }
        _ => {
            let mut c = CircleAnnotation::new(rect);
            if let Some(i) = &dto.interior_color {
                c = c.with_interior_color(rgb(i));
            }
            if let Some(cl) = dto.cloudy {
                c = c.with_cloudy_border(cl);
            }
            c.to_annotation()
        }
    };
    Ok(annotation)
}

fn build_annotation(dto: &AddAnnotationJson) -> Result<Annotation, String> {
    let common = dto.common.clone();
    let opacity = opacity_for(&dto.kind, &common)?;
    let mut annotation = match dto.kind.as_str() {
        "free_text" => build_free_text(dto, &common)?,
        "ink" => build_ink(dto)?,
        kind @ ("polygon" | "polyline") => build_polygonish(dto, kind, &common, opacity)?,
        "file_attachment" => build_file_attachment(dto)?,
        "popup" => build_popup(dto)?,
        kind @ ("highlight" | "underline" | "strikeout" | "squiggly") => build_markup(dto, kind)?,
        "line" => build_line(dto)?,
        kind @ ("square" | "circle") => build_shape(dto, kind)?,
        other => {
            return Err(format!(
                "unsupported creation kind {other:?} (see oxidize_page_add_annotation_json docs)"
            ))
        }
    };

    // Single home for the common options.
    if let Some(common) = &common {
        if let Some(contents) = &common.contents {
            annotation = annotation.with_contents(contents.clone());
        }
        if let Some(subject) = &common.subject {
            annotation = annotation.with_subject(subject.clone());
        }
        if let Some(name) = &common.name {
            annotation = annotation.with_name(name.clone());
        }
        if let Some(c) = &common.color {
            annotation = annotation.with_color(rgb(c));
        }
        // polygon/polyline carry a kind-local /BS inside `properties`, which
        // shadows the base /BS at serialization; their builders consumed the
        // border already, so the central application is skipped for them.
        if !matches!(dto.kind.as_str(), "polygon" | "polyline") {
            if let Some(b) = &common.border {
                annotation = annotation.with_border(BorderStyle {
                    width: b.width,
                    style: b.style.into(),
                    dash_pattern: b.dash_pattern.clone(),
                });
            }
        }
        if let Some(f) = &common.flags {
            annotation = annotation.with_flags(AnnotationFlags {
                invisible: f.invisible,
                hidden: f.hidden,
                print: f.print,
                no_zoom: f.no_zoom,
                no_rotate: f.no_rotate,
                no_view: f.no_view,
                read_only: f.read_only,
                locked: f.locked,
                locked_contents: f.locked_contents,
            });
        }
    }
    Ok(annotation)
}

// ── Export ────────────────────────────────────────────────────────────────────

/// Add a typed annotation to a page from a JSON request (#98 creation gaps
/// G1-G8). One export, kind-tagged DTO, mirroring `forms.rs`.
///
/// # Returns
/// `Success`; or `NullPointer`, `InvalidUtf8`, `SerializationError`
/// (malformed JSON, unknown enumeration tokens, non-representable numeric
/// literals), `InvalidArgument` (unknown kind, missing or invalid per-kind
/// fields, limits exceeded, geometry rejected by core validators), or
/// `Panic`. A failure never appends anything to the page.
///
/// # Safety
/// - `page` must be a valid `PageHandle` pointer.
/// - `json` must be a NUL-terminated UTF-8 C string.
#[no_mangle]
pub unsafe extern "C" fn oxidize_page_add_annotation_json(
    page: *mut PageHandle,
    json: *const c_char,
) -> c_int {
    crate::ffi_guard(move || {
        clear_last_error();
        if page.is_null() || json.is_null() {
            set_last_error("Null pointer provided to oxidize_page_add_annotation_json");
            return ErrorCode::NullPointer as c_int;
        }
        let json_str = match CStr::from_ptr(json).to_str() {
            Ok(s) => s,
            Err(_) => {
                set_last_error("Invalid UTF-8 in annotation JSON");
                return ErrorCode::InvalidUtf8 as c_int;
            }
        };
        let dto: AddAnnotationJson = match serde_json::from_str(json_str) {
            Ok(v) => v,
            Err(e) => {
                set_last_error(format!("Invalid annotation JSON: {e}"));
                return ErrorCode::SerializationError as c_int;
            }
        };
        match build_annotation(&dto) {
            Ok(annotation) => {
                (*page).inner.add_annotation(annotation);
                ErrorCode::Success as c_int
            }
            Err(message) => bad_request(message),
        }
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::ffi::CString;

    unsafe fn new_page() -> *mut PageHandle {
        crate::page::oxidize_page_create(595.0, 842.0)
    }

    unsafe fn add(page: *mut PageHandle, json: &str) -> c_int {
        let c = CString::new(json).unwrap();
        oxidize_page_add_annotation_json(page, c.as_ptr())
    }

    /// Collapse writer line-wrapping so assertions target VALUES, not spacing.
    fn spaced(t: &str) -> String {
        t.split_whitespace().collect::<Vec<_>>().join(" ")
    }

    unsafe fn page_bytes(page: *mut PageHandle) -> Vec<u8> {
        let doc = crate::document::oxidize_document_create();
        assert_eq!(crate::document::oxidize_document_add_page(doc, page), 0);
        let bytes = (*doc).inner.to_bytes().unwrap();
        crate::document::oxidize_document_free(doc);
        bytes
    }

    #[test]
    fn null_page_returns_null_pointer() {
        unsafe {
            assert_eq!(
                add(std::ptr::null_mut(), "{}"),
                ErrorCode::NullPointer as c_int
            );
        }
    }

    #[test]
    fn malformed_json_is_serialization_error() {
        unsafe {
            let page = new_page();
            assert_eq!(
                add(page, "{not json"),
                ErrorCode::SerializationError as c_int
            );
            assert_eq!((*page).inner.annotations().len(), 0);
            crate::page::oxidize_page_free(page);
        }
    }

    #[test]
    fn unknown_kind_is_invalid_argument_and_leaves_page_untouched() {
        unsafe {
            let page = new_page();
            assert_eq!(
                add(page, r#"{"kind":"caret","rect":[0,0,10,10]}"#),
                ErrorCode::InvalidArgument as c_int
            );
            assert_eq!((*page).inner.annotations().len(), 0);
            crate::page::oxidize_page_free(page);
        }
    }

    #[test]
    fn free_text_round_trips_subtype_contents_da_and_quadding() {
        unsafe {
            let page = new_page();
            let code = add(
                page,
                r#"{"kind":"free_text","rect":[10,20,200,40],"text":"hello","font":"Times-Bold","font_size":11,"alignment":1,"rich_text":"<b>hi</b>","common":{"name":"ft-1"}}"#,
            );
            assert_eq!(code, ErrorCode::Success as c_int);
            let bytes = page_bytes(page);
            let text = String::from_utf8_lossy(&bytes);
            assert!(text.contains("/Subtype /FreeText"), "{text}");
            assert!(text.contains("(hello)"), "contents missing");
            assert!(text.contains("/DA (/Times-Bold 11 Tf"), "DA missing");
            assert!(text.contains("/Q 1"), "quadding missing");
            assert!(text.contains("/RC"), "rich text field missing");
            assert!(text.contains("/NM (ft-1)"), "name missing");
        }
    }

    #[test]
    fn polygon_rejects_under_three_vertices_without_touching_page() {
        unsafe {
            let page = new_page();
            let code = add(page, r#"{"kind":"polygon","vertices":[[0,0],[10,10]]}"#);
            assert_eq!(code, ErrorCode::InvalidArgument as c_int);
            assert_eq!((*page).inner.annotations().len(), 0);
            crate::page::oxidize_page_free(page);
        }
    }

    #[test]
    fn polygon_and_polyline_serialize_validated_geometry() {
        unsafe {
            let page = new_page();
            assert_eq!(
                add(
                    page,
                    r#"{"kind":"polygon","vertices":[[0,0],[10,0],[5,9]],"fill_color":[1,0,0],"common":{"color":[0,0,1],"border":{"width":2,"style":"dashed","dash_pattern":[3,2]},"opacity":0.5}}"#,
                ),
                ErrorCode::Success as c_int
            );
            assert_eq!(
                add(
                    page,
                    r#"{"kind":"polyline","vertices":[[0,0],[10,10],[20,0]],"start_ending":"open_arrow","end_ending":"closed_arrow","interior_color":[0,1,0]}"#,
                ),
                ErrorCode::Success as c_int
            );
            let bytes = page_bytes(page);
            let text = spaced(&String::from_utf8_lossy(&bytes));
            assert!(text.contains("/Subtype /Polygon"));
            assert!(text.contains("/Vertices [0 0 10 0 5 9]"), "{text}");
            assert!(text.contains("/IC [1 0 0]"), "polygon fill missing");
            assert!(text.contains("/CA 0.5"), "opacity missing");
            assert!(
                text.contains("/BS << /D [3 2] /S /D /W 2 >>"),
                "polygon border missing"
            );
            assert!(text.contains("/Subtype /PolyLine"));
            assert!(
                text.contains("/LE [/OpenArrow /ClosedArrow]"),
                "endings missing"
            );
        }
    }

    #[test]
    fn ink_serializes_strokes_and_tight_bbox() {
        unsafe {
            let page = new_page();
            assert_eq!(
                add(
                    page,
                    r#"{"kind":"ink","strokes":[[[10,20],[30,40]],[[50,60]]],"common":{"color":[1,1,0]}}"#,
                ),
                ErrorCode::Success as c_int
            );
            let bytes = page_bytes(page);
            let text = spaced(&String::from_utf8_lossy(&bytes));
            assert!(text.contains("/Subtype /Ink"), "{text}");
            assert!(
                text.contains("/InkList [[10 20 30 40] [50 60]]"),
                "inklist missing: {text}"
            );
            assert!(text.contains("/Rect [10 20 50 60]"), "tight bbox missing");
        }
    }

    #[test]
    fn file_attachment_embeds_exact_payload_as_indirect_stream() {
        unsafe {
            let page = new_page();
            let payload = STANDARD.encode(b"attach me");
            assert_eq!(
                add(
                    page,
                    &format!(
                        r#"{{"kind":"file_attachment","rect":[5,5,20,20],"file_name":"note.txt","payload_base64":"{payload}","mime_type":"text/plain","icon":"paperclip"}}"#
                    ),
                ),
                ErrorCode::Success as c_int
            );
            let bytes = page_bytes(page);
            let text = spaced(&String::from_utf8_lossy(&bytes));
            assert!(text.contains("/Subtype /FileAttachment"));
            assert!(
                text.contains("/FS << /EF << /F "),
                "filespec EF reference missing: {text}"
            );
            assert!(text.contains("/F (note.txt)"), "filespec name missing");
            assert!(
                text.contains("/Type /EmbeddedFile") && text.contains("text#2Fplain"),
                "MIME-escaped embedded-file stream missing"
            );
            assert!(text.contains("/Name /Paperclip"), "icon missing");
            assert!(
                bytes.windows(9).any(|w| w == b"attach me"),
                "payload bytes missing from the saved document"
            );
        }
    }

    #[test]
    fn invalid_base64_is_invalid_argument_without_touching_page() {
        unsafe {
            let page = new_page();
            assert_eq!(
                add(
                    page,
                    r#"{"kind":"file_attachment","rect":[5,5,20,20],"file_name":"a","payload_base64":"@@@bad@@@"}"#,
                ),
                ErrorCode::InvalidArgument as c_int
            );
            assert_eq!((*page).inner.annotations().len(), 0);
            crate::page::oxidize_page_free(page);
        }
    }

    #[test]
    fn popup_serializes_parent_open_and_flags() {
        unsafe {
            let page = new_page();
            assert_eq!(
                add(
                    page,
                    r#"{"kind":"popup","rect":[0,0,100,50],"parent_object":7,"parent_generation":1,"open":true,"common":{"flags":{"no_zoom":true,"no_rotate":true},"contents":"help"}}"#,
                ),
                ErrorCode::Success as c_int
            );
            let bytes = page_bytes(page);
            let text = spaced(&String::from_utf8_lossy(&bytes));
            assert!(text.contains("/Subtype /Popup"), "{text}");
            assert!(text.contains("/Parent 7 1 R"), "parent ref missing");
            assert!(text.contains("/Open true"), "open missing");
            assert!(text.contains("/F 24"), "flag bits missing"); // 1<<3 | 1<<4
            assert!(text.contains("(help)"), "contents missing");
        }
    }

    #[test]
    fn markup_accepts_arbitrary_quads_and_author() {
        unsafe {
            let page = new_page();
            assert_eq!(
                add(
                    page,
                    r#"{"kind":"squiggly","rect":[0,0,40,20],"quads":[0,0,40,0,40,20,0,20, 5,5,15,5,15,15,5,15],"author":"reviewer","common":{"contents":"why"}}"#,
                ),
                ErrorCode::Success as c_int
            );
            let bytes = page_bytes(page);
            let text = spaced(&String::from_utf8_lossy(&bytes));
            assert!(text.contains("/Subtype /Squiggly"), "{text}");
            assert!(text.contains("/T (reviewer)"), "author missing");
            assert!(
                text.contains("/QuadPoints [0 0 40 0 40 20 0 20 5 5 15 5 15 15 5 15]"),
                "arbitrary quads missing"
            );
        }
    }

    #[test]
    fn line_endings_and_interior_color_serialize() {
        unsafe {
            let page = new_page();
            assert_eq!(
                add(
                    page,
                    r#"{"kind":"line","start":[0,0],"end":[30,40],"start_ending":"butt","end_ending":"r_closed_arrow","interior_color":[0.5,0.25,0.125]}"#,
                ),
                ErrorCode::Success as c_int
            );
            let bytes = page_bytes(page);
            let text = spaced(&String::from_utf8_lossy(&bytes));
            assert!(text.contains("/Subtype /Line"));
            assert!(
                text.contains("/LE [/Butt /RClosedArrow]"),
                "endings missing: {text}"
            );
            assert!(
                text.contains("/IC [0.5 0.25 0.125]"),
                "interior missing: {text}"
            );
        }
    }

    #[test]
    fn square_cloudy_and_circle_interior_serialize() {
        unsafe {
            let page = new_page();
            assert_eq!(
                add(
                    page,
                    r#"{"kind":"square","rect":[0,0,30,30],"cloudy":1.5,"interior_color":[1,0,0]}"#
                ),
                ErrorCode::Success as c_int
            );
            assert_eq!(
                add(
                    page,
                    r#"{"kind":"circle","rect":[40,40,30,30],"interior_color":[0,1,0]}"#
                ),
                ErrorCode::Success as c_int
            );
            let bytes = page_bytes(page);
            let text = spaced(&String::from_utf8_lossy(&bytes));
            assert!(text.contains("/Subtype /Square"));
            assert!(
                text.contains("/BE << /I 1.5 /S /C >>"),
                "cloudy border missing: {text}"
            );
            assert!(text.contains("/Subtype /Circle"));
        }
    }

    #[test]
    fn popup_full_flag_set_survives_serialization() {
        // QR #98: the popup-local /F is a 2-bit projection that shadowed the
        // base flags; the central pass must carry the complete set (Print=4,
        // NoZoom=8, Locked=128 -> 140).
        unsafe {
            let page = new_page();
            let code = add(
                page,
                r#"{"kind":"popup","rect":[0,0,100,50],"parent_object":6,"common":{"flags":{"print":true,"no_zoom":true,"locked":true}}}"#,
            );
            assert_eq!(code, ErrorCode::Success as c_int);
            let bytes = page_bytes(page);
            let text = spaced(&String::from_utf8_lossy(&bytes));
            assert!(text.contains("/F 140"), "complete flag set missing: {text}");
        }
    }

    #[test]
    fn opacity_is_rejected_outside_polygon_kinds() {
        unsafe {
            let page = new_page();
            let code = add(
                page,
                r#"{"kind":"free_text","rect":[0,0,40,20],"text":"t","common":{"opacity":0.5}}"#,
            );
            assert_eq!(
                code,
                ErrorCode::InvalidArgument as c_int,
                "unsupported opacity must reject, not no-op"
            );
            assert_eq!((*page).inner.annotations().len(), 0);
            crate::page::oxidize_page_free(page);
        }
    }

    #[test]
    fn file_attachment_rejects_empty_name_and_nul_mime() {
        unsafe {
            let page = new_page();
            let code = add(
                page,
                r#"{"kind":"file_attachment","rect":[0,0,10,10],"file_name":"","payload_base64":"AA=="}"#,
            );
            assert_eq!(code, ErrorCode::InvalidArgument as c_int);
            let code = add(
                page,
                r#"{"kind":"file_attachment","rect":[0,0,10,10],"file_name":"a","payload_base64":"AA==","mime_type":"text\u0000plain"}"#,
            );
            assert_eq!(
                code,
                ErrorCode::InvalidArgument as c_int,
                "NUL MIME must be rejected before it poisons later saves"
            );
            assert_eq!((*page).inner.annotations().len(), 0);
            crate::page::oxidize_page_free(page);
        }
    }

    #[test]
    fn limits_report_their_own_conditions() {
        unsafe {
            let page = new_page();
            let strokes = {
                let mut v = String::from("[");
                for i in 0..(MAX_INK_STROKES + 1) {
                    if i > 0 {
                        v.push(',');
                    }
                    v.push_str("[[1,2]]");
                }
                v.push(']');
                v
            };
            let code = add(page, &format!(r#"{{"kind":"ink","strokes":{strokes}}}"#));
            assert_eq!(code, ErrorCode::InvalidArgument as c_int);
            let quads = vec!["1"; MAX_QUAD_NUMBERS + 1].join(",");
            let code = add(
                page,
                &format!(r#"{{"kind":"squiggly","rect":[0,0,10,10],"quads":[{quads}]}}"#),
            );
            assert_eq!(code, ErrorCode::InvalidArgument as c_int);
            let code = add(page, r#"{"kind":"rect-nope","rect":[0,0,-5,5]}"#);
            assert_eq!(
                code,
                ErrorCode::InvalidArgument as c_int,
                "unknown kind first"
            );
            let code = add(page, r#"{"kind":"free_text","rect":[0,0,-5,5],"text":"t"}"#);
            assert_eq!(code, ErrorCode::InvalidArgument as c_int);
            assert_eq!((*page).inner.annotations().len(), 0);
            crate::page::oxidize_page_free(page);
        }
    }
}
