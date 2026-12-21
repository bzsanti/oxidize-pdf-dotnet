use std::cell::RefCell;
use std::ffi::CString;
use std::os::raw::{c_char, c_int};
use std::ptr;

// ── Sub-modules ───────────────────────────────────────────────────────────────

pub mod annotation_creation;
pub mod annotations;
pub mod batch;
pub mod calculations;
pub mod chunking;
pub mod cid_font;
pub mod columns;
pub mod document;
pub mod document_metadata;
pub mod existing_pdf;
pub mod font_inspection;
pub mod form_validation;
pub mod forms;
pub mod free_text;
pub mod generation;
pub mod geometric;
pub mod graphics;
pub mod header_footer;
pub mod highlights;
pub mod image;
pub mod incremental_writer;
pub mod ink;
pub mod layout;
pub mod lazy_streaming;
pub mod lists;
pub mod measure;
pub mod merge_metadata;
pub mod operations;
pub mod outline_read;
pub mod page;
pub mod parser;
pub mod pdfa;
pub mod pipeline_config;
pub mod resource_provenance;
pub mod security;
pub mod semantic;
pub mod semantic_compare;
pub mod signature_slots;
pub mod signing;
pub mod table;
pub mod tagged;
pub mod text;
pub mod text_extraction;
pub mod text_validation;
pub mod token_counter;
#[cfg(test)]
mod token_counter_tests;
pub mod types;
pub mod xmp;

// ── Error infrastructure ──────────────────────────────────────────────────────

// Thread-local storage for the last error message.
thread_local! {
    static LAST_ERROR: RefCell<Option<String>> = const { RefCell::new(None) };
}

/// Store an error message for later retrieval via `oxidize_get_last_error`.
pub(crate) fn set_last_error<S: Into<String>>(msg: S) {
    LAST_ERROR.with(|e| *e.borrow_mut() = Some(msg.into()));
}

/// Clear any previously stored error message.
pub(crate) fn clear_last_error() {
    LAST_ERROR.with(|e| *e.borrow_mut() = None);
}

/// Find the nearest valid UTF-8 char boundary at or after `index`.
/// Prevents panics when slicing strings at arbitrary byte positions.
pub(crate) fn find_char_boundary(s: &str, mut index: usize) -> usize {
    if index >= s.len() {
        return s.len();
    }
    while index < s.len() && !s.is_char_boundary(index) {
        index += 1;
    }
    index
}

/// Error codes returned by all FFI functions.
#[repr(C)]
pub enum ErrorCode {
    Success = 0,
    NullPointer = 1,
    InvalidUtf8 = 2,
    PdfParseError = 3,
    AllocationError = 4,
    SerializationError = 5,
    IoError = 6,
    EncryptionError = 7,
    PermissionError = 8,
    InvalidArgument = 9,
    /// A Rust panic was caught at the FFI boundary (see `oxidize_get_last_error`).
    Panic = 10,
    UnsupportedFeature = 11,
}

// ── Panic guards ──────────────────────────────────────────────────────────────

/// Message stored in `LAST_ERROR` when a panic is caught at the FFI boundary.
pub(crate) const PANIC_MESSAGE: &str = "internal error: a panic was caught at the FFI boundary";

/// Run an FFI body that returns an error code, catching any panic.
///
/// Without this, a panic unwinding across the `extern "C"` boundary aborts the
/// entire host process. Caught panics are converted to [`ErrorCode::Panic`] and
/// recorded via [`set_last_error`]. Requires `panic = "unwind"` (see Cargo.toml).
pub(crate) fn ffi_guard<F: FnOnce() -> c_int>(f: F) -> c_int {
    match std::panic::catch_unwind(std::panic::AssertUnwindSafe(f)) {
        Ok(code) => code,
        Err(_) => {
            set_last_error(PANIC_MESSAGE);
            ErrorCode::Panic as c_int
        }
    }
}

/// Run an FFI body that returns a pointer, catching any panic (returns null).
pub(crate) fn ffi_guard_ptr<T, F: FnOnce() -> *mut T>(f: F) -> *mut T {
    match std::panic::catch_unwind(std::panic::AssertUnwindSafe(f)) {
        Ok(p) => p,
        Err(_) => {
            set_last_error(PANIC_MESSAGE);
            ptr::null_mut()
        }
    }
}

/// Run an FFI body that returns nothing, catching any panic (swallows it).
pub(crate) fn ffi_guard_unit<F: FnOnce()>(f: F) {
    if std::panic::catch_unwind(std::panic::AssertUnwindSafe(f)).is_err() {
        set_last_error(PANIC_MESSAGE);
    }
}

