# Session closed — 2026-10-19, 0.20.0 published

Objective completed: core 5.5.0 APIs implemented, reviewed, validated and published
as OxidizePdf.NET 0.20.0. XMP, calculations, lazy/streaming readers and supported
batch jobs are included; blocked capabilities are not claimed complete.

Repository: local `release/0.20.0` at `13e2590345d4a11955cf91020aa32f8ec6ee92a5`.
PR #109 merged into develop as `8cb68853a7ab54ebc777bdd8e02a55bdeeb84eea`;
PR #110 merged into main as `fbb2b915ff1ce1008c9bf82e8dc60b20bcd072d6`.
Annotated tag `v0.20.0` targets that main commit; its tree matches the validated
release head. No branch changes, commits, pushes or external updates during closure.
Only SESSION_SUMMARY.md remains modified. Its pre-existing history is preserved;
closure adds this entry rather than claiming ownership of all historical changes.
No project processes intentionally left running; CI/release watches completed.

## Validation and published artifacts

- Local Release: 1228 library tests +15 Kernel Memory tests passed.
- Native: 274 passed; one ignored known DocMDP failure reproduced explicitly.
- Clippy all targets/features with warnings denied; format and ABI/parity checks passed.
- Rust/C# test-quality and security review completed; details/limitations below.
- Candidate PR CI `39310679115` and release PR CI `39322042006`: all 15 jobs passed,
  including eight native targets, four .NET platforms and actual NuGet consumption
  on .NET 8/9/10. Release workflow `39326350586` succeeded.
- Public NuGet and GitHub downloads pass the eight-RID/three-TFM/package-identity
  checker; every payload matches, excluding NuGet's repository signature.
- Release: https://github.com/bzsanti/oxidize-pdf-dotnet/releases/tag/v0.20.0
- NuGet: https://www.nuget.org/packages/OxidizePdf.NET/0.20.0
- No benchmark/performance claim was added. Reused current validation; no broad
  suite was launched merely to close the session.

## Outstanding and next actions

1. Core #794 -> downstream #92: filler must reject DocMDP P=1 before output, with
   writable and allowed-policy controls; then finish remaining form acceptance.
2. Core #795 -> downstream #98: expose usable public polyline option types; an
   external consumer must compile and non-default ending options must read back.
3. Core #797 -> downstream #101: implement Rotate/Compress or return explicit
   unsupported errors; verify actual operation results. Current binding rejects
   the entire request before work. Timeouts do not interrupt/roll back jobs.
4. #89 OCR/core #708 and #104 exact-token verification remain separate outstanding
   work. Reconcile downstream issue status against released acceptance evidence;
   none of these blocked issues was closed during publication or session closure.
5. Next implementation action: inspect upstream fixes/releases, reproduce each
   contract against the chosen exact pin, then adopt it and complete its binding
   tests. Do not infer a correction from an upstream closed status alone.

Useful commands (from repository root):
```sh
cargo test --manifest-path native/Cargo.toml --test incremental_form_core_contract -- --include-ignored
cargo check --manifest-path /tmp/core550-annotation-access/Cargo.toml
python3 validation/check_package.py /tmp/oxidize-020-published.nupkg
gh run view 39326350586 --repo bzsanti/oxidize-pdf-dotnet
```
The first two commands intentionally reproduce current core failures. Core sources
remain unmodified; no replacement signature policy or fake batch operation was added.

## Closure cleanup

Inventory started `2026-10-19T21:35:07.158372+00:00`; five-day cutoff `2026-10-14T21:35:07.158372+00:00`.
Read-only inventory: `/tmp/oxidize-close-inventory.json` (resolved paths, mtimes,
counts and bytes). Exactly these project/session scopes were inspected:
- `/tmp/oxidize-020-pack`
- `/tmp/oxidize-020-complete`
- `/tmp/oxidize-020-validated`
- `/tmp/oxidize-020-github-published`
- `/tmp/oxidize-020-ci-artifacts`
- `/tmp/oxidize-020-consumer-packages`
- `/tmp/unblocked-ownership-mutant`
- `/tmp/core550-annotation-access`
- `/home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/artifacts/packages`
- `/home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/artifacts/consumer-packages`
- `/home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native/target`

Temporary files: deleted 0; preserved 1879 regular files and
1 symlink. Retained recent artifacts, required reproducers and package
restore inputs. Older inherited mtimes in copied fixtures/restored packages are
not evidence of disposability; those groups remain intact. No broad /tmp, shared
cache or home-directory scan/purge. Standalone session logs and published package
files referenced here/below were also preserved without scanning their parent.

Cargo sweep version: `cargo-sweep-sweep 0.8.0`. Exact commands:
```sh
cargo sweep --dry-run --time 5 /home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native
cargo sweep --time 5 /home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native
```
Preview and execution both confined to this workspace's native/target and both
succeeded. Reported recovery **862.97 MiB**; inventory delta
884 files / 904886845 bytes; 11529 build files remain.
Logs: `/tmp/oxidize-close-sweep-preview.log`, `/tmp/oxidize-close-sweep.log`;
counts: `/tmp/oxidize-close-cleanup-result.json`. No cleanup failures. No other
old candidate was deemed safely disposable; preserved groups above need explicit
review if future deletion is desired. Tracked sources and validation evidence
were preserved; final git diff check passed. Handoff is local, uncommitted.

---

# Published — 0.20.0, 2026-10-19

User authorized continuing from validated candidate to integration/publication.
PR #109 merged into develop as 8cb68853a7ab54ebc777bdd8e02a55bdeeb84eea.
Release PR #110 (release/0.20.0 -> main) passed CI run 39322042006 on exact
head 13e2590345d4a11955cf91020aa32f8ec6ee92a5 and merged with history preserved.
Main merge commit: fbb2b915ff1ce1008c9bf82e8dc60b20bcd072d6. Verified its tree
is identical to validated release head. Annotated tag v0.20.0 pushed to that SHA.
Release workflow 39326350586 completed SUCCESS. NuGet accepted the package;
after brief indexing delay, downloaded the actual public 0.20.0 nupkg from the
NuGet flat-container endpoint. Both NuGet and GitHub release packages pass the
eight-RID/three-TFM/metadata layout checker. Every payload matches across both
downloads (NuGet repository signature excluded). GitHub release notes updated
with complete changelog and explicit core limitations.
Release: https://github.com/bzsanti/oxidize-pdf-dotnet/releases/tag/v0.20.0
NuGet: https://www.nuget.org/packages/OxidizePdf.NET/0.20.0
Evidence: /tmp/oxidize-020-publication-watch.log; public downloads at
/tmp/oxidize-020-published.nupkg and /tmp/oxidize-020-github-published/.
Local branch release/0.20.0; only this historical handoff remains uncommitted.
No blocked capability issues closed. Core #794/#795/#797 remain documented.

---

