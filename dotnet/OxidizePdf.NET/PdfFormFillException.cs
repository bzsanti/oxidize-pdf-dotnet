namespace OxidizePdf.NET;

/// <summary>
/// Classified failure kinds of an existing-document form fill
/// (<see cref="PdfOperations.FillFormFieldsAsync"/>), translated from the
/// native error codes of <c>oxidize_fill_existing_form_json</c> (#92).
/// The code-to-kind mapping at the call boundary is the contract; the
/// members carry no wire values on purpose.
/// </summary>
public enum PdfFormFillErrorKind
{
    /// <summary>
    /// Unclassified native failure — for this operation, typically a base PDF
    /// that could not be parsed or whose policy/field structure is invalid.
    /// </summary>
    DocumentFailure,
    /// <summary>
    /// Certification (DocMDP), field-lock (FieldMDP), read-only flags or an
    /// encrypted base document forbid the fill.
    /// </summary>
    PermissionDenied,
    /// <summary>
    /// The request itself is unusable: unknown field name, or a value the
    /// appearance font cannot encode.
    /// </summary>
    InvalidInput,
    /// <summary>A native failure that is not a document or request problem
    /// (caught Rust panic, or a capability absent from the native build).</summary>
    NativeFailure,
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
