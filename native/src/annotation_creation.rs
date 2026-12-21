//! Typed annotation CREATION for new documents (#98).
//!
//! One kind-tagged export complements the primitive-signature constructors in
//! `annotations.rs` without touching them: `oxidize_page_add_annotation_json`
//! accepts a JSON DTO and reaches the core creation types the bridge did not
//! expose (FreeText, Ink, Polygon, Polyline, FileAttachment, Popup, arbitrary
//! QuadPoints markup incl. Squiggly, Line endings, Square/Circle border
//! effects) plus the common `Annotation` options (contents/subject/name/color/
//! border/flags/opacity).
//!
//! Complex inputs cross the boundary as JSON (serde), mirroring `forms.rs`.
//! Attachment payloads are base64. Embedded actions and attachment content are
//! stored only: this module never executes, renders or launches anything.
//!
//! Failure classification (C-ABI codes, see `lib.rs`): `NullPointer`,
//! `InvalidUtf8`, `SerializationError` (malformed JSON), `InvalidArgument`
//! (unknown kind, missing/invalid per-kind fields, base64 failure, geometry
//! rejected by the core validators). A rejected request has no side effect —
//! nothing is appended to the page.

use std::ffi::CStr;
use std::os::raw::{c_char, c_int};

use base64::{engine::general_purpose::STANDARD, Engine as _};
use oxidize_pdf::annotations::{
    Annotation, AnnotationFlags, BorderStyle, BorderStyleType, CircleAnnotation,
    FileAttachmentAnnotation, FileAttachmentIcon, FreeTextAnnotation, InkAnnotation,
    LineAnnotation, LineEndingStyle, MarkupAnnotation, MarkupType, PolygonAnnotation,
    PolygonBorderStyle, PolygonBorderStyleType, PolylineAnnotation, PolylineLineEndingStyle,
    PopupAnnotation, PopupFlags, QuadPoints, SquareAnnotation,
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
    /// solid | dashed | beveled | inset | underline
    #[serde(default = "default_border_style")]
    style: String,
    #[serde(default)]
    dash_pattern: Option<Vec<f64>>,
}

fn default_border_width() -> f64 {
    1.0
}
fn default_border_style() -> String {
    "solid".to_string()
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
    /// 10-name line-ending vocabulary (`none`..`slash`), start and end.
    #[serde(default)]
    start_ending: Option<String>,
    #[serde(default)]
    end_ending: Option<String>,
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
    /// graph | paperclip | pushpin | tag
    #[serde(default)]
    icon: Option<String>,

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

// ── Mapping helpers ───────────────────────────────────────────────────────────

fn bad_request(message: impl Into<String>) -> c_int {
    set_last_error(message);
    ErrorCode::InvalidArgument as c_int
}

fn rgb(color: &RgbArray) -> Color {
    Color::rgb(color[0], color[1], color[2])
}

fn all_finite<'a>(values: impl IntoIterator<Item = &'a f64>) -> bool {
    values.into_iter().all(|v| v.is_finite())
}

fn border_style_type(name: &str) -> Option<BorderStyleType> {
    match name {
        "solid" => Some(BorderStyleType::Solid),
        "dashed" => Some(BorderStyleType::Dashed),
        "beveled" => Some(BorderStyleType::Beveled),
        "inset" => Some(BorderStyleType::Inset),
        "underline" => Some(BorderStyleType::Underline),
        _ => None,
    }
}

fn polygon_border_style(name: &str) -> Option<PolygonBorderStyleType> {
    match name {
        "solid" => Some(PolygonBorderStyleType::Solid),
        "dashed" => Some(PolygonBorderStyleType::Dashed),
        "beveled" => Some(PolygonBorderStyleType::Beveled),
        "inset" => Some(PolygonBorderStyleType::Inset),
        "underline" => Some(PolygonBorderStyleType::Underline),
        _ => None,
    }
}

fn line_ending(name: &str) -> Option<LineEndingStyle> {
    match name {
        "none" => Some(LineEndingStyle::None),
        "square" => Some(LineEndingStyle::Square),
        "circle" => Some(LineEndingStyle::Circle),
        "diamond" => Some(LineEndingStyle::Diamond),
        "open_arrow" => Some(LineEndingStyle::OpenArrow),
        "closed_arrow" => Some(LineEndingStyle::ClosedArrow),
        "butt" => Some(LineEndingStyle::Butt),
        "r_open_arrow" => Some(LineEndingStyle::ROpenArrow),
        "r_closed_arrow" => Some(LineEndingStyle::RClosedArrow),
        "slash" => Some(LineEndingStyle::Slash),
        _ => None,
    }
}