# Release validation complete — 0.20.0, 2026-10-19

User authorized continuation until release validation (no publication).
Branch feat/core-550-release-validation, PR #109 into develop.
Candidate implementation commit f53069e; metadata-validator correction 5de06f4.
Initial CI run 39301527357: eight native builds, four .NET suites, lint and security
all passed; NuGet job failed only because its new checker assumed nuspec schema
2013 instead of the valid 2012 namespace. Corrected namespace-independent element
lookup while enforcing package ID/version. Complete local package with all eight
CI binaries now passes; a wrong-version package is rejected at the intended check.
Final pull_request CI run 39310679115 PASSED all 15 jobs on exact head
5de06f4568ae529d196fdddc778ce0581a7bf182. All eight native builds, four managed
platform suites, lint/native tests, security and full NuGet consumption passed.
Validated package: /tmp/oxidize-020-validated/OxidizePdf.NET.0.20.0.nupkg; artifact
validated-nuget-candidate on the CI run. Local recheck of downloaded package passes.
Candidate ready for integration/release decision, with documented core exclusions.
Release solution locally passes 1228 library tests +15 Kernel Memory tests. Real
PackageReference consumers pass on .NET 8 and 10; .NET 9 execution is delegated
to CI, where it also passed with all three SDKs installed. New CI job validates eight native RIDs,
three managed TFMs, nonempty assets and exact identity, then executes consumers.
NuGet source mapping forces this package to come from the fresh candidate feed.
No release tag, merge, NuGet publish or release workflow dispatch performed.
Evidence: /tmp/oxidize-020-{tests,consumer,complete,format,ci-failed}.log;
/tmp/oxidize-020-ci-final-watch.log. Previous handoff remains below.

---

# Implementation continuation — 2026-10-19

Supersedes the earlier candidate-only status below. User requested all unblocked
issues. Implemented local typed FFI/.NET APIs for #91 XMP, #93 calculations,
#100 lazy/streaming and #101 batch; runtime tests and API parity gate added.
Core is pinned to 5.5.0. New blockers: #92 filler bypasses DocMDP P=1; #98 polyline
ending options require a private core type; #101 Rotate/Compress only copy files.
Batch rejects those unsupported operations before any work. No core replacement.
Finite acceptance ledger, contracts, review findings and evidence are at the top
of docs/FEATURE_PARITY.md. Full managed run 1227 pass/1 stream-position failure;
corrected initialization and final affected suite 39/39 pass. Native 274 pass with
one ignored known DocMDP reproducer. Ownership mutation is killed by the disposal
test. Rust/C# test/security scans and Clippy completed; platform CI remains pending.
Subsequently, on user request, registered core issues #794 (form DocMDP),
#795 (polyline public types), #797 (batch copy-only placeholders), each linked
to its downstream issue. No commit, PR or issue closure. Workspace includes prior adoption
changes and probes as well as these new APIs. Three upstream contracts need fixes
before full issue acceptance; historical notes below are preserved for provenance.

---

# Continuation — 2026-10-19, core 5.5.0 adopted locally

Supersedes the old 5.4.2 pin/blocker statements below. Official release verified;
exact native pin/parity contract updated to 5.5.0 and local ignored lock resolved.
273 native tests pass with zero ignored; former 13 failing diagnostics now active.
#93 probes additionally verify typed value/event access. Clippy all targets/features
passes. Rebuilt linux-x64 debug runtime. Full managed run gave 1185 pass/10 fail;
traced failures to stricter XMP/reference validation and corrected the independent
fixtures/expected diagnostics. Final affected suite: 55 pass, with remaining 1141
unchanged cases reusing their full-run passing evidence. Added real-FFI #92 batch
ReadOnly rejection and writable recovery regression to parity gate. Corrected
hardcoded core-version mutation and stale appearance/cancellation/policy docs.

Both Kripteia analyses ran for Rust/C#; limitations and finite requirement ledger
are at the top of docs/FEATURE_PARITY.md. No full parity or issue completion claim.
#708 remains OPEN, #758 CLOSED; #104 old /tmp prototype is absent and needs
reconstruction. #91/#93 are now candidates for full binding implementation;
#92 still requires complete field/signature/lock/appearance/error acceptance.
Platform CI, commit/PR/integration remain pending. No remote writes performed.
Preserved pre-existing Markdown changes and all five native/tests probes.
Evidence logs: /tmp/core550-*.log; exact file names in FEATURE_PARITY.md.

---

# Session closed — 2026-10-17

This section supersedes earlier next-action and pending-integration notes.
Branch `feat/incremental-form-parity`, HEAD `3457d2021519ccd7df48d54a3204bacfb616928c`
(integrated develop). Core remains pinned to 5.4.2; no dependency upgrade.

## Completed and remote state last verified during the session

- Corrected #94 test formatting only, commit 2d84db0; exact CI format command
  passed locally. All 14 PR CI jobs passed on that exact head, event pull_request,
  run 39054241586. PR #108 squash-merged as 3457d2 with user authorization.
  #94 closed and #81 checklist updated. No remaining open PRs at last check.
- #92 read-only-field failure filed as core #770; #93 inaccessible system values/
  events and transitive-recalculation failure as #771; #98 attachment loss/MIME
  round-trip failure as #774; #101 timeout/stop-on-error failures as #776.
  Downstream issue descriptions were updated with evidence and remaining work.
- #100 pinned lazy/streaming failures reproduced. Core #724/#725 are CLOSED;
  their corrections have not been adopted/tested here. Memory contract #758 OPEN.
- Latest issue list: #81 plus #89/#91/#92/#93/#98/#100/#101/#104 open. All eight
  capability issues have initial feasibility review, not exhaustive acceptance.
  The earlier count of eight unblocked issues was incorrect and is superseded.

## Evidence and limits

New direct-core probes in native/tests (uncommitted):
- incremental_form_core_contract.rs: explicit run 2 controls pass, 1 expected
  ReadOnly rejection failure; normal run 2 pass/1 ignored. Core #770.
- calculation_core_contract.rs: explicit 2 pass/1 expected propagation failure;
  normal 2 pass/1 ignored. External consumer /tmp/calculations93-access shows six
  E0616 errors after enabling compression. System runtime evidence is event count,
  not inaccessible value readback. Core #771.
- annotation_creation_core_contract.rs: explicit 2 pass/2 expected failures;
  normal 2 pass/2 ignored. FreeText/Ink controls pass. MIME root cause not proved.
  Initial get_page harness failure fixed before evidence collection. Core #774.
- stream_batch_core_contract.rs: explicit 2 pass/4 expected failures; normal
  2 pass/4 ignored. One-page reader and mixed batch/order/worker-bound controls
  pass. Memory-limit non-enforcement is source evidence only; optional performance/
  rayon/RID paths not runtime-tested. #100 and core #776.

