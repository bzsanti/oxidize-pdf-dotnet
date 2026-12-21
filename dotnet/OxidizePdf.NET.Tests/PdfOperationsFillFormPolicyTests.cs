using System.Text;
using OxidizePdf.NET;
using OxidizePdf.NET.Models;

namespace OxidizePdf.NET.Tests;

/// <summary>
/// #92 behavioral acceptance for <see cref="PdfOperations.FillFormFieldsAsync"/>
/// through the real FFI: modification policies (DocMDP certification, FieldMDP
/// locks, inherited read-only flags, encrypted bases), typed error kinds, every
/// core-supported field kind, batch atomicity and appearance contracts.
/// Fixtures are either independently hand-serialized PDFs (not produced by this
/// library, the pre-existing-form stand-in) or built through the managed API.
/// Negative controls keep each rejection assertion discriminating.
/// </summary>
public class PdfOperationsFillFormPolicyTests
{
    /// <summary>
    /// Independently serialized one-page AcroForm PDF (same shape as the native
    /// direct-core contract fixture): a <c>/Tx</c> field <c>name</c> with merged
    /// widget, plus optional DocMDP P=1 / FieldMDP policy dictionaries. The
    /// signature is structurally valid but not cryptographically valid; the
    /// contract under test is policy enforcement consistency, not forgery
    /// resistance.
    /// </summary>
    private static byte[] BuildExternalForm(
        string fieldName = "name",
        bool readOnly = false,
        bool docMdp = false,
        bool fieldMdpInclude = false)
    {
        var objects = new List<string>
        {
            docMdp
                ? "<< /Type /Catalog /Pages 2 0 R /AcroForm 4 0 R /Perms << /DocMDP 6 0 R >> >>"
                : "<< /Type /Catalog /Pages 2 0 R /AcroForm 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Annots [5 0 R] >>",
            "<< /Fields [5 0 R] /DA (/Helv 12 Tf 0 g) >>",
            $"<< /Type /Annot /Subtype /Widget /FT /Tx /T ({fieldName}) /V (original) /Ff {(readOnly ? 1 : 0)} /Rect [10 10 200 40] /P 3 0 R >>",
        };
        if (docMdp)
        {
            objects.Add(
                "<< /Type /Sig /ByteRange [0 999999 1000001 1] /Contents <0000> /Reference [<< /TransformMethod /DocMDP /TransformParams << /P 1 /V /1.2 >> >>] >>");
        }
        else if (fieldMdpInclude)
        {
            objects.Add(
                "<< /Type /Sig /ByteRange [0 999999 1000001 1] /Contents <0000> /Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(name)] >> >>] >>");
        }

        int size = objects.Count + 1;
        var pdf = new List<byte>();
        pdf.AddRange(Encoding.ASCII.GetBytes("%PDF-1.7\n"));
        var offsets = new List<int> { 0 };
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(pdf.Count);
            pdf.AddRange(Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"));
        }
        int xref = pdf.Count;
        pdf.AddRange(Encoding.ASCII.GetBytes($"xref\n0 {size}\n0000000000 65535 f \n"));
        foreach (int offset in offsets.Skip(1))
            pdf.AddRange(Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        pdf.AddRange(Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {size} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return pdf.ToArray();
    }

    /// <summary>External fixture where the read-only flag sits on the /Parent
    /// group only, exercising whole-integer flag inheritance.</summary>
    private static byte[] BuildGroupInheritedReadOnlyForm()
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /AcroForm 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] >>",
            "<< /Fields [5 0 R] /DA (/Helv 12 Tf 0 g) >>",
            "<< /T (group) /FT /Tx /Kids [6 0 R] /Ff 1 >>",
            "<< /T (leaf) /Rect [10 10 200 40] /Parent 5 0 R /P 3 0 R /Subtype /Widget >>",
        };
        int size = objects.Count + 1;
        var pdf = new List<byte>();
        pdf.AddRange(Encoding.ASCII.GetBytes("%PDF-1.7\n"));
        var offsets = new List<int> { 0 };
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(pdf.Count);
            pdf.AddRange(Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"));
        }
        int xref = pdf.Count;
        pdf.AddRange(Encoding.ASCII.GetBytes($"xref\n0 {size}\n0000000000 65535 f \n"));
        foreach (int offset in offsets.Skip(1))
            pdf.AddRange(Encoding.ASCII.GetBytes($"{offset:D10} 00000 n \n"));
        pdf.AddRange(Encoding.ASCII.GetBytes(
            $"trailer\n<< /Size {size} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return pdf.ToArray();
    }

    // ── Modification policy ─────────────────────────────────────────────────────

    [Fact]
    public async Task FillFormFields_DocMdpP1_RejectsTypedWithoutOutput()
    {
        var template = BuildExternalForm(docMdp: true);
        var snapshot = template.ToArray();

        var error = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template,
                new Dictionary<string, string> { ["name"] = "changed" }));

