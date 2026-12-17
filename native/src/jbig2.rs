//! Bounded, lossless JBIG2 decoding from the published Rust core (#137).
//! Mirrors the Python bridge surface (#326): the seven core budgets, the four
//! typed DecodeError variants with their detail fields, and owned pages with
//! native polarity (1 = black). Checked-subset rejections stay typed errors;
//! there is no legacy-engine fallback (core #882).
use crate::{clear_last_error, set_last_error, ErrorCode};
use base64::{engine::general_purpose::STANDARD, Engine as _};
use oxidize_pdf::parser::filter_impls::jbig2::{
    self, ColorSpace, ComponentSamples, DecodeError, DecodeLimits, DecodedDocument, DecodedPage,
    LimitKind, PagePixels,
};
use serde::{Deserialize, Serialize};
use serde_json::{json, Value};
use std::ffi::{CStr, CString};
use std::os::raw::{c_char, c_int};

// Wire discriminants match PdfJbig2ErrorKind; kinds 0..=3 mirror core DecodeError.
const INVALID_DATA: u8 = 0;
const RESOURCE_LIMIT: u8 = 1;
const ALLOCATION_FAILED: u8 = 2;
const UNKNOWN_EXTENSION: u8 = 3;
const BAD_REQUEST: u8 = 4;

// Python parity: the materialization guard default (max_python_result_bytes).
const DEFAULT_RESULT_BYTES: u64 = 256 * 1024 * 1024;

#[derive(Debug, Serialize)]
struct Failure {
    kind: u8,
    message: String,
    detail: Option<String>,
    resource: Option<&'static str>,
    limit: Option<u64>,
    extension: Option<u32>,
}

fn limit_name(resource: LimitKind) -> &'static str {
    match resource {
        LimitKind::Input => "input",
        LimitKind::Allocation => "allocation",
        LimitKind::Output => "output",
        LimitKind::Work => "work",
        LimitKind::Segments => "segments",
        LimitKind::References => "references",
        LimitKind::Pages => "pages",
    }
}

fn from_decode_error(error: DecodeError) -> Failure {
    let message = error.to_string();
    match error {
        DecodeError::InvalidData(detail) => Failure {
            kind: INVALID_DATA,
            message,
            detail: Some(detail),
            resource: None,
            limit: None,
            extension: None,
        },
        DecodeError::ResourceLimit { resource, limit } => Failure {
            kind: RESOURCE_LIMIT,
            message,
            detail: None,
            resource: Some(limit_name(resource)),
            limit: Some(limit),
            extension: None,
        },
        DecodeError::AllocationFailed => Failure {
            kind: ALLOCATION_FAILED,
            message,
            detail: None,
            resource: None,
            limit: None,
            extension: None,
        },
        DecodeError::UnknownNecessaryExtension(extension) => Failure {
            kind: UNKNOWN_EXTENSION,
            message,
            detail: None,
            resource: None,
            limit: None,
            extension: Some(extension),
        },
    }
}

fn bad_request(message: impl std::fmt::Display) -> Failure {
    Failure {
        kind: BAD_REQUEST,
        message: message.to_string(),
        detail: None,
        resource: None,
        limit: None,
        extension: None,
    }
}