Each new probe passed focused Clippy with warnings denied. Rust formatting and
`git diff --check` pass, rechecked at closure. No broad suite or benchmark launched
for closure. Diagnostic ignored failures are NOT passing feature acceptance.
Full implementation, real-FFI acceptance, quality/security review and platform CI
remain pending for these blocked capabilities. No replacement core behavior added.

Evidence retained:
- /tmp/form-validation-format-20261017.log
- /tmp/form-validation-ci-result-20261017.json (14 successful jobs rechecked)
- /tmp/form-validation-ci-20261017.log
- /tmp/incremental-form-core-20261017.log
- /tmp/calculations93-core.log and /tmp/calculations93-access.log
- /tmp/annotations98-core.log and /tmp/stream-batch-core.log

Reproduction (replace NAME with the relevant stem above):
`cargo test --offline --manifest-path native/Cargo.toml --test NAME -- --include-ignored`
Expected current failure; omit `--include-ignored` for controls only.
`cargo clippy --offline --manifest-path native/Cargo.toml --test NAME -- -D warnings`

## Ownership and next action

Pre-existing changes on entry: SESSION_SUMMARY.md, docs/FEATURE_PARITY.md and
native/tests/xmp_core_contract.rs. Preserve them. This session added the four
probes listed above and tracking/handoff updates; only the #94 formatting fix
was committed/pushed/integrated. Current dirty state is both Markdown files and
native/tests/ (five probes total). No active process intentionally left running.
No commit, branch switch, remote write or new implementation during closure.

Next recommended action: reconcile released core fixes with the eight remaining
issues, starting with #104's existing local token-budget reproduction and whether
it has an upstream issue. Preserve /tmp/tokens104-prototype, /tmp/tokens-oracle-env
and /tmp/tokens-core-budget.log from the prior session. #89 depends on #708;
#91 on #763/#741 (statuses were not refreshed at closure). Check current upstream
status/releases before selecting an upgrade; do not infer adoption from closed
issues. #81 still requires exhaustive public-API inventory and full parity.

## Closure cleanup

Cleanup started 2026-10-17T20:48:35.640329+00:00; five-day cutoff 2026-10-12T20:48:35.640329+00:00.
Read-only inventory restricted to /tmp/calculations93-access and these exact
project-session files (no shared /tmp/cache traversal):

- /tmp/calculations93-access.log
- /tmp/calculations93-core.log
- /tmp/calculations93-upstream.md
- /tmp/annotations98-core.log
- /tmp/annotations98-upstream.md
- /tmp/stream-batch-core.log
- /tmp/batch101-upstream.md
- /tmp/incremental-form-core-20261017.log
- /tmp/core-readonly-issue.md
- /tmp/core-open-20261017.json
- /tmp/core-open-calculations93.json
- /tmp/core-open-annotations98.json
- /tmp/core-open-batch-stream.json
- /tmp/parity81-current.json
- /tmp/parity81-updated.md
- /tmp/form-validation-format-20261017.log
- /tmp/form-validation-ci-20261017.log
- /tmp/form-validation-ci-result-20261017.json
- /tmp/issue92-current.json
- /tmp/issue92-updated.md
- /tmp/issue93-current.json
- /tmp/issue93-updated.md
- /tmp/issue98-current.json
- /tmp/issue98-updated.md
- /tmp/issue100-current.json
- /tmp/issue100-updated.md
- /tmp/issue101-current.json
- /tmp/issue101-updated.md

Preserved 626 files, 219118992 logical bytes: current required
evidence/reproducer artifacts. Deleted 0; reclaimed 0 bytes; failures 0; uncertain
candidates 0 in this scope. Symlinks were not followed. Inventory:
/tmp/parity-close-inventory.json. Prior session artifacts outside this explicit
scope were not scanned or removed. Closure logs/inventory also retained.

cargo-sweep 0.8.0, workspace resolved via cargo locate-project to native/Cargo.toml:
`cargo sweep --dry-run --time 5 /home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native`
reported nothing eligible, confined to native/target. Then:
`cargo sweep --time 5 /home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native`
cleaned nothing (0 bytes). Logs /tmp/parity-close-sweep-preview.log and
/tmp/parity-close-sweep.log. Tracked-file hashes verified unchanged by cleanup;
all inventoried evidence still exists. Only this handoff is changed for closure.

---

# Current verification — #100/#101, 2026-10-17

User requested verification of both remaining candidates. Completed against
pinned core 5.4.2; probe native/tests/stream_batch_core_contract.rs and log
/tmp/stream-batch-core.log. Explicit run: 2 controls pass/4 acceptance failures;
normal run: 2 pass/4 ignored known failures. Formatting and focused Clippy pass.

#100: ordinary reader sees 1 page, lazy sees 0, streamer invents three A4 pages
for a real 321x456 one-page PDF. Upstream #724/#725 are CLOSED, corrections not
adopted in pinned core; memory/options #758 remains OPEN. No newer release tested.
#101: 30ms job succeeds despite timeout 1ms; serial stop_on_error executes the
next operation after custom failure. Mixed success/error/order and <=2 active
worker control passes. Memory cap is unused by source inspection only. Filed
https://github.com/bzsanti/oxidizePdf/issues/776; optional performance/rayon and
RID packaging remain unvalidated. Both downstream issue descriptions updated.

No product implementation, dependency change, commit, PR or CI. No running
verification process. Preserve all previous notes/probes on branch
feat/incremental-form-parity at develop 3457d2. Full binding acceptance/review
remains pending for both; initial claim of eight independent issues is obsolete.
Next: reconcile released core corrections/dependencies before choosing another
implementation; do not substitute core behavior in .NET.

---

# Current continuation — #98 blocked, 2026-10-17

Selected annotation creation #98. Inventory of core families versus existing
PdfPage constructors recorded in docs/FEATURE_PARITY.md. Confirmed attachment
blocker in core 5.4.2, filed https://github.com/bzsanti/oxidizePdf/issues/774:
FileAttachment conversion discards payload, final /FS/EF/F is a direct dictionary
with Type/Length rather than a stream reference. MIME text/plain additionally
returns an empty parsed annotation dictionary; exact cause not established.
FreeText contents/alignment and Ink stroke-coordinate controls pass.

Probe native/tests/annotation_creation_core_contract.rs; explicit run 2 pass/2
acceptance failures, normal run 2 pass/2 known failures ignored. Formatting and
focused Clippy pass. Evidence /tmp/annotations98-core.log. Initial unimplemented
get_page harness corrected via Pages/Kids traversal, not counted as defect.
#98 updated with upstream dependency; remains incomplete. No production changes,
commit, PR or CI. Full implementation review and platform CI still required.
No process intentionally remains active. Prior notes/probes preserved on branch
feat/incremental-form-parity at integrated develop 3457d2.

