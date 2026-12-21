using System.Text;
using OxidizePdf.NET;
using OxidizePdf.NET.Models;
using OxidizePdf.NET.Tests.TestHelpers;

namespace OxidizePdf.NET.Tests;

/// <summary>
/// #92 behavioral acceptance for <see cref="PdfOperations.FillFormFieldsAsync"/>
/// through the real FFI: modification policies (DocMDP certification, FieldMDP
/// locks, inherited read-only flags, encrypted bases), typed error kinds, the
/// core-supported fillable field kinds, batch atomicity and appearance
/// contracts. Fixtures are either independently hand-serialized PDFs (not
/// produced by this library, the pre-existing-form stand-in) or built through
/// the managed API. Every rejection pairs with a structural negative control so
/// the discriminator is the policy dictionary, not message prose.
/// </summary>
public class PdfOperationsFillFormPolicyTests
{
    /// <summary>Serialize a flat indirect-object body into a minimal valid PDF
    /// (header, sequentially numbered objects, classic xref table, trailer).</summary>
    private static byte[] SerializePdfObjects(IReadOnlyList<string> objects)
    {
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

    /// <summary>
    /// Independently serialized one-page AcroForm PDF (same shape as the native
    /// direct-core contract fixture — keep them in sync): merged-widget text
    /// fields <c>name</c> and <c>other</c>, plus optional policy dictionaries.
    /// The signature is structurally valid but not cryptographically valid; the
    /// contract under test is policy enforcement consistency, not forgery
    /// resistance.
    /// </summary>
    private static byte[] BuildExternalForm(
        bool readOnly = false,
        int docMdpP = 0,
        bool fieldMdpInclude = false)
    {
        bool hasPolicy = docMdpP != 0 || fieldMdpInclude;
        var objects = new List<string>
        {
            hasPolicy
                ? $"<< /Type /Catalog /Pages 2 0 R /AcroForm 4 0 R /Perms << {(docMdpP != 0 ? "/DocMDP" : "/FieldMDP")} 7 0 R >> >>"
                : "<< /Type /Catalog /Pages 2 0 R /AcroForm 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Annots [5 0 R 6 0 R] >>",
            "<< /Fields [5 0 R 6 0 R] /DA (/Helv 12 Tf 0 g) >>",
            $"<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /V (original) /Ff {(readOnly ? 1 : 0)} /Rect [10 10 200 40] /P 3 0 R >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (other) /V (original) /Ff 0 /Rect [10 60 200 90] /P 3 0 R >>",
        };
        if (docMdpP != 0)
        {
            objects.Add(
                $"<< /Type /Sig /ByteRange [0 999999 1000001 1] /Contents <0000> /Reference [<< /TransformMethod /DocMDP /TransformParams << /P {docMdpP} /V /1.2 >> >>] >>");
        }
        else if (fieldMdpInclude)
        {
            objects.Add(
                "<< /Type /Sig /ByteRange [0 999999 1000001 1] /Contents <0000> /Reference [<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(name)] >> >>] >>");
        }
        return SerializePdfObjects(objects);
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
        return SerializePdfObjects(objects);
    }

    // ── Modification policy ─────────────────────────────────────────────────────

    [Fact]
    public async Task FillFormFields_DocMdpP1_RejectsTypedWithoutOutput()
    {
        var template = BuildExternalForm(docMdpP: 1);
        var snapshot = template.ToArray();

        var error = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template,
                new Dictionary<string, string> { ["name"] = "changed" }));

