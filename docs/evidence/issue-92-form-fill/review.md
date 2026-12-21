# Quality review — #92 incremental form-fill acceptance (branch feat/issue-92-form-fill-acceptance)

Date: 2026-12-21. Base: `origin/develop` `8a1a8ab`. Reviewed tip: `6479c36` +
the QR correction batch committed below (findings fixed pre-PR; the review
itself never edited the tree — corrections are a separate, disclosed batch).
Method: two independent Thermos reviewers (sessions `ses_d68338a2fffeBWfmSRyG1E7d6B`
security/correctness, `ses_d68335258ffeL6UlTXY30UtWDw` maintainability) on the
same scope; coordinator Antislop pass; both mandatory Kripteia analyses.

## Executive summary

The increment types the incremental form-fill error surface across the FFI and
managed layers and adds the #92 real-FFI behavioral acceptance suite. Both
reviewers found no functional defect in the shipped mapping or the fill path
itself; the finding set was documentation staleness, one unreachable public
enum member, prose-coupled test assertions, fixture duplication, and missing
discriminating controls — all fixed in the correction batch. SECURITY
scenarios from the acceptance text (DocMDP P=1 reject, P=2 allow, FieldMDP
per-field, inherited read-only, encrypted base) now have passing negative and
positive controls. Platform CI and merge remain the open items; this is not a
repository-wide certification.

## Contracts and evidence

| Contract | Source of truth | Evidence | Status |
| --- | --- | --- | --- |
| Core fill policy (DocMDP/FieldMDP/read-only/encrypted → `PermissionDenied`; unknown field → `FieldNotFound`; unencodable value → `EncodingError`) | oxidize-pdf 5.8.0 registry source (`writer/incremental_form_fill.rs`, `signatures/permissions.rs`), read directly by both reviewers | native 4/4 direct-core contract on the pin; FFI inline tests; managed suite | demonstrated |
| `oxidize_fill_existing_form_json` error codes (`Success/NullPointer/InvalidUtf8/InvalidArgument/PermissionError/PdfParseError/Panic`) | the `match` at `native/src/forms.rs` + rewritten `# Returns` doc | 7 native inline `fill_existing_form*` tests | demonstrated |
| `PdfFormFillException.Kind` mapping | `PdfOperations.ThrowIfFillError` | 14 policy tests + 8 fill fixations, 22/22 | demonstrated |
| Parity gate | `docs/parity-contract.json` + `ParityContractTests.Validate` | callable + `Kind` property + 15 #92 behavior tests registered; gate incl. mutation theories green | demonstrated |
| Blocker contrast against published 5.9.0 | core repo acta (blob-URL cited in `docs/FEATURE_PARITY.md`) | 9/9 probe recorded there | accepted as external evidence; not re-executed locally (pending) |

Mutation/RED evidence: the typed-mapping tests fail if the `match` arms are
reverted to the catch-all (`PdfParseError`) — the exact-class assertions
(`PermissionError`, `InvalidArgument`) would not compile/pass against the old
behavior; the P=2 and unlisted-field controls fail under an over-rejecting
boundary.

## Architecture: SOLID and Clean Architecture

Reconciled from both independent passes.

- SRP — supported. Classification lives only in the two boundary translators
  (native `match`, managed `switch`); policy stays in the pinned core.
- OCP — supported within the repo's per-operation mapping pattern. Reviewers
  noted three hand-rolled core-error mappers in native (`forms.rs`,
  `tagged_existing.rs`, `generation.rs`) with divergent arms; consolidating
  them is a repo-wide decision outside this increment (deferred, recorded).
- LSP — supported. `PdfFormFillException` is a subclass: base-type catches keep
  working (verified repo-wide; the two exact-type fixations updated
  deliberately). The code-3→9 reclassification for unknown fields is an
  observable ABI change on the native callable — recorded in CHANGELOG
  `[Unreleased]`.
- ISP — the initial enum shipped an unreachable `Encryption` member and
  decorative wire values; both removed in the correction batch.
- DIP — supported: managed depends on bridge-owned types; core taxonomy never
  crosses upward except as translated codes.

## Findings (flat, deduplicated across reviewers; disposition after each)