Next for #98: adopt released #774 correction and implement full creation/options
contract with real-FFI tests, parity and review/CI. Remaining candidates #100 and
#101 need actual core-contract checks; do not reuse the earlier eight-unblocked
count, which omitted local and newly reproduced blockers. #100 also has known
upstream memory/lazy work (#725/#758) from the earlier core issue listing.

---

# Current continuation — #93 blocked, 2026-10-17

User selected #93. Pinned core 5.4.2 feasibility investigation now has concrete
blockers in https://github.com/bzsanti/oxidizePdf/issues/771:
1. FormCalculationSystem exposes no typed value getter; its engine and all five
   CalculationEvent fields are private. External consumer yields six E0616 errors.
2. System two-hop recalculation emits 2 events instead of 3; source only scans
   immediate dependencies. This is event evidence, not inaccessible value readback.
Lower CalculationEngine two-hop values/order and direct system/cycle controls pass.

Probe native/tests/calculation_core_contract.rs; explicit run two pass/one fail,
normal run two pass/one ignored. Formatting, focused Clippy and diff checks pass.
Compile reproducer /tmp/calculations93-access (compression feature needed), logs
/tmp/calculations93-access.log and /tmp/calculations93-core.log. Upstream issue
contains full reproducible code and acceptance criteria. #93 remains incomplete.
No production API/dependency changes or core workaround. Full implementation
review and platform CI remain pending. No active build/test process.
Branch remains feat/incremental-form-parity at 3457d2; all prior notes/probes
preserved. No commit or PR for these diagnostic-only investigations.

Next for #93: adopt released core correction #771, then implement full typed
FFI/managed surface, missing-reference/arithmetic/ownership behavior, parity,
quality/security review and PR-based CI. #98 is the next unaudited independent
candidate; do not claim it unblocked without checking its actual core contract.

---

# Current continuation — #92 blocked, 2026-10-17

#94 closed after PR #108 integration; #81 checklist updated. Current branch
feat/incremental-form-parity is based on origin/develop 3457d2. Existing dirty
notes and XMP probes preserved. No product or dependency changes.

#92 already has FillFormFieldsAsync/FFI fill_many support, overlooked by its issue
body. New direct-core diagnostic native/tests/incremental_form_core_contract.rs
confirms ReadOnly /Ff 1 is not enforced in core 5.4.2. Explicit run: two controls
pass, read-only rejection fails. Normal run: two pass, one known failure ignored.
Formatting and focused Clippy pass. Log /tmp/incremental-form-core-20261017.log.
Upstream issue https://github.com/bzsanti/oxidizePdf/issues/770 contains the full
reproducer and acceptance criteria. Downstream #92 records the blocker; remains
incomplete pending core adoption and remaining FFI/behavior/policy/review/CI work.
No PR, commit or CI started for diagnostic-only work. No active test process.
Next independent candidate is #93, whose inaccessible values/events need contract
investigation; #91/#92/#89 and #104 have known core blockers. Do not implement
core replacements in the binding. Full implementation review remains pending.

---

# Integration confirmed — 2026-10-17

User authorized merging green PRs. PR #108 was the only open PR; all 14
checks passed on 2d84db0. Squash merged into develop as
3457d2021519ccd7df48d54a3204bacfb616928c. GitHub confirms MERGED and no
remaining open PRs. Issue #94 remains OPEN (develop merge did not auto-close).
Local branch and preexisting uncommitted notes/probes preserved.
This integration status supersedes pending-integration notes below.

---

# Current continuation — 2026-10-17

Resumed #94 PR #108 after discovering #91/#104 core blockers in the existing
handoff. Commit 2d84db0 fixes only FormValidationTests.cs whitespace and is pushed
to feat/form-validation. Non-whitespace content identity verified; the exact CI
command `dotnet format --verify-no-changes --verbosity diagnostic` passed
(537 files, zero changes), log /tmp/form-validation-format-20261017.log.
Previous CI ultimately had 13 successful jobs and one formatting failure.
PR CI completed successfully: all 14 jobs passed on exact head 2d84db0,
event pull_request, run 39054241586. Evidence:
/tmp/form-validation-ci-result-20261017.json and
/tmp/form-validation-ci-20261017.log. No watcher remains running.
Next action: integrate PR #108 when authorized, then close #94/update #81.
Existing functional/security evidence remains applicable to this whitespace-only
change. Preserve earlier dirty notes and XMP probes. No merge or issue closure.

---

# Current handoff — 2026-10-16 session closed

This section supersedes older progress notes below. Branch `feat/form-validation`,
HEAD `54d74436302319c1c2119af1559ef08ea09307f7`, published to origin.
Core remains oxidize-pdf 5.4.2. PR #107 was merged as d47a087; #99 is closed.
PR #108 implements #94 and remains unmerged:
https://github.com/bzsanti/oxidize-pdf-dotnet/pull/108

**Blocking CI failure:** run 38915307140 reports 10 successful checks and one
failed check, Lint and Format. Five native builds, four .NET platform tests and
Security Audit passed. Check .NET Formatting fails with WHITESPACE diagnostics
in FormValidationTests.cs lines 106, 107 and 118 (initializer/lambda layout);
exit code 2. This is introduced test formatting, not a baseline failure.
No correction was started during session closure. Local earlier formatting
evidence covered Rust, not this .NET gate; do not describe all formatting as green.
Logs: /tmp/form-validation-ci-result.json and /tmp/form-validation-ci-failed.log.
Run: https://github.com/bzsanti/oxidize-pdf-dotnet/actions/runs/38915307140

Next action: format the affected test file, review that diff, verify the CI command,
commit/push the correction when continuing authorized implementation, and wait for
PR-based CI on the new head. Do not merge or close #94 until all required checks
pass and integration is authorized. Reproduce from dotnet/:
`dotnet format --verify-no-changes --verbosity diagnostic`.
Targeted fix from repository root:
`dotnet format dotnet/OxidizePdf.sln --include dotnet/OxidizePdf.NET.Tests/FormValidationTests.cs`.
Inspect resulting paths/diff before staging; preserve unrelated notes/probes.

Completed local evidence, not rerun at closure:
- 45 managed cases passed, /tmp/form-validation-final.log:
  `dotnet test dotnet/OxidizePdf.NET.Tests/OxidizePdf.NET.Tests.csproj --no-restore --filter 'FullyQualifiedName~FormValidationTests|FullyQualifiedName~ParityContractTests|FullyQualifiedName~FfiAbiConformanceTests|FullyQualifiedName~PdfOperationsFillFormTests|FullyQualifiedName~PdfExtractorFormsTests|FullyQualifiedName~PdfDocumentFormsWriteTests'`.
- 251 native unit cases passed, /tmp/form-validation-native.log:
  `cargo test --offline --manifest-path native/Cargo.toml`.
  Separate XMP probe: one control passes, five known upstream failures ignored.
- `cargo clippy --offline --manifest-path native/Cargo.toml --all-targets --all-features -- -D warnings`
  passed, /tmp/form-validation-clippy.log; Rust fmt passed.
- Real-FFI, ordered diagnostics, request limits, snapshots and owned output covered.
  Isolated custom-predicate mutation caused three intended failures and three controls
  passed (/tmp/form-validation-mutant.log). Required Kripteia quality/security ran;
  /tmp/form-validation-qr-rust.log, /tmp/form-validation-qr-csharp.log and
  /tmp/form-validation-qr-final-tests.log. See docs/FEATURE_PARITY.md for limitations.

Dirty files preserved: SESSION_SUMMARY.md includes earlier handoffs and this closure;
docs/FEATURE_PARITY.md includes earlier XMP notes plus current PR/CI updates;
native/tests/xmp_core_contract.rs is earlier uncommitted upstream diagnostic work.
No product changes, commits, pushes, issue updates or merges during closure.
No validation/watcher intentionally left running; remote checks have finished.

Other blockers: #91 awaits upstream #763/#741; #89 awaits core #708. #104 has a
direct core semantic token-budget failure (a + b joins to a newline b: 3 tokens
at limit 2, oversized=false). Prototype is preserved in /tmp/tokens104-prototype;
oracle /tmp/tokens-oracle-env uses tiktoken 0.12.0; /tmp/tokens-core-budget.log
records failure. Do not implement core replacements. #93 broader calculation
system still needs investigation of inaccessible values/events; not completed.

## Closure retention inventory

Cutoff: 2026-10-11T14:39:40.033289+00:00. Inspected only the four explicit session directories
listed below, without following symlinks or scanning shared /tmp/cache roots.
- /tmp/form-validation-mutant: 405 files, 363569108 bytes; mtimes 2018-08-25 19:54:14+00:00 to 2026-10-16 13:51:59.374211+00:00.
- /tmp/tokens104-prototype: 17 files, 448009 bytes; mtimes 2026-10-16 11:33:22.802231+00:00 to 2026-10-16 13:16:29.290731+00:00.
- /tmp/tokens-oracle-env: 1257 files, 23647299 bytes; mtimes 2026-10-16 11:34:05.878840+00:00 to 2026-10-16 11:35:08.194271+00:00.
- /tmp/clipping-rule-mutant: 402 files, 358560029 bytes; mtimes 2018-08-25 19:54:14+00:00 to 2026-10-16 09:47:29.798121+00:00.

Preserved 2081 inventoried files (746224445 bytes): current evidence/prototype/tooling.
Some copied dependency files retain old timestamps, which alone do not authorize
deletion. Symlinks and all referenced evidence preserved. Deleted 0; reclaimed
0 bytes; no uncertain candidate was deleted. Detailed inventory is
/tmp/form-validation-close-inventory.json; no cleanup failures.

cargo-sweep 0.8.0 was installed. Workspace resolved with
`cargo locate-project --workspace --manifest-path native/Cargo.toml --message-format plain`.
`cargo sweep --dry-run --time 5 /home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native`
previewed only native/target and reported nothing to clean.
`cargo sweep --time 5 /home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native`
completed: Cleaned nothing, 0 bytes. Logs:
 /tmp/form-validation-close-sweep-preview.log, /tmp/form-validation-close-sweep.log.
No broad build/cache cleanup. Final diff whitespace check passed; only handoff
and tracking content were changed by closure.

---

# Session handoff — 2026-10-14

Completed #103: MergeWithMetadataAsync exposes all four core MetadataMode variants
with typed source/custom options, defaults and failures. Implementation
`7a9ac2a99a47bbc3910e85a94f511f8363997555` passed all 14 platform CI jobs before
integration into develop:
https://github.com/bzsanti/oxidize-pdf-dotnet/actions/runs/38641793379
Closure changes documentation only; product/test/contract/workflow identity with
the validated SHA is verified. No automatic PR or package publication.

Existing overloads remain source-compatible. Inputs/options are snapshotted and
result bytes owned. Private RAII temporary inputs; original-list source indexes;
Info-only semantics do not imply XMP or structural preservation. Core 5.4.2
Unicode serialization needed a bounded repair of newly generated Info. All source
modes/remerge and independent qpdf checks pass. Broader legacy writer evidence is
recorded on #87; do not claim unrelated APIs are fixed.

Validation: 38 focused .NET cases (16 new), all 232 native tests, formatting/Clippy,
parity/ABI, both Kripteia analyses and a compiled negative control forcing source
index zero (two expected output assertion failures). Full acceptance/review and
limitations: docs/FEATURE_PARITY.md. Evidence /tmp/merge-metadata-*.log,
/tmp/merge-metadata-ci-result.json, /tmp/merge-metadata-mutant and qpdf artifacts.

Next: #102 (complete split options and output naming semantics). Output naming
must not imply authority to write caller-selected files. Continue with the core
5.4.2 contract, existing APIs and structural-policy distinctions. Refresh issue
body before implementation.

Prior #105/#96/#95/#97 complete. Core 5.4.2, managed 0.19.0, native 0.14.0;
test-only PKCS 10.0.13. Active integration branch: develop. Preserve the
no-worktree choice and existing cleanup history.

## Session closure — 2026-10-14

Repository was clean on entry to closure. Active branch `develop`, local HEAD
and cached origin/develop both `808aaef8090af26161500556ec214cb7181c71ec`;
the remote was independently verified at delivery. #103 is closed, #81 checked,
#87 contains the broader writer Unicode evidence. Last verified open count: 16.
No implementation or validation process is intentionally left running. No new
implementation, broad test suite or benchmark was started for closure.

Existing evidence was rechecked: 38/38 focused .NET cases, 232/232 native tests,
Clippy success, and 14/14 CI jobs on implementation `7a9ac2a`. The disposable
mutation's two failures are expected: wrong source metadata, not a baseline
failure. No unresolved #103 acceptance blocker. #87 remains separate work.

Resume with `gh issue view 102`, then inspect the pinned core split options and
existing PdfSplitOptions/output contracts. Preserve existing APIs and naming/file
ownership boundaries. Reproduce #103 focused checks if related sources change:

```bash
cargo test --offline --manifest-path native/Cargo.toml
cargo clippy --offline --manifest-path native/Cargo.toml --all-targets -- -D warnings
dotnet test dotnet/OxidizePdf.NET.Tests/OxidizePdf.NET.Tests.csproj --no-restore --filter 'FullyQualifiedName~MergeMetadataTests|FullyQualifiedName~ExistingDocumentOperationsTests|FullyQualifiedName~ParityContractTests|FullyQualifiedName~FfiAbiConformanceTests'
```

.NET checks require the current platform native library in the runtime directory;
build/copy it after native changes. MSBuild may require sandbox escalation.

Cleanup started 2026-10-14 21:55:01 UTC; cutoff 2026-10-09 21:55:01 UTC. Inventory
was restricted to the explicit project/session-owned `/tmp/merge-metadata-*`
paths, including `/tmp/merge-metadata-mutant`, and the Cargo workspace
`/home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native`. The temporary
inventory contains resolved paths, mtimes, file counts and logical sizes:
`/tmp/merge-metadata-close-inventory.json`. Its 26 inventoried top-level artifacts
contain 417 files, approximately 521,783,372 bytes. All 26 were preserved: all
are recent and/or referenced validation evidence. No eligible old temporary
artifact, symlink deletion, uncertain candidate or cleanup failure was found
within this scope. Earlier increments' evidence and shared locations were not
scanned or removed. Cleanup's own inventory/logs are also retained as new evidence.

Cargo workspace was confirmed with `cargo locate-project --workspace
--manifest-path native/Cargo.toml --message-format plain`. Installed cargo-sweep
version: 0.8.0. Commands:

```bash
cargo sweep --dry-run --time 5 /home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native
cargo sweep --time 5 /home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native
```

Preview was confined to `native/target` and reported nothing to clean; execution
also cleaned nothing. Logs: `/tmp/merge-metadata-close-sweep-dry.log` and
`/tmp/merge-metadata-close-sweep.log`. Total deleted: 0 files/directories; reclaimed:
0 bytes. No tracked content was changed by cleanup. Only this handoff is modified
by session closure; it remains uncommitted for the next session.


## Completed #102 — 2026-10-15

Implementation commit `4191f2a` on `feat/rust-parity-split-options`: PreserveMetadata,
Optimize (explicit core 5.4.2 no-op), OutputPattern and SplitNamedAsync with owned
named byte results. Existing mode APIs retained; inputs snapshotted, errors typed,
private RAII temporary paths and generated Unicode Info repair reused from #103.
No caller-selected file writes. Details/review in docs/FEATURE_PARITY.md.

Local evidence: 123 focused .NET cases, 236 native tests, Clippy/format checks,
Kripteia Rust and C# test-quality/security. Two isolated compiled mutations fail
for the intended name-validation/filesystem-isolation assertions. Logs and mutant
are /tmp/split-options-*. All 14 platform CI jobs pass on implementation `4191f2a`:
https://github.com/bzsanti/oxidize-pdf-dotnet/actions/runs/38708577065
Documentation-only closure preserves the validated product/test/contract/workflow.
Existing earlier handoff modifications preserved. No package or PR publication.

Next: select the next unchecked capability from #81; #102 is complete. The older
"Next #102" instruction above is superseded by this entry.

Delivery: develop and origin/develop are `0b8905e6624d02b80bd6c18c409879dedcb916e6`;
#102 is closed and its checkbox in #81 is checked. Only this handoff remains
uncommitted (including the pre-existing closure notes). No task process remains
intentionally running.


## Completed #86 — 2026-10-15

Selected the first pending high-priority #81 entry. Implementation `7d7a5c0` on
`feat/rust-parity-tagged-preparation` adds PreflightAsync, PlanPreparedAsync and
EditPreparedAsync with explicit recovery/language options and separate preparation
inventories. Existing tagged APIs retain their signatures/schema/errors. New
operations preserve the prefix and enforce core permissions/final validation.

Local: 30 focused .NET cases (14 new), all 239 native tests, Clippy/format checks,
both Kripteia analyses. The isolated mutant skips with_recovered_indexes and fails
both recovery/inventory cases plus the assertion rejecting invalid final bytes.
Artifacts/logs: /tmp/tagged-preparation-*. Review/contracts: docs/FEATURE_PARITY.md
and docs/TAGGED_PDF_EDITING.md. All 14 platform CI jobs passed on `7d7a5c0`:
https://github.com/bzsanti/oxidize-pdf-dotnet/actions/runs/38731361842
Documentation-only closure preserves the validated implementation. No package or
PR publication; pre-existing handoff modifications retained.

After #86 acceptance, next high-priority unchecked item in #81 is #87 (incremental
writer configuration/Info preservation). Refresh its issue body before starting.

