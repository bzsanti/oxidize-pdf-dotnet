namespace OxidizePdf.NET;

/// <summary>
/// Classified failure kinds of an existing-document form fill
/// (<see cref="PdfOperations.FillFormFieldsAsync"/>), mirroring the native
/// error codes of <c>oxidize_fill_existing_form_json</c> (#92).
/// </summary>
public enum PdfFormFillErrorKind
{
    /// <summary>The base PDF could not be parsed or its structure is invalid.</summary>
    DocumentFailure = 3,
    /// <summary>The native layer reported an encryption-level failure.</summary>
    Encryption = 7,
    /// <summary>
    /// Certification (DocMDP), field-lock (FieldMDP), read-only flags or an
    /// encrypted base document forbid the fill.
    /// </summary>
    PermissionDenied = 8,
    /// <summary>
    /// The request itself is unusable: unknown field name, or a value the
    /// appearance font cannot encode.
    /// </summary>
    InvalidInput = 9,
    /// <summary>A Rust panic was caught at the FFI boundary.</summary>
    NativeFailure = 10,
}

/// <summary>
/// Incremental form-fill failure; no partial updated PDF is returned.
/// Derives from <see cref="PdfExtractionException"/> so callers that only
/// catch the base type keep working.
/// </summary>
public sealed class PdfFormFillException : PdfExtractionException
{
    /// <summary>Typed failure classification.</summary>
    public PdfFormFillErrorKind Kind { get; }

    internal PdfFormFillException(PdfFormFillErrorKind kind, string message) : base(message)
        => Kind = kind;
}