        Assert.Equal(PdfFormFillErrorKind.PermissionDenied, error.Kind);
        Assert.Equal(snapshot, template); // input never mutated
    }

    [Fact]
    public async Task FillFormFields_DocMdpP2_AllowsFormFill()
    {
        // Permission-level discrimination: an over-rejecting boundary (any
        // /Sig presence -> PermissionDenied) fails this control. Core permits
        // form filling under DocMDP P=2.
        var template = BuildExternalForm(docMdpP: 2);

        var filled = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["name"] = "changed" });

        Assert.Equal(template, filled[..template.Length]);
        var fields = await new PdfExtractor().GetFormFieldsAsync(filled);
        Assert.Equal("changed", fields.Single(f => f.FieldName == "name").Value);
    }

    [Fact]
    public async Task FillFormFields_FieldMdpIncludeLocksOnlyListedField()
    {
        var template = BuildExternalForm(fieldMdpInclude: true);

        // Discriminating control inside the same fixture: the lock names only
        // `name`, so `other` fills while `name` is rejected with the typed
        // permission kind.
        var locked = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template,
                new Dictionary<string, string> { ["name"] = "changed" }));
        Assert.Equal(PdfFormFillErrorKind.PermissionDenied, locked.Kind);

        var filled = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["other"] = "allowed" });
        Assert.Equal(template, filled[..template.Length]);
        var fields = await new PdfExtractor().GetFormFieldsAsync(filled);
        Assert.Equal("allowed", fields.Single(f => f.FieldName == "other").Value);
    }

    [Fact]
    public async Task FillFormFields_InheritedReadOnlyFlag_RejectsTyped()
    {
        var template = BuildGroupInheritedReadOnlyForm();

        var error = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template,
                new Dictionary<string, string> { ["group.leaf"] = "changed" }));

        Assert.Equal(PdfFormFillErrorKind.PermissionDenied, error.Kind);
    }

    [Fact]
    public async Task FillFormFields_EncryptedBase_RejectsTyped()
    {
        var template = PdfTestFixtures.ManagedFormTemplate((doc, page) =>
            page.AddFormWidget(doc.AddTextField("full_name", 50, 700, 300, 720)),
            encrypt: true);

        var error = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template,
                new Dictionary<string, string> { ["full_name"] = "changed" }));

        Assert.Equal(PdfFormFillErrorKind.PermissionDenied, error.Kind);
    }

    // ── Request-level failures ──────────────────────────────────────────────────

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
        var template = PdfTestFixtures.ManagedFormTemplate((doc, page) =>
            page.AddFormWidget(doc.AddTextField("writable", 50, 600, 300, 620)));

        var error = await Assert.ThrowsAsync<PdfFormFillException>(() =>
            PdfOperations.FillFormFieldsAsync(template, new Dictionary<string, string>
            {
                ["writable"] = "allowed",
                ["absent"] = "rejected",
            }));
        Assert.Equal(PdfFormFillErrorKind.InvalidInput, error.Kind);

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
        var template = PdfTestFixtures.ManagedFormTemplate((doc, page) =>
            page.AddFormWidget(doc.AddCheckBox("agree", 50, 700, 70, 720, exportValue: "Yes")));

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
        var template = PdfTestFixtures.ManagedFormTemplate((doc, page) =>
            page.AddFormWidget(doc.AddRadioGroup(
                "plan", 50, 700, 70, 720,
                new[] { ("A", "Alpha"), ("B", "Beta") })));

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
        var template = PdfTestFixtures.ManagedFormTemplate((doc, page) =>
            page.AddFormWidget(doc.AddComboBox(
                "city", 50, 700, 300, 720,
                new[] { ("NYC", "New York"), ("PAR", "Paris") })));

        // Pinned core behavior (#92 "invalid values"): the incremental filler
        // writes /V for choice fields without rejecting values outside /Opt.
        // This is the documented contract, not an enforcement claim.
        var filled = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["city"] = "ZZZ" });
        var fields = await new PdfExtractor().GetFormFieldsAsync(filled);
        Assert.Equal("ZZZ", fields.Single(f => f.FieldName == "city").Value);
    }

    [Fact]
    public async Task FillFormFields_ListBox_StoresDeclaredOptionValue()
    {
        var template = PdfTestFixtures.ManagedFormTemplate((doc, page) =>
            page.AddFormWidget(doc.AddListBox(
                "size", 50, 700, 300, 720,
                new[] { ("S", "Small"), ("M", "Medium") })));

        var filled = await PdfOperations.FillFormFieldsAsync(template,
            new Dictionary<string, string> { ["size"] = "M" });
        var fields = await new PdfExtractor().GetFormFieldsAsync(filled);
        var field = fields.Single(f => f.FieldName == "size");
        Assert.Equal("listbox", field.FieldType);
        Assert.Equal("M", field.Value);
    }

    [Fact]
    public async Task FillFormFields_TextFieldBeyondMaxLen_StoresValueWithoutEnforcement()
    {
        var template = PdfTestFixtures.ManagedFormTemplate((doc, page) =>
            page.AddFormWidget(doc.AddTextField("pin", 50, 700, 150, 720, maxLength: 4)));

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