Delivery #86: develop and origin/develop are `46f86c6dcf3829e75ff6846ff95b5304d012e92c`.
#86 is closed and checked in #81. No remaining acceptance blocker. Only this
handoff is uncommitted, preserving earlier notes; no task process remains running.


## Completed #87 — 2026-10-15

Implementation `c49dcca520fef3669787d3c3788627e1a3028406` on
`feat/rust-parity-incremental-writer` adds
PdfDocument.SaveIncrementalToBytes(basePdf, options): append/leading-page
replacement, Preserve/Replace Info, all five core WriterConfig fields, typed
failures, SafeHandle lifetime and owned byte-array results. Full-save APIs retain
their existing behavior. The path-only core uses private RAII temporary storage.
Replacement Info repairs all six Unicode fields without touching preserved source
Info; the final generated trailer retains the original ID pair. Detailed contract
and limitations: docs/INCREMENTAL_WRITING.md; review: docs/FEATURE_PARITY.md.

Evidence: 61 focused .NET cases (12 new), 242 native tests, Clippy and formatting,
Kripteia Rust/C# test-quality and security. An isolated compiled mutant forces
Replace and omits Unicode repair; four intended real-FFI assertions fail for
changed Info identity/absence and mojibake. Artifacts: /tmp/incremental-writer-*.
All 14 platform CI jobs pass on implementation c49dcca:
https://github.com/bzsanti/oxidize-pdf-dotnet/actions/runs/38768393315

