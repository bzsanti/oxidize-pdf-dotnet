# Core 5.7.0 in bridge 0.24.0

.NET 0.24.0 pins `oxidize-pdf =5.7.0`, updating the published 0.23.0 baseline (core 5.6.1). Managed API and supported native targets are preserved. The OCR plan continues to report two added streams per changed page.

Core 5.7.0 does not imply full .NET API parity. The release workflow builds the tagged commit before publishing to NuGet.

The core transitively includes `curve25519-dalek` 4.1.3 through `oxidize-webpki`. RustSec RUSTSEC-2026-0620 affects that version only when compiled with Rust nightly and the AVX-512 backend; release and CI binaries use stable Rust. The CI audit ignores only this advisory and continues to fail on other vulnerabilities. Reassess the exception when the core updates this dependency or the build toolchain changes.