// ── Free helpers ──────────────────────────────────────────────────────────────

/// Free a C string previously allocated by an `oxidize_*` function.
///
/// # Safety
/// - `ptr` must have been returned by a previous call to an `oxidize_*` function.
/// - `ptr` must not have been freed previously.
/// - After calling this function, `ptr` must not be used again.
#[no_mangle]
pub unsafe extern "C" fn oxidize_free_string(ptr: *mut c_char) {
    ffi_guard_unit(move || {
        if ptr.is_null() {
            return;
        }
        drop(CString::from_raw(ptr));
    })
}

/// Free a byte array previously allocated by an `oxidize_*` function.
///
/// Reconstructs the original `Box<[u8]>` (every allocation site uses
/// `Vec::into_boxed_slice` followed by `mem::forget`, so reclaiming the
/// memory as a boxed slice is exactly the inverse). The previous
/// `Vec::from_raw_parts(ptr, len, len)` form was correct only because
/// `into_boxed_slice` shrinks-to-fit; the boxed-slice form does not depend
/// on that invariant and rejects any future allocation site that would
/// break it (the slice constructor takes only `len`).
///
/// # Safety
/// - `ptr` must have been set by a previous call to an `oxidize_*` function that returns bytes.
/// - `len` must match the length reported by that same call.
/// - `ptr` must not have been freed previously.
/// - After calling this function, `ptr` must not be used again.
#[no_mangle]
pub unsafe extern "C" fn oxidize_free_bytes(ptr: *mut u8, len: usize) {
    ffi_guard_unit(move || {
        if ptr.is_null() {
            return;
        }
        drop(Box::from_raw(std::ptr::slice_from_raw_parts_mut(ptr, len)));
    })
}

// ── Introspection ─────────────────────────────────────────────────────────────

/// Retrieve the last error message set by any `oxidize_*` function on this thread.
///
/// # Safety
/// - `out_error` must be a valid pointer to a mutable pointer location.
/// - The returned string must be freed with `oxidize_free_string`.
#[no_mangle]
pub unsafe extern "C" fn oxidize_get_last_error(out_error: *mut *mut c_char) -> c_int {
    ffi_guard(move || {
        if out_error.is_null() {
            return ErrorCode::NullPointer as c_int;
        }

        *out_error = ptr::null_mut();

        let error_msg = LAST_ERROR.with(|e| e.borrow().clone());

        match error_msg {
            Some(msg) if !msg.is_empty() => match CString::new(msg) {
                Ok(c_string) => {
                    *out_error = c_string.into_raw();
                    ErrorCode::Success as c_int
                }
                Err(_) => ErrorCode::InvalidUtf8 as c_int,
            },
            _ => ErrorCode::Success as c_int,
        }
    })
}

/// Return the library version string.
///
/// # Safety
/// - `out_version` must be a valid pointer to a mutable pointer location.
/// - The returned string must be freed with `oxidize_free_string`.
#[no_mangle]
pub unsafe extern "C" fn oxidize_version(out_version: *mut *mut c_char) -> c_int {
    ffi_guard(move || {
        if out_version.is_null() {
            return ErrorCode::NullPointer as c_int;
        }

        *out_version = ptr::null_mut();

        let version = format!("oxidize-pdf-ffi v{}", env!("CARGO_PKG_VERSION"));

        let c_string = match CString::new(version) {
            Ok(s) => s,
            Err(_) => return ErrorCode::InvalidUtf8 as c_int,
        };

        *out_version = c_string.into_raw();
        ErrorCode::Success as c_int
    })
}

// ── Tests ─────────────────────────────────────────────────────────────────────

#[cfg(test)]
mod tests {
    use super::*;
    use std::ffi::CStr;

    #[test]
    fn test_version() {
        let mut version_ptr: *mut c_char = ptr::null_mut();
        let result = unsafe { oxidize_version(&mut version_ptr as *mut *mut c_char) };

        assert_eq!(result, ErrorCode::Success as c_int);
        assert!(!version_ptr.is_null());

        unsafe {
            let version = CStr::from_ptr(version_ptr).to_string_lossy();
            assert!(
                version.contains("oxidize-pdf-ffi"),
                "version string must contain crate name; got {version:?}"
            );
            assert!(
                version.contains(env!("CARGO_PKG_VERSION")),
                "version string must contain crate version {expected:?}; got {version:?}",
                expected = env!("CARGO_PKG_VERSION"),
            );
            oxidize_free_string(version_ptr);
        }
    }