Documentation-only acceptance commit: 0064eca. Remote develop had meanwhile
received ca51cbb (PR #106), changing only docs/PARITY_SPEC.md. The initial push
was safely rejected; merge 53eac54 retained those remote changes. Product, tests,
parity-contract and workflow are byte-identical to validated c49dcca; only closure
and reconciled parity documentation differ. No forced push or new PR was used.
No package was published.

Delivery: develop and origin/develop are
53eac54837e698cc9db852cee00c448497426a20. #87 is closed and checked in #81.
No remaining acceptance blocker. Only this handoff is uncommitted, preserving
all prior notes. No task process intentionally remains running.

Next unchecked #81 capability is #88 (complete CID Unicode mapping and vertical
font metrics). Refresh its issue body before starting. The earlier characterization
of #87 as high priority was inaccurate: its issue says medium.


## Completed #88 — 2026-10-15

Initial implementation 5d780a03cd25217b24b8b25234727b2d17dba670 on
feat/rust-parity-cid-inspection adds PdfFonts.LookupCollection and InspectAsync,
with typed results/options/errors. Five Adobe collections retain full Unicode
sequences and explicit missing mappings. Inspection distinguishes source character
codes, CIDs, GIDs and Unicode, exposes declared CIDSystemInfo and compact vertical
W2/DW2 tables/queries, and reuses the public core glyph decoder. Existing font APIs
remain unchanged. CidVerticalWidths itself is in a private core module, so the
vertical table adapter uses public parser objects, explicit limits and core-advance
cross-checks. See docs/FONT_INSPECTION.md and docs/FEATURE_PARITY.md.

