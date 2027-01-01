# Module Architecture Conventions

This document specifies the architectural conventions for capability modules in `Clickra.Core/Modules/`.

> [!IMPORTANT]
> The authoritative engineering standard for capability module standardization, polymorphic self-declaration contracts, and automated Roslyn architecture guards for `v3.19.0+` is documented in [module_architecture_unification_manifesto.md](../architecture/spec/module_architecture_unification_manifesto.md).

## 1. Two-Tier Domain Organization

In accordance with [module_architecture_unification_manifesto.md](../architecture/spec/module_architecture_unification_manifesto.md), Clickra capability modules are structured under five primary domain directories in `src/Clickra.Core/Modules/<Domain>/<Capability>/`:
- `Doc/`: Word, Excel, Ppt, MarkdownPdf, MarkdownWord, WordMarkdown, ChineseText, and Shared (Office/Markdown helpers)
- `File/`: BatchRename, Classification
- `Img/`: Compression, Crop, FormatConvert, Merge, Stitch, ToPdf, Turn, and Shared
- `Pdf/`: Compression, Decrypt, Merge, Print, Rotate, Split, ToImage, ToMarkdown, ToPptx, Translation, and Shared (layout helpers that translation and Markdown both use)
- `Sys/`: HistoryTasks, Settings, Updates

```text
src/Clickra.Core/Modules/<Domain>/<Capability>/
  Application/       # (Mandatory for conversion modules) Use cases, options, request models, queries
  Processing/        # (Mandatory for conversion modules) Processors, conversion algorithms
  Presentation/      # (Optional) Only if module owns capability-specific UI presentation state
  Infrastructure/    # (Optional) Only if module encapsulates external engines or external processes
  <Domain>/          # (Optional) Domain-specific pipelines, models, or rules
```

## 2. Directory & Role Invariants

### 2.1 Application Layer (`Application/`)
- Every conversion capability module must have an `Application/` directory.
- All use case classes must inherit from `ConversionUseCaseBase` (or `SingleOutputConversionUseCaseBase` / `OfficeToPdfUseCaseBase`).
- All caller-facing option records (`*Options`), settings DTOs, request records (`*Request`), and query facades (`*Query`) must reside in `Application/`. They must not reside in `Processing/` or `Infrastructure/`.
- Use cases must accept caller-supplied options via `request.Options` and only fall back to `SettingsController` when no options are provided.

### 2.2 Processing Layer (`Processing/`)
- Every conversion capability module must provide a processing layer named `Processing/`. The historical `Execution/` directory is strictly prohibited across all modules.
- All conversion processor classes must inherit from `SingleFileProcessorBase` or `MultiFileProcessorBase`.
- Subdirectories under `Processing/` are organized freely by the module's processing needs.
- Processors must not access `ClickraStorage` directly, nor access presentation or UI types.

### 2.3 Presentation Layer (`Presentation/`)
- A module creates a `Presentation/` subdirectory **only** when it owns typed UI presentation controllers or state models (e.g. `PdfSplit`, `HistoryTasks`, `Settings`).
- Presentation surfaces must consume `Application/` contracts and must never depend directly on `Processing/`, `Infrastructure/`, or raw rendering internals (`PdfPageThumbnailRenderer`).

### 2.4 Infrastructure Layer (`Infrastructure/`)
- A module creates an `Infrastructure/` subdirectory **only** when it encapsulates external binaries, external process runners, or third-party engine installers (e.g. `Doc/Shared/Infrastructure` LibreOffice installer and helpers).
- Infrastructure types must not be exposed directly to `Presentation/`. An `Application/` DTO or controller must mediate access.

## 3. Automated Guard Verification

The conventions above are guarded by automated architecture boundary tests in `TestSuite.ArchitectureBoundaries.cs`:
- Module-first capability axis test
- Use case base inheritance and application placement test
- Processor base inheritance and processing/execution placement test
- Module options placement in `Application/`
- Presentation prohibition of module `Processing/` and `Infrastructure/` references
- Polymorphic self-declaration contract adherence (planned for v3.19.0; see module architecture unification manifesto)

## 4. New Command Wiring Checklist

For end-to-end integration across Core, CLI, Native Adapter, Shell Menu, and MSIX packaging assets, refer to [new_command_checklist.md](new_command_checklist.md).