    #[test]
    fn test_null_pointer_handling() {
        let result = unsafe { parser::oxidize_extract_text(ptr::null(), 0, ptr::null_mut()) };
        assert_eq!(result, ErrorCode::NullPointer as c_int);
    }

    #[test]
    fn ffi_guard_returns_closure_value_when_no_panic() {
        let code = ffi_guard(|| ErrorCode::Success as c_int);
        assert_eq!(code, ErrorCode::Success as c_int);
    }

    #[test]
    fn ffi_guard_converts_panic_into_error_code_and_message() {
        clear_last_error();
        let code = ffi_guard(|| panic!("boom"));
        assert_eq!(code, ErrorCode::Panic as c_int);

        let mut err: *mut c_char = ptr::null_mut();
        let r = unsafe { oxidize_get_last_error(&mut err as *mut *mut c_char) };
        assert_eq!(r, ErrorCode::Success as c_int);
        assert!(!err.is_null(), "panic must populate last_error");
        unsafe { oxidize_free_string(err) };
    }

    #[test]
    fn ffi_guard_ptr_returns_value_when_no_panic() {
        let mut value = 7i32;
        let p = ffi_guard_ptr(|| &mut value as *mut i32);
        assert!(!p.is_null());
        assert_eq!(unsafe { *p }, 7);
    }

    #[test]
    fn ffi_guard_ptr_returns_null_on_panic() {
        let p = ffi_guard_ptr::<i32, _>(|| panic!("boom"));
        assert!(p.is_null());
    }

    #[test]
    fn ffi_guard_unit_swallows_panic() {
        // Must not propagate; reaching the assert proves the panic was caught.
        ffi_guard_unit(|| panic!("boom"));
    }
}

mod pdf_value;
pub mod tagged_existing;

pub mod ocr_layer;

pub mod redaction;

pub mod streams;

pub mod named_images;

pub mod jbig2;

mod split_options;

#[cfg(test)]
mod parity_550_boundary_tests {
    use super::*;
    #[test]
    fn new_boundaries_clear_outputs_before_rejecting_null_or_excessive_input() {
        unsafe {
            let mut output = std::ptr::dangling_mut::<c_char>();
            assert_eq!(
                calculations::oxidize_calculations(std::ptr::null(), 1, &mut output),
                1
            );
            assert!(output.is_null());
            assert_eq!(
                calculations::oxidize_calculations(b"x".as_ptr(), usize::MAX, &mut output),
                9
            );
            assert!(output.is_null());
            assert_eq!(
                xmp::oxidize_xmp_model(b"x".as_ptr(), usize::MAX, &mut output),
                9
            );
            assert!(output.is_null());
            assert_eq!(
                xmp::oxidize_xmp_read(b"x".as_ptr(), usize::MAX, &mut output),
                9
            );
            let mut bytes = std::ptr::dangling_mut::<u8>();
            let mut length = 99usize;
            assert_eq!(
                xmp::oxidize_xmp_write(
                    std::ptr::null(),
                    1,
                    std::ptr::null(),
                    1,
                    &mut bytes,
                    &mut length
                ),
                1
            );
            assert!(bytes.is_null());
            assert_eq!(length, 0);
            assert_eq!(
                batch::oxidize_batch(b"x".as_ptr(), usize::MAX, None, None, &mut output),
                9
            );
            assert!(output.is_null());
            assert_eq!(
                jbig2::oxidize_jbig2_decode(b"x".as_ptr(), 1, std::ptr::null(), &mut output),
                1
            );
            assert!(output.is_null());
            let jbig2_request = std::ffi::CString::new(r#"{"mode":"file"}"#).unwrap();
            assert_eq!(
                jbig2::oxidize_jbig2_decode(
                    b"x".as_ptr(),
                    usize::MAX,
                    jbig2_request.as_ptr(),
                    &mut output
                ),
                9
            );
            assert!(output.is_null());
            let mut handle = std::ptr::dangling_mut::<lazy_streaming::ReaderHandle>();
            assert_eq!(
                lazy_streaming::oxidize_reader_open(
                    0,
                    None,
                    None,
                    false,
                    b"x".as_ptr(),
                    1,
                    &mut handle
                ),
                1
            );
            assert!(handle.is_null());
            assert_eq!(
                lazy_streaming::oxidize_reader_query(handle, 0, 0, 0, &mut output),
                1
            );
            assert!(output.is_null());
            lazy_streaming::oxidize_reader_free(handle);
        }
    }
}