fn polyline_ending(name: &str) -> Option<PolylineLineEndingStyle> {
    match name {
        "none" => Some(PolylineLineEndingStyle::None),
        "square" => Some(PolylineLineEndingStyle::Square),
        "circle" => Some(PolylineLineEndingStyle::Circle),
        "diamond" => Some(PolylineLineEndingStyle::Diamond),
        "open_arrow" => Some(PolylineLineEndingStyle::OpenArrow),
        "closed_arrow" => Some(PolylineLineEndingStyle::ClosedArrow),
        "butt" => Some(PolylineLineEndingStyle::Butt),
        "r_open_arrow" => Some(PolylineLineEndingStyle::ROpenArrow),
        "r_closed_arrow" => Some(PolylineLineEndingStyle::RClosedArrow),
        "slash" => Some(PolylineLineEndingStyle::Slash),
        _ => None,
    }
}

fn file_icon(name: &str) -> Option<FileAttachmentIcon> {
    match name {
        "graph" => Some(FileAttachmentIcon::Graph),
        "paperclip" => Some(FileAttachmentIcon::Paperclip),
        "pushpin" => Some(FileAttachmentIcon::PushPin),
        "tag" => Some(FileAttachmentIcon::Tag),
        _ => None,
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

fn opacity_of(common: &Option<CommonJson>) -> Result<Option<f64>, String> {
    match common.as_ref().and_then(|c| c.opacity) {
        Some(op) if !op.is_finite() || !(0.0..=1.0).contains(&op) => {
            Err("opacity must be finite and within 0.0..=1.0".to_string())
        }
        other => Ok(other),
    }
}

// ── Construction ──────────────────────────────────────────────────────────────

fn build_annotation(dto: &AddAnnotationJson) -> Result<Annotation, String> {
    let rect_of = || -> Result<oxidize_pdf::Rectangle, String> {
        let r = dto
            .rect
            .ok_or_else(|| "rect is required for this annotation kind".to_string())?;
        if !all_finite(r.iter()) || r[2] <= 0.0 || r[3] <= 0.0 {
            return Err("rect must be finite with positive width and height".to_string());
        }
        Ok(oxidize_pdf::Rectangle::new(
            oxidize_pdf::Point::new(r[0], r[1]),
            oxidize_pdf::Point::new(r[0] + r[2], r[1] + r[3]),
        ))
    };
    let common = dto.common.clone();
    // polygon/polyline carry a polygon-local /BS; applying the base border too
    // would double the key, so the common border routes to their own setter.
    let consumes_border = matches!(dto.kind.as_str(), "polygon" | "polyline");

    let annotation: Annotation = match dto.kind.as_str() {
        "free_text" => {
            let rect = rect_of()?;
            let text = dto
                .text
                .as_deref()
                .ok_or_else(|| "free_text requires text".to_string())?;
            let mut ft = FreeTextAnnotation::new(rect, text);
            if let Some(name) = &dto.font {
                let font = standard_font(name)
                    .ok_or_else(|| format!("font must be a Standard-14 name, got {name:?}"))?;
                let size = dto.font_size.unwrap_or(12.0);
                if !size.is_finite() || size <= 0.0 {
                    return Err("font_size must be finite and positive".to_string());
                }
                let color = common
                    .as_ref()
                    .and_then(|c| c.color.as_ref())
                    .map(rgb)
                    .unwrap_or_else(|| Color::rgb(0.0, 0.0, 0.0));
                ft = ft.with_font(font, size, color);
            }
            if let Some(q) = dto.alignment {
                ft = ft.with_justification(q);
            }
            // rich_text / default_style are public fields without builders.
            ft.rich_text = dto.rich_text.clone();
            ft.default_style = dto.default_style.clone();
            ft.to_annotation()
        }
        "ink" => {
            let strokes = dto
                .strokes
                .as_ref()
                .ok_or_else(|| "ink requires strokes".to_string())?;
            if strokes.is_empty() || strokes.len() > 4096 {
                return Err("ink needs 1..=4096 strokes".to_string());
            }
            for stroke in strokes {
                if stroke.is_empty()
                    || stroke.len() > 1_000_000
                    || !stroke.iter().all(|p| all_finite(p.iter()))
                {
                    return Err("each ink stroke needs finite points".to_string());
                }
            }
            let mut ink = InkAnnotation::new();
            for stroke in strokes {
                ink = ink.add_stroke(points(stroke));
            }
            ink.to_annotation()
        }
        "polygon" => {
            let vertices = dto
                .vertices
                .as_ref()
                .ok_or_else(|| "polygon requires vertices".to_string())?;
            let mut poly = PolygonAnnotation::new(points(vertices));
            if let Some(c) = common.as_ref().and_then(|c| c.color.as_ref()) {
                poly = poly.with_line_color(Some(rgb(c)));
            }
            if let Some(f) = &dto.fill_color {
                poly = poly.with_fill_color(Some(rgb(f)));
            }
            if let Some(w) = dto.line_width {
                if !w.is_finite() || w < 0.0 {
                    return Err("line_width must be finite and non-negative".to_string());
                }
                poly = poly.with_line_width(w);
            }
            if let Some(op) = opacity_of(&common)? {
                poly = poly.with_opacity(op);
            }
            if let Some(b) = common.as_ref().and_then(|c| c.border.as_ref()) {
                poly = poly.with_border_style(polygon_border(b)?);
            }
            poly.to_annotation()
                .map_err(|e| format!("polygon rejected: {e}"))?
        }
        "polyline" => {
            let vertices = dto
                .vertices
                .as_ref()
                .ok_or_else(|| "polyline requires vertices".to_string())?;
            let mut line = PolylineAnnotation::new(points(vertices));
            if let Some(c) = common.as_ref().and_then(|c| c.color.as_ref()) {
                line = line.with_line_color(Some(rgb(c)));
            }
            if let Some(i) = &dto.interior_color {
                line = line.with_interior_color(Some(rgb(i)));
            }
            if let Some(w) = dto.line_width {
                if !w.is_finite() || w < 0.0 {
                    return Err("line_width must be finite and non-negative".to_string());
                }
                line = line.with_line_width(w);
            }
            if let Some(op) = opacity_of(&common)? {
                line = line.with_opacity(op);
            }
            if let Some(b) = common.as_ref().and_then(|c| c.border.as_ref()) {
                line = line.with_border_style(polygon_border(b)?);
            }
            if let (Some(start), Some(end)) = (&dto.start_ending, &dto.end_ending) {
                line = line.with_endings(
                    polyline_ending(start)
                        .ok_or_else(|| format!("unknown start_ending {start:?}"))?,
                    polyline_ending(end).ok_or_else(|| format!("unknown end_ending {end:?}"))?,
                );
            }
            line.to_annotation()
                .map_err(|e| format!("polyline rejected: {e}"))?
        }
        "file_attachment" => {
            let rect = rect_of()?;
            let file_name = dto
                .file_name
                .as_deref()
                .ok_or_else(|| "file_attachment requires file_name".to_string())?;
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
            if let Some(i) = &dto.icon {
                fa = fa.with_icon(file_icon(i).ok_or_else(|| format!("unknown icon {i:?}"))?);
            }
            fa.to_annotation()
        }
        "popup" => {
            let rect = rect_of()?;
            let parent = dto
                .parent_object
                .ok_or_else(|| "popup requires parent_object".to_string())?;
            let mut popup = PopupAnnotation::new(rect)
                .with_parent(ObjectId::new(parent, dto.parent_generation.unwrap_or(0)))
                .with_open(dto.open.unwrap_or(false));
            if let Some(c) = common.as_ref().and_then(|c| c.color.as_ref()) {
                popup = popup.with_color(Some(rgb(c)));
            }
            if let Some(f) = common.as_ref().and_then(|c| c.flags.as_ref()) {
                popup = popup.with_flags(PopupFlags {
                    no_rotate: f.no_rotate,
                    no_zoom: f.no_zoom,
                });
            }
            // The &self + Result shape is the core contract (siblings consume
            // self); today it never errors, but the boundary propagates it.
            popup
                .to_annotation()
                .map_err(|e| format!("popup rejected: {e}"))?
        }
        kind @ ("highlight" | "underline" | "strikeout" | "squiggly") => {
            let rect = rect_of()?;
            let markup_type = match kind {
                "highlight" => MarkupType::Highlight,
                "underline" => MarkupType::Underline,
                "strikeout" => MarkupType::StrikeOut,
                _ => MarkupType::Squiggly,
            };
            let quads = match &dto.quads {
                Some(values) => {
                    if values.is_empty()
                        || values.len() % 8 != 0
                        || values.len() > 8 * 1024
                        || !all_finite(values.iter())
                    {
                        return Err(
                            "quads must be a non-empty multiple of 8 finite numbers".to_string()
                        );
                    }
                    QuadPoints {
                        points: values.clone(),
                    }
                }
                None => QuadPoints::from_rect(&rect),
            };
            let mut m = MarkupAnnotation::new(markup_type, rect, quads);
            if let Some(c) = common.as_ref().and_then(|c| c.color.as_ref()) {
                m = m.with_color(rgb(c));
            }
            if let Some(a) = &dto.author {
                m = m.with_author(a.clone());
            }
            if let Some(s) = common.as_ref().and_then(|c| c.subject.as_ref()) {
                m = m.with_subject(s.clone());
            }
            if let Some(ct) = common.as_ref().and_then(|c| c.contents.as_ref()) {
                m = m.with_contents(ct.clone());
            }
            m.to_annotation()
        }
        "line" => {
            let s = dto
                .start
                .filter(|p| all_finite(p.iter()))
                .ok_or_else(|| "line requires finite start [x, y]".to_string())?;
            let e = dto
                .end
                .filter(|p| all_finite(p.iter()))
                .ok_or_else(|| "line requires finite end [x, y]".to_string())?;
            let mut line = LineAnnotation::new(
                oxidize_pdf::Point::new(s[0], s[1]),
                oxidize_pdf::Point::new(e[0], e[1]),
            );
            if let (Some(start), Some(end)) = (&dto.start_ending, &dto.end_ending) {
                line = line.with_endings(
                    line_ending(start).ok_or_else(|| format!("unknown start_ending {start:?}"))?,
                    line_ending(end).ok_or_else(|| format!("unknown end_ending {end:?}"))?,
                );
            }
            if let Some(i) = &dto.interior_color {
                line = line.with_interior_color(rgb(i));
            }
            line.to_annotation()
        }
        kind @ ("square" | "circle") => {
            let rect = rect_of()?;
            match kind {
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
            }
        }
        other => {
            return Err(format!(
                "unsupported creation kind {other:?} (see oxidize_page_add_annotation_json docs)"
            ))
        }
    };

    // Common options. Fields the kind already applied (contents/subject/color
    // on markup; border on polygon/polyline) are intentionally not repeated.
    let mut annotation = annotation;
    if let Some(common) = &common {
        if !matches!(
            dto.kind.as_str(),
            "highlight" | "underline" | "strikeout" | "squiggly"
        ) {
            if let Some(contents) = &common.contents {
                annotation = annotation.with_contents(contents.clone());
            }
            if let Some(subject) = &common.subject {
                annotation = annotation.with_subject(subject.clone());
            }
        }
        if let Some(name) = &common.name {
            annotation = annotation.with_name(name.clone());
        }
        if !consumes_border
            && !matches!(
                dto.kind.as_str(),
                "highlight" | "underline" | "strikeout" | "squiggly"
            )
        {
            if let Some(c) = &common.color {
                annotation = annotation.with_color(rgb(c));
            }
        }
        if !consumes_border {
            if let Some(b) = &common.border {
                let style = border_style_type(&b.style)
                    .ok_or_else(|| format!("unknown border style {:?}", b.style))?;
                annotation = annotation.with_border(BorderStyle {
                    width: b.width,
                    style,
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

fn polygon_border(b: &BorderJson) -> Result<PolygonBorderStyle, String> {
    let style = polygon_border_style(&b.style)
        .ok_or_else(|| format!("unknown border style {:?}", b.style))?;
    Ok(PolygonBorderStyle {
        width: b.width,
        style,
        dash_pattern: b.dash_pattern.clone(),
    })
}

// ── Export ────────────────────────────────────────────────────────────────────

/// Add a typed annotation to a page from a JSON request (#98 creation gaps
/// G1-G8). One export, kind-tagged DTO, mirroring `forms.rs`.
///
/// # Returns
/// `Success`; or `NullPointer`, `InvalidUtf8`, `SerializationError`
/// (malformed JSON), `InvalidArgument` (unknown kind, missing or invalid
/// per-kind fields, geometry rejected by core validators), or `Panic`.
/// A failure never appends anything to the page.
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
}