1. Stale `# Returns` FFI doc contradicting the new mapping — fixed (rewritten,
   enumerates all codes incl. `Panic`). [R1#1 / R2#5]
2. `PdfFormFillErrorKind.Encryption` unreachable (native folds
   `EncryptionError` into `PermissionError`; core 5.8.0 cannot emit it here);
   contradicted its own XML doc — fixed: member and switch arm deleted,
   encrypted base documented under `PermissionDenied`. [R1#2 / R2#1]
3. Native arm comment claimed encrypted bases route via `EncryptionError`;
   `EncryptionError` arm is forward-defense — fixed (comment corrected, arm
   kept, deviation from `tagged_existing.rs` on `EncodingError` justified).
   [R1#3 / R2#11 partial]
4. `InvalidArgument` conflates `FieldNotFound` and `EncodingError`; splitting
   needs a new ABI code (e.g. `ValueNotEncodable = 12`) — **owner decision
   2026-12-21: keep the merge, documented; no new cross-component contract
   code in this increment**. [R1#4]
5. Catch-all `DocumentFailure` absorbed `UnsupportedFeature` and mislabeled
   boundary codes — fixed: `UnsupportedFeature → NativeFailure`, doc reworded
   to "unclassified native failure, typically parse/structure". [R1#5 / R2#10]
6. Duplicated exception-message prefix (managed + native both prefix) — fixed:
   managed throws the native detail verbatim. [R1#6]
7. Stale test name `FillFormFields_UnknownField_ThrowsPdfExtractionException`
   after typed assertions — renamed (`...ThrowsPdfFormFillException`; not
   contract-registered). [R1#7]
8. Doc-vs-tip drift ("12 tests / 20/20") and "all core-supported field kinds"
   overstating coverage (no `/Ch` listbox, no push-button case) — fixed:
   listbox test added; claims narrowed to fillable kinds + documented
   non-enforcement; counts corrected. [R1#9/#10 / R2#14]
9. Missing allow-side DocMDP control (P=2): an over-rejecting boundary would
   have passed everything — fixed: `FillFormFields_DocMdpP2_AllowsFormFill`.
   [R1#11]
10. Prose-coupled rejection assertions (`Contains("read-only")`,
    `Contains("FieldMDP")`) in the new suite contradicted the "typed errors"
    goal — fixed: `Kind` + fixture shape discriminate; native last-error test
    now checks the bridge-owned prefix + field name (the documented
    pass-through contract). The pre-existing ReadOnly fixation keeps its prose
    check. [R1#9-test / R2#9]
11. CHANGELOG silent on the observable code reclassification — fixed
    (`[Unreleased]` entry). [R1#12]
12. Batch order → byte-nondeterminism (`/ID` second element) — documented in
    the method XML rather than sorted (behavior-preserving disclosure). [R1#13]
13. Managed enum carried decorative wire values; closest precedents
    (`PdfTaggedError`, `PdfIncrementalSaveError`) are valueless — fixed:
    explicit values removed; mapping is the contract. [R2#2]
14. `Kind`-property naming drift vs `Error`-property precedents — kept:
    `PdfXmpException.Kind` is the same-generation precedent; parity gate
    validates the property name, and the deviation is recorded here. [R2#3]
15. Duplicated error-detail preamble between `ThrowIfError`/`ThrowIfFillError`
    — fixed via shared `NativeErrorDetail`. [R2#4]
16. Triple hand-serialized fixture without sync markers — Rust pair now carries
    bidirectional mirror comments; the two Rust sides genuinely cannot share
    `cfg(test)` items. Follow-up target: seed `native/tests/common/` next
    native increment; a third Rust copy must not appear. [R2#6]
17. C# test duplication (xref tail ×2, inline managed template ×6) — fixed:
    `SerializePdfObjects` extracted; `PdfTestFixtures.ManagedFormTemplate`
    (canonical TestHelpers home) consumed; dead `fieldName` param removed.
    The old class's private `BuildTemplate` left untouched to avoid churning
    contract-registered fixations (noted, not a blocker). [R2#7/#8]
18. Pre-existing hygiene: untracked `dotnet/OxidizePdf.NET/test_write.tmp` in
    the packaged library folder (gitignored) — noted for manual cleanup,
    outside the diff. [R2#16]

## Test quality (Kripteia)

Real output, final tree:

- `kripteia analyze --language rust native/src/forms.rs` → overall 100, 25
  tests (infos only: `.unwrap()` in test setup, assertion-message nits).
- `kripteia analyze --language csharp dotnet/OxidizePdf.NET.Tests/PdfOperationsFillFormPolicyTests.cs`
  → 98/12 at first scan; after the correction batch re-scan: 96/14. Worst
  offenders are structural assert-to-setup ratios (fixture building counted as
  setup: `DocMdpP2_AllowsFormFill` 2 asserts/9 setup, `RadioGroup…` 2/10,
  `ComboBox…` 1/12). The ratio metric penalizes fixture volume, not assertion
  weakness; each of these reaches a typed `Kind`/value assertion on the affected
  branch. Kept as reported; not treated as a defect.
- `kripteia analyze --language csharp dotnet/OxidizePdf.NET.Tests/PdfOperationsFillFormTests.cs`
  → 96/8 (pre-existing fixations).

Scores describe test structure, not behavioral coverage; green scores do not
approve the contract.

## Security analysis (Kripteia)

- `kripteia security native/src/forms.rs` → 5 unsafe `#[no_mangle]` FFI
  functions (4 pre-existing exports + the fill export); no taint flows, no
  secrets, no dangerous functions reported. All five run inside `ffi_guard`
  (panic → `Panic(10)`), null-out pointers before fallible work, and the
  reviewer independently traced allocation/free symmetry on every arm.
- `kripteia security dotnet/OxidizePdf.NET/PdfOperations.cs` → no issues
  (degraded: partial syntax tree — noted as a tool limitation, mitigated by
  manual read of the changed region).
- `kripteia security dotnet/OxidizePdf.NET/PdfFormFillException.cs` → clean.

Security note (coordinator): DocMDP/FieldMDP enforcement here is tamper-evident
policy signaling on structurally valid signatures, explicitly NOT a
cryptographic boundary (core acta language carried into the test-class
doc-comment and FEATURE_PARITY). New fixtures contain no `/AA`, JavaScript,
embedded files or network use.

## Metrics

- Files reviewed: 8 changed + pinned-core sources + 3 precedent native/managed
  surfaces.
- Findings total: 18 (deduplicated from 29 raw); all fixed in-tree except
  #4 (owner decision), #14 (recorded deviation), #16/#17-partial (targets
  recorded), #18 (outside diff).
- Product files modified by the review itself: 0 (corrections are a separate
  author-approved batch).
- Thermos: `ses_d68338a2fffeBWfmSRyG1E7d6B` (correctness) and
  `ses_d68335258ffeL6UlTXY30UtWDw` (maintainability), both completed against
  `7ac0667`/`6479c36`.
- Antislop: UI rules not applicable (no UI in diff). Copy/comment pass: no
  generic filler or fabricated capability claims; one unsupported claim found
  by the audit itself (`/MaxLen` without a test) → test added before review
  batch was finalized (`6479c36`); em-dash usage matches the repo's existing
  convention (107 occurrences in base FEATURE_PARITY).
- Validation runs: native `cargo test` 290/290 + clippy/fmt clean; managed
  22/22 fill suite, parity gate 6/6, full suite without `CorpusRegressionTests`
  1299/1299 green, KernelMemory suite 15/15 green (final tip, 2026-12-21).

## Pending verifications

- Platform CI (all RIDs) runs on the PR itself; this review executed linux only.
- The 9/9 released-crate probe was accepted as external evidence from the core
  acta, not re-executed here.
- `CorpusRegressionTests.T3_Stress_AllPdfsParseWithoutCrash` does not complete
  locally: the shared `../oxidize-pdf/test-corpus/t3-stress` tree contains the
  core #935 lexer stack-overflow file (`58252dab…`), the documented local
  caveat of the 2026-12-20 core handoff. CI skips the corpus tier when the
  adjacent corpus is absent. Pre-existing; not attributable to this diff;
  excluded from the local full-suite gate.
- NuGet packaging content (`runtimes/**` native binaries per RID) is release
  territory, unchanged by this increment.

## Reconciliation

Both reviewers' executed evidence (correctness: cargo filtered + dotnet
filtered 27/27 on fresh native; maintainability: cargo 25/25 + 4/4 + 27/27 via
side-by-side binary) agrees the increment's behavior is faithful to core 5.8.0
semantics. Review completion is stated separately from acceptance: merge and
platform CI remain before this is called integrated.
