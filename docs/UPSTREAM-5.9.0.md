# Core 5.9.0 in bridge 0.25.0

The next .NET source pins `oxidize-pdf =5.9.0`, updating the published 0.24.0 baseline (core 5.7.0). Managed API and supported native targets are preserved. This release additionally exposes bounded JBIG2 decoding through the managed API (#137): `PdfJbig2DecodeOptions` with the seven core budgets plus the bridge managed-result budget, typed `PdfJbig2Exception` with `PdfJbig2ErrorKind`/`PdfJbig2LimitKind`, and owned `PdfJbig2Document` pages.

Core 5.8.0/5.9.0 bring the legible OCR content layer (core #902/#909), semantic chunking corrections (core #897), `rsa 0.10` (core #905/RUSTSEC-2023-0071), the experimental off-by-default recipient encryption (core #642 — not exposed in this bridge), `/R 3` key derivation from `/Length` (core #900), `/Rotate 180` positioned reading order (core #910), and the additive run-geometry and annotation-occurrence APIs (core #911/#912 — not exposed in this bridge yet). The `with_parse_scope` equivalence recorded in `docs/PARITY_SPEC.md` remains vacuously true until a core parser-scope surface is observable from the bridge.

This source update is not a published NuGet package. Core 5.9.0 does not imply full .NET API parity. Local and CI validation of the 0.25.0 candidate must complete before publication.