Local validation: 56 focused .NET cases (32 new), 245 native tests, Clippy/format,
Kripteia Rust/C# quality and security. An isolated compiled mutant uses scalar-only
mapping and removes entry/work guards: six intended failures among ten selected
real-FFI cases, with four controls still passing. Evidence: /tmp/cid-inspection-*.

First CI run 38776084208 failed only lint: Rust 1.99 added
chunks_exact_to_as_chunks, absent in local Rust 1.96. Fix commit
016a17153a7cb68dd8a59d54601c5d3eb4945ab1 uses as_chunks::<3>().0.iter(), compatible
with MSRV 1.88 and unchanged remainder validation. All 245 native tests and 32 CID
cases pass again on the rebuilt library; all-target/all-feature Clippy passes.
The one-line equivalent iteration preserves the earlier mutation/security evidence.
Final CI has 14/14 successful jobs on 016a171:
https://github.com/bzsanti/oxidize-pdf-dotnet/actions/runs/38799415815

Documentation-only acceptance/integration commit:
324235d9d88fcbba84a80a43c8b5eaacb858e2e3. develop and origin/develop both point
there, after fast-forward integration. Product/test/contract/workflow identity with
016a171 was verified. #88 is closed and checked in #81. No automatic PR or package
publication; no remaining acceptance blockers. Only this handoff remains dirty,
including all preserved earlier notes. No task process intentionally remains active.

Next unchecked #81 item: #89, OCR providers, recognition options and searchable-PDF
conversion. Refresh that issue and repository state before starting.

## Completed #90 and OCR blocker #89 — 2026-10-15

#89 acceptance is blocked by open core #708: pinned 5.4.2's provider returns
zero-sized geometry and heuristic confidence; the existing layer also produces
160.02 pt actual selectable width for a 20 pt request. Committed independent
real-FFI/Poppler probe: tools/ocr_geometry_probe.py; expected failing execution in
/tmp/ocr-geometry-89.log. No OCR recognition API implemented or completion claimed.
The core pin is unchanged. See docs/FEATURE_PARITY.md for the finite blocker.

Continued with independent #90. Implementation 39100ed1125e6f1ea11489a5cc37228bf814e70c
on feat/rust-parity-pdfa-validation exposes PdfAValidation.ValidateAsync, eight
levels, all declared finding/warning payloads and typed operation failures.
CollectAllErrors is forwarded but ignored by core 5.4.2; warnings currently have
no producer. Optional Password unlocks the reader without removing the encryption
finding. Core limitations are explicit in docs/PDFA_VALIDATION.md.
35 focused .NET and 248 native tests pass; Clippy/format, mandatory Kripteia and
manual review complete. Isolated level mutation: seven expected failures and one
A1b control pass. Evidence /tmp/pdfa-*, including final CI JSON. All 14 jobs pass
on implementation 39100ed in CI 38808943719:
https://github.com/bzsanti/oxidize-pdf-dotnet/actions/runs/38808943719
Integrated into develop at 73bf34cd88ee0073d550ac781b8336329333ad8c; closure changes
documentation only, with product/test/contract/workflow identity verified. No
package publication or automatic PR. Issue-state updates are recorded below.

User clarified CI policy during this run: CI should run as a consequence of a PR
targeting develop/main, not a push to an auxiliary feature branch. Do not repeat
the feat/rust-parity-* push CI workflow for future increments. User then explicitly
said to let this existing run finish. Cancellation did NOT take effect; the run finished successfully. No workflow
edit was made. Preserve that exception for this run only.

Next independent issue: #91 (XMP parsing/serialization/PDF integration). Refresh
its criteria first. #89 remains open pending core #708 plus recognition/binding
work. Preserve the user's PR-based CI instruction for the next increment; the
current workflow still contains the old feature-push trigger and must not be
used for another auxiliary-branch CI run. Only session notes remain uncommitted.

Remote tracking updated successfully: #90 CLOSED with all acceptance boxes checked,
#81 marks #90 complete, #89 remains OPEN with its upstream blocker and reproducible
FFI evidence. For the next PR-based delivery, avoid a branch name matching the
legacy feat/rust-parity-* push trigger. No implementation/test/CI process remains
intentionally running; the watch returned exit 0. No workflow changes were made.


## Session closure — 2026-10-15

Closure verified local develop and cached origin/develop at
73bf34cd88ee0073d550ac781b8336329333ad8c. Remote integration and issue updates
were confirmed during delivery; closure performs no additional external writes.
Only SESSION_SUMMARY.md was dirty on entry, containing earlier session notes and
this delivery's handoff. All preexisting bytes are preserved; closure appends only.
No staging, commit, branch change, package publication or new implementation.

Existing evidence rechecked: 35/35 focused .NET tests, 248/248 native tests,
Clippy and formatting success; saved CI JSON verifies all 14 jobs successful on
39100ed1125e6f1ea11489a5cc37228bf814e70c. The isolated mutation's seven failures
are expected loss-of-level assertions, not baseline failures. Earlier exploratory
assumptions about dangling actions and locked readers were reconciled and the
final baseline passes. No broad suite or benchmark was rerun for closure. No
session-owned implementation/validation/watch process was found running or is
intentionally left running.

Versions remain core 5.4.2, managed 0.19.0, native 0.14.0. Next independent action:
read #91's current criteria and inspect the pinned XMP API before implementing.
#89 is still incomplete: core #708 must be corrected/adopted, then recognition,
provider options/discovery/packaging and real geometry/rendering acceptance must
be implemented and verified. Preserve current APIs and original input bytes.
Future CI must follow the user's PR-to-develop/main policy; this completed
feature-push run was an explicit one-time exception. No workflow edit was made.

Useful reproduction commands (after related source changes only):

```bash
gh issue view 91 --json title,body,state
cargo test --offline --manifest-path native/Cargo.toml
cargo clippy --offline --manifest-path native/Cargo.toml --all-targets --all-features -- -D warnings
dotnet test dotnet/OxidizePdf.NET.Tests/OxidizePdf.NET.Tests.csproj --no-restore --filter 'FullyQualifiedName~PdfAValidationTests|FullyQualifiedName~ParityContractTests|FullyQualifiedName~FfiAbiConformanceTests|FullyQualifiedName~OcrLayerTests'
python3 tools/ocr_geometry_probe.py dotnet/OxidizePdf.NET/runtimes/linux-x64/native/liboxidize_pdf_ffi.so
```

Rebuild/copy the native runtime before .NET verification if native sources change;
wait for copying to finish. MSBuild may require sandbox escalation. The OCR probe
requires pdftotext and currently exits 1 at width 160.02 versus requested 20 pt;
this expected upstream failure must not be relabelled a passing check.