/// Bridge-side materialization guard: mirrors Python's MemoryError path for
/// results that would balloon managed memory beyond the caller's budget. It is
/// reported as AllocationFailed because no core LimitKind covers the managed
/// representation.
fn result_limit_failure(max_result_bytes: u64) -> Failure {
    Failure {
        kind: ALLOCATION_FAILED,
        message: format!("JBIG2 result exceeds max_result_bytes ({max_result_bytes})"),
        detail: None,
        resource: None,
        limit: Some(max_result_bytes),
        extension: None,
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "PascalCase", deny_unknown_fields)]
struct Limits {
    max_input_bytes: Option<u64>,
    max_allocation_bytes: Option<u64>,
    max_output_bytes: Option<u64>,
    max_work: Option<u64>,
    max_segments: Option<u64>,
    max_references: Option<u64>,
    max_pages: Option<u64>,
    max_result_bytes: Option<u64>,
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Request {
    mode: String,
    globals: Option<String>,
    limits: Option<Limits>,
}

fn page_json(page: &DecodedPage, max_result_bytes: u64) -> std::result::Result<Value, Failure> {
    let guard = |items: u64, bytes_per_item: u64| -> std::result::Result<(), Failure> {
        if items.saturating_mul(bytes_per_item) > max_result_bytes {
            Err(result_limit_failure(max_result_bytes))
        } else {
            Ok(())
        }
    };
    let (pixels_kind, data, palette, indices, coverage) = match &page.pixels {
        PagePixels::Bilevel { data } => {
            guard(data.len() as u64, 1)?;
            (
                "bilevel",
                json!(STANDARD.encode(data)),
                Value::Null,
                Value::Null,
                Value::Null,
            )
        }
        PagePixels::Color {
            palette,
            indices,
            coverage,
        } => {
            guard(palette.len() as u64, 512)?;
            guard(indices.len() as u64, 48)?;
            guard(coverage.len() as u64, 16)?;
            let palette = palette
                .iter()
                .map(|color| {
                    let color_space = match color.color_space {
                        ColorSpace::Rgb => "rgb",
                        ColorSpace::Srgb => "srgb",
                        ColorSpace::AdobeRgb => "adobe_rgb",
                    };
                    let (sample_bits, samples) = match &color.samples {
                        ComponentSamples::U8(v) => (8, v.iter().map(|&x| x as u32).collect::<Vec<_>>()),
                        ComponentSamples::U16(v) => (16, v.iter().map(|&x| x as u32).collect::<Vec<_>>()),
                        ComponentSamples::U32(v) => (32, v.to_vec()),
                    };
                    json!({"color_space": color_space, "sample_bits": sample_bits, "samples": samples})
                })
                .collect::<Vec<_>>();
            (
                "color",
                Value::Null,
                Value::Array(palette),
                Value::Array(indices.iter().map(|&v| json!(v)).collect()),
                Value::Array(coverage.iter().map(|&v| json!(v)).collect()),
            )
        }
    };
    Ok(json!({
        "number": page.number,
        "width": page.width,
        "height": page.height,
        "x_resolution": page.x_resolution,
        "y_resolution": page.y_resolution,
        "pixels_kind": pixels_kind,
        "data": data,
        "palette": palette,
        "indices": indices,
        "coverage": coverage,
    }))
}

fn document_json(
    decoded: DecodedDocument,
    max_result_bytes: u64,
) -> std::result::Result<Value, Failure> {
    let pages = decoded
        .pages
        .iter()
        .map(|page| page_json(page, max_result_bytes))
        .collect::<std::result::Result<Vec<_>, _>>()?;
    Ok(json!({"pages": pages}))
}

fn dispatch(bytes: &[u8], request: Request) -> std::result::Result<Value, Failure> {
    let defaults = DecodeLimits::default();
    let limits = request.limits;
    let max_result_bytes = limits
        .as_ref()
        .and_then(|v| v.max_result_bytes)
        .unwrap_or(DEFAULT_RESULT_BYTES);
    let core = DecodeLimits {
        max_input_bytes: limits
            .as_ref()
            .and_then(|v| v.max_input_bytes)
            .unwrap_or(defaults.max_input_bytes),
        max_allocation_bytes: limits
            .as_ref()
            .and_then(|v| v.max_allocation_bytes)
            .unwrap_or(defaults.max_allocation_bytes),
        max_output_bytes: limits
            .as_ref()
            .and_then(|v| v.max_output_bytes)
            .unwrap_or(defaults.max_output_bytes),
        max_work: limits
            .as_ref()
            .and_then(|v| v.max_work)
            .unwrap_or(defaults.max_work),
        max_segments: limits
            .as_ref()
            .and_then(|v| v.max_segments)
            .unwrap_or(defaults.max_segments),
        max_references: limits
            .as_ref()
            .and_then(|v| v.max_references)
            .unwrap_or(defaults.max_references),
        max_pages: limits
            .as_ref()
            .and_then(|v| v.max_pages)
            .unwrap_or(defaults.max_pages),
    };
    let decoded = match request.mode.as_str() {
        "file" => jbig2::decode_file(bytes, core),
        "embedded" => {
            let globals = match request.globals.as_deref() {
                Some(text) => STANDARD
                    .decode(text)
                    .map_err(|e| bad_request(format!("globals is not base64: {e}")))?,
                None => Vec::new(),
            };
            jbig2::decode_embedded(bytes, &globals, core)
        }
        other => return Err(bad_request(format!("unknown decode mode: {other}"))),
    };
    let decoded = decoded.map_err(from_decode_error)?;
    document_json(decoded, max_result_bytes)
}

/// Decode bounded JBIG2 (standalone file or embedded page segments).
/// Domain failures ride an owned JSON envelope; request-shape failures too.
/// # Safety
/// bytes must be readable for len, request NUL-terminated UTF-8, output
/// writable and not aliasing inputs. Free output with oxidize_free_string.
#[no_mangle]
pub unsafe extern "C" fn oxidize_jbig2_decode(
    bytes: *const u8,
    len: usize,
    request: *const c_char,
    output: *mut *mut c_char,
) -> c_int {
    crate::ffi_guard(move || {
        clear_last_error();
        if output.is_null() {
            set_last_error("Null jbig2 output");
            return ErrorCode::NullPointer as c_int;
        }
        *output = std::ptr::null_mut();
        if request.is_null() {
            set_last_error("Null jbig2 request");
            return ErrorCode::NullPointer as c_int;
        }
        if len > isize::MAX as usize {
            set_last_error("Invalid jbig2 length");
            return ErrorCode::InvalidArgument as c_int;
        }
        let result = (|| {
            // A null data pointer with a zero length is a valid empty input:
            // the core reports it as a typed InvalidData, not an ABI error.
            let bytes = if bytes.is_null() {
                if len != 0 {
                    set_last_error("Null jbig2 data with non-zero length");
                    return Err(bad_request("null data with non-zero length"));
                }
                &[][..]
            } else {
                std::slice::from_raw_parts(bytes, len)
            };
            let request = CStr::from_ptr(request).to_str().map_err(bad_request)?;
            let request: Request = serde_json::from_str(request).map_err(bad_request)?;
            dispatch(bytes, request)
        })();
        let envelope = match result {
            Ok(value) => json!({"result": value}),
            Err(error) => json!({"error": error}),
        };
        match CString::new(envelope.to_string()) {
            Ok(value) => {
                *output = value.into_raw();
                ErrorCode::Success as c_int
            }
            Err(error) => {
                set_last_error(error.to_string());
                ErrorCode::SerializationError as c_int
            }
        }
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::ffi::CStr;

    fn call(data: &[u8], request: &std::ffi::CString) -> (c_int, Value, *mut c_char) {
        let mut out: *mut c_char = std::ptr::null_mut();
        let code =
            unsafe { oxidize_jbig2_decode(data.as_ptr(), data.len(), request.as_ptr(), &mut out) };
        let value = if out.is_null() {
            Value::Null
        } else {
            let parsed: Value =
                serde_json::from_str(unsafe { CStr::from_ptr(out) }.to_str().unwrap()).unwrap();
            unsafe { drop(CString::from_raw(out)) };
            parsed
        };
        (code, value, std::ptr::null_mut())
    }

    fn req(json: &str) -> std::ffi::CString {
        std::ffi::CString::new(json).unwrap()
    }

    // Independent byte-level fixtures, ported from the Python #326 suite.
    // T.88 header: number(4) + flags(1) + page association(1, flags bit0=0) + length(4).
    fn segment(number: u32, kind: u8, page: u8, body: &[u8]) -> Vec<u8> {
        let mut out = Vec::new();
        out.extend_from_slice(&number.to_be_bytes());
        out.push(kind);
        out.push(0);
        out.push(page);
        out.extend_from_slice(&(body.len() as u32).to_be_bytes());
        out.extend_from_slice(body);
        out
    }

    fn page_info(width: u32, height: u32, color: bool) -> Vec<u8> {
        let mut out = Vec::new();
        out.extend_from_slice(&width.to_be_bytes());
        out.extend_from_slice(&height.to_be_bytes());
        out.extend_from_slice(&[0u8; 8]);
        out.push(if color { 0x80 } else { 0 });
        out.extend_from_slice(&[0u8; 2]);
        out
    }

    fn embedded_page(color: bool) -> Vec<u8> {
        let mut out = segment(1, 48, 1, &page_info(8, 2, color));
        out.extend_from_slice(&segment(2, 49, 1, &[]));
        out
    }

    fn standalone_two_pages() -> Vec<u8> {
        // Page 2 deliberately emitted before page 1; result order is by page number.
        let mut data = segment(1, 48, 2, &page_info(16, 1, false));
        data.extend_from_slice(&segment(2, 49, 2, &[]));
        data.extend_from_slice(&segment(3, 48, 1, &page_info(8, 1, false)));
        data.extend_from_slice(&segment(4, 49, 1, &[]));
        data.extend_from_slice(&segment(5, 51, 0, &[]));
        let mut out = b"\x97JB2\r\n\x1a\n\x03".to_vec();
        out.extend_from_slice(&data);
        out
    }

    #[test]
    fn ffi_pointer_cases_clear_output_and_last_error() {
        let mut out = CString::new("sentinel").unwrap().into_raw();
        // Null output.
        let code = unsafe {
            oxidize_jbig2_decode(
                b"x".as_ptr(),
                1,
                req(r#"{"mode":"file"}"#).as_ptr(),
                std::ptr::null_mut(),
            )
        };
        assert_eq!(code, ErrorCode::NullPointer as c_int);
        // Null request: output untouched by the callee is not allowed to be
        // written; we pass &mut out and require it cleared to null.
        let code = unsafe { oxidize_jbig2_decode(b"x".as_ptr(), 1, std::ptr::null(), &mut out) };
        assert_eq!(code, ErrorCode::NullPointer as c_int);
        assert!(out.is_null());
        // Null data with non-zero length.
        let mut out: *mut c_char = std::ptr::null_mut();
        let code = unsafe {
            oxidize_jbig2_decode(
                std::ptr::null(),
                5,
                req(r#"{"mode":"file"}"#).as_ptr(),
                &mut out,
            )
        };
        assert_eq!(code, ErrorCode::Success as c_int); // envelope carries BAD_REQUEST
        let envelope: Value =
            serde_json::from_str(unsafe { CStr::from_ptr(out) }.to_str().unwrap()).unwrap();
        unsafe { drop(CString::from_raw(out)) };
        assert_eq!(envelope["error"]["kind"], BAD_REQUEST);
    }

    #[test]
    fn malformed_request_returns_owned_error_without_result() {
        let (code, envelope, _) = call(b"x", &req("not json"));
        assert_eq!(code, ErrorCode::Success as c_int);
        assert_eq!(envelope["error"]["kind"], BAD_REQUEST);
        assert!(envelope.get("result").is_none());
    }

    #[test]
    fn unknown_mode_is_a_typed_request_error() {
        let (_, envelope, _) = call(b"x", &req(r#"{"mode":"stream"}"#));
        assert_eq!(envelope["error"]["kind"], BAD_REQUEST);
    }

    #[test]
    fn standalone_pages_are_owned_ordered_and_bilevel() {
        let (code, envelope, _) = call(&standalone_two_pages(), &req(r#"{"mode":"file"}"#));
        assert_eq!(code, ErrorCode::Success as c_int);
        let pages = envelope["result"]["pages"].as_array().unwrap();
        assert_eq!(pages.len(), 2);
        assert_eq!(pages[0]["number"], 1);
        assert_eq!(pages[0]["width"], 8);
        assert_eq!(pages[0]["height"], 1);
        assert_eq!(pages[1]["width"], 16);
        assert_eq!(pages[1]["height"], 1);
        assert_eq!(pages[0]["pixels_kind"], "bilevel");
        assert_eq!(pages[0]["data"], STANDARD.encode([0u8]));
        assert_eq!(pages[1]["data"], STANDARD.encode([0u8, 0u8]));
        assert!(pages[0]["palette"].is_null());
    }

    #[test]
    fn embedded_color_preserves_transparency_and_native_indices() {
        let (_, envelope, _) = call(&embedded_page(true), &req(r#"{"mode":"embedded"}"#));
        let page = &envelope["result"]["pages"][0];
        assert_eq!(page["width"], 8);
        assert_eq!(page["height"], 2);
        assert_eq!(page["pixels_kind"], "color");
        assert!(page["data"].is_null());
        assert_eq!(page["palette"].as_array().unwrap().len(), 0);
        assert_eq!(page["indices"].as_array().unwrap(), &vec![json!(0); 16]);
        assert_eq!(
            page["coverage"].as_array().unwrap(),
            &vec![json!(false); 16]
        );
        assert_eq!(page["x_resolution"], 0);
        assert_eq!(page["y_resolution"], 0);
    }

    #[test]
    fn every_core_budget_trips_with_its_resource_and_limit() {
        let cases: [(&str, &str, u64); 6] = [
            ("MaxInputBytes", "input", 4),
            ("MaxAllocationBytes", "allocation", 0),
            ("MaxOutputBytes", "output", 0),
            ("MaxWork", "work", 0),
            ("MaxSegments", "segments", 0),
            ("MaxPages", "pages", 0),
        ];
        let data = embedded_page(false);
        for (field, resource, limit) in cases {
            let request = format!(r#"{{"mode":"embedded","limits":{{"{field}":{limit}}}}}"#);
            let (_, envelope, _) = call(&data, &req(&request));
            let error = &envelope["error"];
            assert_eq!(error["kind"], RESOURCE_LIMIT, "{field}");
            assert_eq!(error["resource"], resource, "{field}");
            assert_eq!(error["limit"], limit, "{field}");
        }
    }

    #[test]
    fn invalid_file_header_is_typed_and_does_not_fall_back() {
        let (_, envelope, _) = call(b"not a JBIG2 file", &req(r#"{"mode":"file"}"#));
        assert_eq!(envelope["error"]["kind"], INVALID_DATA);
        assert!(envelope["error"]["detail"]
            .as_str()
            .unwrap()
            .contains("header"));
    }

    #[test]
    fn materialization_guard_reports_allocation_failed() {
        // The bilevel data for the 16x1 page is 2 bytes; a 1-byte budget trips.
        let (_, envelope, _) = call(
            &standalone_two_pages(),
            &req(r#"{"mode":"file","limits":{"MaxResultBytes":1}}"#),
        );
        assert_eq!(envelope["error"]["kind"], ALLOCATION_FAILED);
        assert_eq!(envelope["error"]["limit"], 1);
    }

    #[test]
    fn palette_conversion_preserves_space_precision_and_components() {
        // Unit-level mirror of the Python palette conversion test.
        let page = DecodedPage {
            number: 7,
            width: 2,
            height: 1,
            x_resolution: 2835,
            y_resolution: 2835,
            pixels: PagePixels::Color {
                palette: vec![oxidize_pdf::parser::filter_impls::jbig2::PaletteColor {
                    color_space: ColorSpace::AdobeRgb,
                    samples: ComponentSamples::U16([0x1234, 0x5678, 0x9abc]),
                }],
                indices: vec![0, 0],
                coverage: vec![true, false],
            },
        };
        let value = page_json(&page, DEFAULT_RESULT_BYTES).unwrap();
        assert_eq!(value["x_resolution"], 2835);
        assert_eq!(value["y_resolution"], 2835);
        let color = &value["palette"][0];
        assert_eq!(color["color_space"], "adobe_rgb");
        assert_eq!(color["sample_bits"], 16);
        assert_eq!(color["samples"], json!([0x1234u32, 0x5678, 0x9abc]));
    }
}
