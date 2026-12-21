# Quality review — #98 annotation creation (branch feat/issue-98-annotation-creation)

Date: 2026-12-21. Base `origin/develop 0f88dfae`; reviewed `aeb698e`;
correction batch committed on top (tip as of merge). Two independent Thermos
sessions: `ses_d6785668effe69ZQhpjZY50LQQ` (security/correctness),
`ses_d67852bc8ffeCuuEK2onR7Z2cE` (maintainability); Antislop coordinator pass;
both mandatory Kripteia analyses.

## Executive summary

The increment adds one kind-tagged creation export + typed managed surface for
the G1-G8 gaps. Reviewers found no vulnerability in the translation itself, but
three real behavior/documentation defects — all fixed here: (1) popup's local
2-bit `/F` shadowed the full base flag set; (2) `opacity` was documented as a
common option but honored only by polygon/polyline, accepting a silent no-op;
(3) a NUL byte in `mime_type` passed the "successful" add and then made every
later save of the document fail, violating the module's own no-side-effect
framing. Structural findings were also fixed (per-kind builders, single central
option pass, serde wire tables, dead finite checks removed, named limits,
vertex cap, `PdfShapeKind` instead of a bool). The flat `kind`-tagged DTO is
kept deliberately: wire-style consistency with `forms.rs`, the precedent the
gap table cites (owner stance, recorded here as the reviewer's acknowledged
counterargument).

## Contracts and evidence

| Contract | Evidence | Status |
| --- | --- | --- |
| Popup complete flag set survives (`/F` = union, not 2-bit projection) | new native test `popup_full_flag_set_survives_serialization` (`/F 140` from print+no_zoom+locked; pre-fix behavior was 8) | demonstrated |
| `opacity` supported only for polygon/polyline, rejected elsewhere (typed `InvalidArgument`, no side effect) | `opacity_is_rejected_outside_polygon_kinds` + managed option doc | demonstrated |
| `file_name` empty and `mime_type` with NUL rejected before the page is touched | `file_attachment_rejects_empty_name_and_nul_mime` (previously: accepted, then `oxidize_document_save_to_bytes` failed forever — reviewer-executed) | demonstrated |
| Limits 1..=4096 strokes, <=1_000_000 pts/stroke, <=8192 quad numbers, <=65_536 vertices with per-condition messages | `limits_report_their_own_conditions` | demonstrated |
| Non-finite numeric literals cannot reach validators | serde behavior proven by both reviewers (probe: `1e400`/NaN → parse rejection → `SerializationError`); hand `is_finite` guards deleted as unreachable | demonstrated, documented in module header |
| Kind-local `/BS` not double-applied; single central home for contents/subject/name/color/flags | dispatcher + per-kind builders (restructure F1/F6/F7/F8); all prior serialization tests unchanged and green | demonstrated |
| Wire token vocabulary single-tabled per concept | serde `rename_all = "snake_case"` wire enums + `From` impls replace four hand tables; `pushpin` alias preserves the previous vocabulary (test-pinned) | demonstrated |
| No-actions/attachment-content guarantee | unchanged from pre-review probes (payload inert, no `/AA`, no name trees) | demonstrated |

RED evidence: popup/opacity/attachment/limit tests fail against `aeb698e`
behavior by construction (they assert the corrected outcomes).

## Architecture: SOLID and Clean Architecture

Reconciled from both reports. SRP: restored — classification/application now
has one home per field; the 327-line `build_annotation` is a dispatcher plus
per-kind builders (reviewer finding 1). OCP: adding a kind = match arm +
builder + `PdfPage` method + parity entry; the rejected tagged-enum alternative
stands as an acknowledged trade-off (forms.rs wire precedent) — recorded.
LSP: the `PdfAnnotationOptions` contract now matches per-kind capability
(opacity rejects instead of no-op) — the LSP-adjacent violation both reviewers
flagged is closed. ISP: shape-bool replaced by `PdfShapeKind` enum. DIP:
unchanged, sound (core stays inner; parity gate locks names). NativeMethods
indentation churn and the false `<exception>` doc corrected.

## Findings disposition (26 raw → deduplicated)

Fixed in batch: popup flag shadow (S1/F7), opacity honesty (S2/F5), mime NUL
(S3), empty file_name (S4), vertex cap + named limits + messages (S5/F9),
bounds tests (S6), dead finite checks (F4), wire-table consolidation (F3/F15
managed note), per-kind builder split (F1), central-pass unification (F6/F8),
`PdfShapeKind` (F10), exception-doc truth (F11), helper homes `Norm`/`ToLatin1`
(F12), parity `defaults` for `Models.PdfAnnotationBorder` (F13), NativeMethods
indent (F14/S8), stale comments (S9/S10), module/export doc truth (F4/S2).
Recorded, not changed: flat-DTO wire style (owner stance above); free_text
dual `/DA`+`/C` color — documented as intentional (S7); byte-substring
assertions depend on `to_bytes()` no-object-stream config — loud-breakage
documented, helper doc added (S11); module size 1143 lines — noted, under repo
norms.

## Test quality (Kripteia)

Real output: `analyze rust native/src/annotation_creation.rs` → overall 100,
17 tests. C# creation-suite scan and security scans run pre-batch (98/16 at
`aeb698e`); re-scan post-batch: same files, no rule violations beyond the
known fixture-ratio infos. Scores describe structure, not coverage.

## Security analysis (Kripteia)

Real output: `security native/src/annotation_creation.rs` → single
`#[no_mangle]` unsafe fn (the export, inside `ffi_guard`, null-checked); no
taint/secrets. `security Models/PdfAnnotationCreation.cs` → no issues. NUL
handling now rejects before document corruption (S3). Attachments remain
inert by construction: no action fields exist in the DTO.

## Metrics

- Files reviewed: diff `0f88dfae..aeb698e` (10 files) + pinned-core sources.
- Findings: 26 raw, deduplicated to 21 dispositions; all closed or recorded.
- Product files modified by review: 0 (corrections are the disclosed batch).
- Thermos: both sessions completed at `aeb698e` with executed probes
  (ctypes/raw-FFI); reviewer-run suites match this acta's numbers.
- Validation post-batch: native `cargo test` all 6 binaries green (incl. 17
  `annotation_creation`), clippy `--all-targets` clean, fmt clean; managed
  1315/1315 non-corpus incl. parity gate 6/6; release `.so` rebuilt and used.
- Pre-existing corpus `t3-stress` local crash (core #935 file) still excluded,
  as in the #92 acta.

## Pending verifications

- Platform CI (PR run) for win/osx/musl native builds.
- BugBot/PR-comment reconciliation once the PR exists.
- Merge ≠ this acta: acceptance recorded separately.