Cleanup started 2026-10-15T21:35:01.412866+00:00; cutoff 2026-10-10T21:35:01.412866+00:00 (five 24-hour periods).
Read-only inventory: /tmp/pdfa-close-inventory.json; exact paths are enumerated
there. Scope was the 19 explicitly known /tmp/pdfa-* and /tmp/ocr-geometry-89.log
files plus /tmp/pdfa-level-mutant, not all of /tmp or shared caches. Inventory:
20 top-level artifacts, 419 regular files, estimated 358773613 bytes; all preserved.
The mutant's runtime symlink was recorded and not traversed. Recent artifacts and
referenced validation/issue evidence are retained. No eligible stale temporary
file, uncertain candidate or cleanup failure was found in this scope. Prior
increments' evidence and unrelated directories were not scanned or removed.
Cleanup's own inventory/state/log files are recent and retained as evidence.

Cargo workspace was resolved with cargo locate-project to this repository's
native/Cargo.toml. Installed cargo-sweep version 0.8.0. Commands:

```bash
cargo sweep --dry-run --time 5 /home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native
cargo sweep --time 5 /home/santi/repos/BelowZero/oxidizePdf/oxidize-dotnet/native
```

Preview was confined to native/target and reported nothing eligible. Execution
also cleaned nothing. Logs: /tmp/pdfa-close-sweep-dry.log and
/tmp/pdfa-close-sweep.log. Total deleted: 0 files/directories; recovered: 0 bytes.
No required evidence was removed. Final checks confirm no tracked change beyond
this appended handoff and no unexpected untracked files.

## Active #91 investigation — 2026-10-16

Refreshed issue #91 from GitHub. Added native/tests/xmp_core_contract.rs against
pinned 5.4.2: --include-ignored reproduces five acceptance failures (keywords
lost, entities not decoded, malformed XML accepted, namespace alias ignored,
identifier text not escaped); one ordinary Unicode/PDF-A identifier control passes.
Default run: one passed, five explicitly ignored upstream diagnostic probes.
Formatting, focused Clippy with warnings denied and git diff --check pass.
These are core probes, not FFI acceptance or a completed implementation.

Finite requirements/evidence and integration uncertainty are recorded at the top
of docs/FEATURE_PARITY.md. No dependency/product/workflow changes, remote writes,
commit or CI run. Prior handoff bytes preserved. User was asked whether to repair
core first or retain 5.4.2 and continue an independent issue; decision pending.
Next #91 work requires settling core strategy, then full-model document integration,
Info/XMP policy, bounded real-FFI tests, parity/review and PR-based platform CI.

User resolved the strategy: core defects are repaired by the core. Searched all
26 open core issues and XMP bodies; #741 covers identifier RDF/namespace parsing
but not all reproduced defects. Created https://github.com/bzsanti/oxidizePdf/issues/763
with self-contained probes, observed results, acceptance criteria and #741 link.
No core source changes or wrapper-side workaround. Local #91 tracking updated;
the previously pending strategy question is resolved. #91 remains incomplete.

## #99 implemented locally — 2026-10-16

User requested independent binding work after assigning core defects upstream.
Selected #99 custom clipping; #92 was read but not selected because its policy
acceptance needs further core investigation (no reproduced new #92 claim).
Implemented PdfClippingPath/PdfWindingRule/PdfPage.ClipPath plus fixed-layout FFI,
complete pre-mutation validation, SafeHandle lifetime and 65,536-command limit.
Core remains 5.4.2. No changes to existing clipping helpers or CI workflow.

Local evidence: 249 native unit tests and 23 focused managed cases pass; fmt and
all-target/all-feature Clippy pass. Real-FFI Poppler probe verifies holes and q/Q
scope. Isolated managed mutation forcing nonzero gives one intended assertion
failure with three controls passing. Both Kripteia analyses ran for Rust, C# and
Python (with C# parser degradation and readonly telemetry warnings documented).
Review, public contract and finite requirements at top of docs/FEATURE_PARITY.md.
Logs /tmp/clipping-*.log; mutant /tmp/clipping-rule-mutant; proposed PR body
/tmp/clipping-pr-body.md. No production mutation or active validation process.

Platform CI, integration and #99 closure remain pending. #81 explicitly says no
automatic PR; user requires future CI to originate from a PR into develop/main.
Prepare a non-legacy-trigger branch (e.g. feat/custom-clipping), obtain PR creation
approval, run that PR's platform CI, then integrate only after successful checks.
No commit, push, PR, remote issue update or package publication in this increment.
Preserve prior SESSION_SUMMARY changes and #91 diagnostic/tracking work. The #99
product/test/probe/contract files are local working changes, ready for review.

PR creation approved by user. Created feat/custom-clipping at implementation
commit a7e1934f88f0d4ddf578a067b3a53e450c2238b7 and PR #107 targeting develop:
https://github.com/bzsanti/oxidize-pdf-dotnet/pull/107
Only #99's eight files are committed; earlier #91 tracking and native/tests probes
remain local, along with all preexisting handoff notes. Origin/develop matched
73bf34c when fetched before publication. CI run 38891979618 confirms event
pull_request on a7e1934; lint/format passed at the first check. Platform CI is
still running; watch output /tmp/clipping-ci-watch.log. No merge or issue closure.

CI completed successfully: all 14 jobs passed on a7e1934, event pull_request.
Verified /tmp/clipping-ci-result.json against the expected SHA and each job.
PR #107 description now includes CI evidence (gh pr edit failed on deprecated
Projects Classic; REST update succeeded). PR remains OPEN, not merged; #99 remains
open pending integration. No watcher remains active. Local docs/FEATURE_PARITY.md
records acceptance alongside the preserved #91 notes; SESSION_SUMMARY.md and
native/tests/xmp_core_contract.rs remain uncommitted. No product changes after CI.

## 2026-10-16 — #107 merged, #94 locally ready

PR #107 merged into develop as d47a087; #99 closed and #81 checked.
Current branch feat/form-validation implements #94. 45 focused managed tests,
251 native units and Clippy pass; required QR/security and mutation completed.
See docs/FEATURE_PARITY.md for full contract/evidence. Platform PR CI is pending;
#94 stays open. #104 prototype archived /tmp/tokens104-prototype after direct core
budget failure (a + b => a\nb costs 3 at max2, oversized=false). No core fix applied.
Earlier XMP probe and handoff remain local and separate.

## #94 PR autorizado y abierto

Rama feat/form-validation publicada, commit 54d7443. PR #108 contra develop:
https://github.com/bzsanti/oxidize-pdf-dotnet/pull/108
CI iniciada: https://github.com/bzsanti/oxidize-pdf-dotnet/actions/runs/38915307140
Primera consulta: builds/lint/security en curso, macOS en cola; sin resultado final.
No fusionado; #94 continúa abierta hasta CI e integración.