        Assert.Equal(PdfFormFillErrorKind.PermissionDenied, error.Kind);
        Assert.Equal(snapshot, template); // input never mutated
    }

    [Fact]
    public async Task FillFormFields_FieldMdpIncludeLocksListedField()
    {
        var template = BuildExternalForm(fieldMdpInclude: true);

        var locked = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template,
                new Dictionary<string, string> { ["name"] = "changed" }));
        Assert.Equal(PdfFormFillErrorKind.PermissionDenied, locked.Kind);
        Assert.Contains("FieldMDP", locked.Message);

        // Negative control: the same field fills when no lock is present.
        var unlinked = BuildExternalForm();
        var filled = await PdfOperations.FillFormFieldsAsync(unlinked,
            new Dictionary<string, string> { ["name"] = "changed" });
        Assert.Equal(unlinked, filled[..unlinked.Length]);
    }

    [Fact]
    public async Task FillFormFields_InheritedReadOnlyFlag_RejectsTyped()
    {
        var template = BuildGroupInheritedReadOnlyForm();

        var error = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template,
                new Dictionary<string, string> { ["group.leaf"] = "changed" }));

        Assert.Equal(PdfFormFillErrorKind.PermissionDenied, error.Kind);
        Assert.Contains("read-only", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FillFormFields_EncryptedBase_RejectsTyped()
    {
        using var doc = new PdfDocument();
        doc.EnableForms();
        using var page = PdfPage.A4();
        page.AddFormWidget(doc.AddTextField("full_name", 50, 700, 300, 720));
        doc.AddPage(page);
        doc.Encrypt("user", "owner");
        var template = doc.SaveToBytes();

        var error = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template,
                new Dictionary<string, string> { ["full_name"] = "changed" }));

        Assert.Equal(PdfFormFillErrorKind.PermissionDenied, error.Kind);
    }

    // ── Request-level failures ──────────────────────────────────────────────────

    [Fact]
    public async Task FillFormFields_UnknownField_HasInvalidInputKind()
    {
        var template = BuildExternalForm();

        var error = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template,
                new Dictionary<string, string> { ["absent"] = "x" }));

        Assert.Equal(PdfFormFillErrorKind.InvalidInput, error.Kind);
    }

    [Fact]
    public async Task FillFormFields_ValueUnencodableForAppearance_HasInvalidInputKind()
    {
        var template = BuildExternalForm();
        var snapshot = template.ToArray();

        var error = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template,
                new Dictionary<string, string> { ["name"] = "世" }));

        Assert.Equal(PdfFormFillErrorKind.InvalidInput, error.Kind);
        Assert.Equal(snapshot, template);
    }

    [Fact]
    public async Task FillFormFields_BatchMixesValidAndUnknown_FailsClosedWithoutPartialOutput()
    {
        using var doc = new PdfDocument();
        doc.EnableForms();
        using var page = PdfPage.A4();
        page.AddFormWidget(doc.AddTextField("writable", 50, 600, 300, 620));
        doc.AddPage(page);
        var template = doc.SaveToBytes();

        await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template, new Dictionary<string, string>
            {
                ["writable"] = "allowed",
                ["absent"] = "rejected",
            }));

        // The template is unchanged, and the same batch minus the unknown field
        // still fills cleanly afterwards (no poisoned state).
        var filled = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["writable"] = "allowed" });
        Assert.Equal(template, filled[..template.Length]);
        var fields = await new PdfExtractor().GetFormFieldsAsync(filled);
        Assert.Equal("allowed", fields.Single(f => f.FieldName == "writable").Value);
    }

    // ── Field kinds on existing bytes ───────────────────────────────────────────

    [Fact]
    public async Task FillFormFields_Checkbox_SelectsAndClearsExportState()
    {
        using var doc = new PdfDocument();
        doc.EnableForms();
        using var page = PdfPage.A4();
        page.AddFormWidget(doc.AddCheckBox("agree", 50, 700, 70, 720, exportValue: "Yes"));
        doc.AddPage(page);
        var template = doc.SaveToBytes();

        var on = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["agree"] = "Yes" });
        Assert.Equal(template, on[..template.Length]);
        var onFields = await new PdfExtractor().GetFormFieldsAsync(on);
        Assert.Equal("Yes", onFields.Single(f => f.FieldName == "agree").Value);

        var off = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["agree"] = "Off" });
        var offFields = await new PdfExtractor().GetFormFieldsAsync(off);
        Assert.Equal("Off", offFields.Single(f => f.FieldName == "agree").Value);
    }

    [Fact]
    public async Task FillFormFields_RadioGroup_SelectsDeclaredExportValue()
    {
        using var doc = new PdfDocument();
        doc.EnableForms();
        using var page = PdfPage.A4();
        page.AddFormWidget(doc.AddRadioGroup(
            "plan", 50, 700, 70, 720,
            new[] { ("A", "Alpha"), ("B", "Beta") }));
        doc.AddPage(page);
        var template = doc.SaveToBytes();

        var filled = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["plan"] = "B" });
        var fields = await new PdfExtractor().GetFormFieldsAsync(filled);
        var field = fields.Single(f => f.FieldName == "plan");
        Assert.Equal("radio", field.FieldType);
        Assert.Equal("B", field.Value);
    }

    [Fact]
    public async Task FillFormFields_ComboBox_StoresValueWithoutOptMembershipValidation()
    {
        using var doc = new PdfDocument();
        doc.EnableForms();
        using var page = PdfPage.A4();
        page.AddFormWidget(doc.AddComboBox(
            "city", 50, 700, 300, 720,
            new[] { ("NYC", "New York"), ("PAR", "Paris") }));
        doc.AddPage(page);
        var template = doc.SaveToBytes();

        // Pinned core behavior (#92 "invalid values"): the incremental filler
        // writes /V for choice fields without rejecting values outside /Opt.
        // This is the documented contract, not an enforcement claim.
        var filled = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["city"] = "ZZZ" });
        var fields = await new PdfExtractor().GetFormFieldsAsync(filled);
        Assert.Equal("ZZZ", fields.Single(f => f.FieldName == "city").Value);
    }

    [Fact]
    public async Task FillFormFields_TextFieldBeyondMaxLen_StoresValueWithoutEnforcement()
    {
        using var doc = new PdfDocument();
        doc.EnableForms();
        using var page = PdfPage.A4();
        page.AddFormWidget(doc.AddTextField("pin", 50, 700, 150, 720, maxLength: 4));
        doc.AddPage(page);
        var template = doc.SaveToBytes();

        // Pinned core behavior (#92): the incremental filler writes /V without
        // enforcing /MaxLen (or /Opt membership). The read path still reports
        // the declared limit. This is documented non-enforcement, not a claim
        // the viewer will accept the value.
        var filled = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["pin"] = "1234567890" });
        var fields = await new PdfExtractor().GetFormFieldsAsync(filled);
        var field = fields.Single(f => f.FieldName == "pin");
        Assert.Equal("1234567890", field.Value);
        Assert.Equal(4, field.MaxLength);
    }

    // ── Incremental-update integrity on a foreign-authored form ─────────────────

    [Fact]
    public async Task FillFormFields_ExternalForm_PreservesPrefixAndChainsIncrement()
    {
        var template = BuildExternalForm();

        var filled = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["name"] = "Ada Lovelace" });

        Assert.Equal(template, filled[..template.Length]);
        var trailer = Encoding.ASCII.GetString(filled[^512..]);
        Assert.Contains("/Prev", trailer); // ISO 32000-1 §7.5.6 update chain

        var fields = await new PdfExtractor().GetFormFieldsAsync(filled);
        Assert.Equal("Ada Lovelace", fields.Single(f => f.FieldName == "name").Value);
    }

    [Fact]
    public async Task FillFormFields_ExternalForm_RegeneratesTextAppearance()
    {
        var template = BuildExternalForm();

        var filled = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["name"] = "Ada" });

        // Synthesized /AP path: the appended update carries a Form XObject
        // appearance stream and NeedAppearances for non-compliant viewers.
        var appended = Encoding.ASCII.GetString(filled[template.Length..]);
        Assert.Contains("/Subtype /Form", appended);
        Assert.Contains("/NeedAppearances true", appended);

        var fields = await new PdfExtractor().GetFormFieldsAsync(filled);
        Assert.Equal("Ada", fields.Single(f => f.FieldName == "name").Value);
    }
}
