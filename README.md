# OxidizePdf.NET

[Documentation](https://oxidizepdf-net.docs7.io) · [Context7](https://context7.com/llmstxt/oxidizepdf-net_docs7_io_llms_txt) · [Documentation publishing and indexing](docs/CONTEXT7.md)

> Source for 0.24.0 pins Rust core **5.7.0**. Current validation and remaining capabilities: [feature parity](docs/FEATURE_PARITY.md).

[![NuGet](https://img.shields.io/nuget/v/OxidizePdf.NET.svg)](https://www.nuget.org/packages/OxidizePdf.NET/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0%2B-purple)](https://dotnet.microsoft.com/)

**The PDF ingestion layer for .NET RAG/LLM pipelines.** Turn PDFs into token-aware, structure-aware, citation-ready chunks in one call — built on the native [oxidize-pdf](https://github.com/bzsanti/oxidizePdf) Rust engine. MIT-licensed, so it drops into commercial and closed-source products.

## Features

- 🧠 **RAG-first** - Token-aware, structure-aware chunking (7 profiles) + element-aware semantic splitting, ready for vector-store ingestion
- 🔗 **Ecosystem-ready** - Drops into Semantic Kernel / Kernel Memory and Microsoft.Extensions.AI pipelines
- 🔍 **Citation-grade** - Every chunk carries 1-based page numbers, heading context, token estimates, and bounding boxes
- 🚀 **Native speed** - Rust engine, 3,000-4,000 pages/second
- ⚖️ **MIT-licensed** - No AGPL/commercial-license friction
- 🛡️ **Memory Safe** - Zero-copy FFI with automatic resource management
- 📦 **Zero Dependencies** - Self-contained native binaries in NuGet package
- 🌍 **Cross-Platform** - Linux, Windows, macOS — x64 & ARM64, including musl/Alpine
- 🛠️ **Full PDF toolkit** - Also creates and manipulates PDFs (text, graphics, merge, split, rotate, page extraction)

## New in 0.21.0: exact token counting

`PdfTokenCounter.Count(text, TokenCounterKind.Cl100kBase)` reports ordinary-text
cl100k_base tokens. `SemanticChunkConfig.TokenCounter` and
`HybridChunkConfig.TokenCounter` select the same counter for chunk budgets.
Defaults remain `WordProxy`; exact counts exclude chat/model framing overhead.
Normal packages include the tokenizer. Custom native builds can omit it and
report availability through `PdfTokenCounter.IsAvailable`; exact requests then
throw `NotSupportedException` instead of falling back.

See [compatibility and limits](docs/UPSTREAM-5.5.6.md).

## New in 0.20.2 — core 5.5.5

This patch updates the core dependency with text extraction, encrypted object stream and signature verification
fixes while preserving the managed API. See the [release notes](RELEASE-NOTES-v0.20.2.md)
for validation and remaining limits.

The APIs introduced in 0.20.0 include typed XMP metadata, form calculations,
lazy/streaming readers and batch jobs. The current source also enables selected/all-page
rotation through the existing batch API. Batch timeouts do not interrupt work or
roll back files; Compress and nonzero worker memory caps remain explicitly
unsupported by this binding. Stream readers are disposable and leave inputs open
by default. The complete NuGet package is validated in CI on .NET 8/9/10. See the
[acceptance ledger](docs/FEATURE_PARITY.md) and [changelog](CHANGELOG.md).

## Feature guides

- [Existing-document operations](docs/EXISTING_DOCUMENT_OPERATIONS.md)
- [Incremental signing](docs/INCREMENTAL_SIGNING.md)
- [Semantic comparison](docs/SEMANTIC_COMPARISON.md)
- [Tagged-PDF editing](docs/TAGGED_PDF_EDITING.md)
- [Incremental OCR](docs/INCREMENTAL_OCR.md)
- [Redaction](docs/REDACTION.md)
- [Rust parity audit and tracked gaps](docs/FEATURE_PARITY.md)

## Installation

```bash
dotnet add package OxidizePdf.NET
```

## Quick Start

### RAG Chunking (start here)

`OxidizePdf.NET` turns a PDF into token-aware, structure-aware chunks ready
for vector-store ingestion in one call:

```csharp
using OxidizePdf.NET;
using OxidizePdf.NET.Pipeline;

var extractor = new PdfExtractor();
byte[] pdfBytes = File.ReadAllBytes("document.pdf");

var chunks = await extractor.RagChunksAsync(pdfBytes, ExtractionProfile.Rag);
foreach (var c in chunks)
{
    // c.FullText  — text + heading context (use this for embeddings)
    // c.Text      — the chunk's own text
    // c.PageNumbers — 1-based source pages (cite results)
    // c.TokenEstimate — plan batch sizes / model windows
    // c.HeadingContext — section heading the chunk belongs to (or null)
}
```

Seven profiles: `Standard`, `Academic`, `Form`, `Government`, `Dense`,
`Presentation`, `Rag`. For fine-grained control pass an explicit
`PartitionConfig` (reading order, header/footer zones, table confidence)
and/or `HybridChunkConfig` (max tokens, overlap, merge policy):

```csharp
var partition = new PartitionConfig()
    .WithReadingOrder(ReadingOrderStrategy.XyCut(20.0))   // multi-column
    .WithMinTableConfidence(0.7);
var hybrid = new HybridChunkConfig().WithMaxTokens(256).WithOverlap(32);
var chunks = await extractor.RagChunksAsync(pdfBytes, partition, hybrid);
```

Element-aware semantic chunks (titles/tables kept whole):

```csharp
var semantic = await extractor.SemanticChunksAsync(
    pdfBytes,
    new SemanticChunkConfig(maxTokens: 512));
```

Markdown export with explicit options (RAG-012):

```csharp
using OxidizePdf.NET.Ai;
var md = await extractor.ToMarkdownAsync(
    pdfBytes,
    new MarkdownOptions { IncludeMetadata = true, IncludePageNumbers = true });
```

### Plain Text Extraction

When you just need the raw text (no chunking):

```csharp
using OxidizePdf.NET;

using var extractor = new PdfExtractor();
byte[] pdfBytes = File.ReadAllBytes("document.pdf");

string text = await extractor.ExtractTextAsync(pdfBytes);
Console.WriteLine(text);
```

Standalone text chunker (no PDF — for non-PDF sources):

```csharp
using OxidizePdf.NET.Ai;
var chunker = new DocumentChunker(chunkSize: 512, overlap: 50);
var pieces = chunker.ChunkText(rawText);
var tokens = DocumentChunker.EstimateTokens(rawText);
```

End-to-end vector-store ingestion with KernelMemory:

```csharp
using OxidizePdf.NET;
using OxidizePdf.NET.Pipeline;
using Microsoft.KernelMemory;

var extractor = new PdfExtractor();
var memory = new KernelMemoryBuilder().Build();

var chunks = await extractor.RagChunksAsync(pdfBytes, ExtractionProfile.Rag);

foreach (var c in chunks)
{
    await memory.ImportTextAsync(
        text: c.FullText,
        documentId: $"doc_p{c.PageNumbers[0]}_c{c.ChunkIndex}",
        tags: new Dictionary<string, object>
        {
            ["source"] = "SharePoint/Documents/report.pdf",
            ["pages"] = string.Join(",", c.PageNumbers),
            ["heading"] = c.HeadingContext ?? string.Empty,
            ["tokens"] = c.TokenEstimate,
        });
}
```

> **Legacy character-based chunking** (`ChunkOptions` + `ExtractChunksAsync`) is
> marked `[Obsolete]` since 0.9.0-rag.1 and will be removed one minor release
> later. Prefer the token-aware overloads above.

### SharePoint Crawler Example

```csharp
using OxidizePdf.NET;
using Microsoft.Graph;

var extractor = new PdfExtractor();
var graphClient = new GraphServiceClient(...);

// Crawl SharePoint document library
var driveItems = await graphClient.Sites["root"]
    .Drives["Documents"]
    .Root
    .Children
    .Request()
    .Filter("endsWith(name,'.pdf')")
    .GetAsync();

foreach (var item in driveItems)
{
    var stream = await graphClient.Sites["root"]
        .Drives["Documents"]
        .Items[item.Id]
        .Content
        .Request()
        .GetAsync();

    using var ms = new MemoryStream();
    await stream.CopyToAsync(ms);

    var chunks = await extractor.ExtractChunksAsync(ms.ToArray());

    // Process chunks for embeddings...
}
```

## Performance

Based on oxidize-pdf v1.6.4 benchmarks:

- **Text Extraction**: 3,000-4,000 pages/second
- **Chunking**: 0.62ms for 100 pages
- **Memory Overhead**: <1MB per document
- **PDF Parsing**: 98.8% success rate on 759 real-world PDFs

## Supported Platforms

| Platform | Runtime Identifier | Status |
|----------|-------------------|--------|
| Linux x64 (glibc) | `linux-x64` | ✅ Supported |
| Linux x64 (musl / Alpine) | `linux-musl-x64` | ✅ Supported |
| Linux ARM64 (glibc) | `linux-arm64` | ✅ Supported |
| Linux ARM64 (musl / Alpine) | `linux-musl-arm64` | ✅ Supported |
| Windows x64 | `win-x64` | ✅ Supported |
| Windows ARM64 | `win-arm64` | ✅ Supported |
| macOS x64 | `osx-x64` | ✅ Supported |
| macOS ARM64 (Apple Silicon) | `osx-arm64` | ✅ Supported |

Native binaries are automatically included in the NuGet package.

## Architecture

- **native/** - Rust FFI layer (cdylib)
- **dotnet/** - C# wrapper with P/Invoke
- **examples/** - Integration examples (KernelMemory, BasicUsage)

See [ARCHITECTURE.md](ARCHITECTURE.md) for detailed design decisions.

## API Reference

### PdfExtractor

```csharp
public class PdfExtractor : IDisposable
{
    // Extract plain text from PDF
    public Task<string> ExtractTextAsync(byte[] pdfBytes);

    // Extract text chunks optimized for RAG/LLM
    public Task<DocumentChunks> ExtractChunksAsync(
        byte[] pdfBytes,
        ChunkOptions options = null
    );

    // Extract metadata (page count, title, author)
    public Task<PdfMetadata> ExtractMetadataAsync(byte[] pdfBytes);
}
```

### ChunkOptions

```csharp
public class ChunkOptions
{
    public int MaxChunkSize { get; set; } = 512;          // Max tokens per chunk
    public int Overlap { get; set; } = 50;                // Overlap between chunks
    public bool PreserveSentenceBoundaries { get; set; } = true;
    public bool IncludeMetadata { get; set; } = true;
}
```

### DocumentChunk

```csharp
public class DocumentChunk
{
    public int Index { get; set; }             // Chunk index in document
    public int PageNumber { get; set; }        // Source page number
    public string Text { get; set; }           // Chunk text content
    public double Confidence { get; set; }     // Extraction confidence (0.0-1.0)
    public BoundingBox BoundingBox { get; set; } // Optional spatial info
}
```

## Requirements

- **.NET 8.0+** (tested on .NET 8, 9)
- **Native Runtime**: Automatically included in NuGet package

> **Note**: .NET 6 support was dropped in v0.2.0 as it reached end-of-support in November 2024. Use v0.1.0 if you still require .NET 6 compatibility.

## Building from Source

```bash
# Clone repository
git clone https://github.com/bzsanti/oxidize-pdf-dotnet.git
cd oxidize-pdf-dotnet

# Build native library
cd native
cargo build --release

# Build .NET wrapper
cd ../dotnet
dotnet build

# Run tests
dotnet test
```

## Examples

See [examples/](examples/) directory:
- **BasicUsage/** - Simple text extraction
- **KernelMemory/** - Full SharePoint crawler with RAG pipeline

## License

This project is licensed under the MIT License - see [LICENSE](LICENSE) file.

## Contributing

Contributions are welcome! Please read [CONTRIBUTING.md](CONTRIBUTING.md) for guidelines.

## Acknowledgments

Built on top of [oxidize-pdf](https://github.com/bzsanti/oxidizePdf) by Santiago Fernández Muñoz.
