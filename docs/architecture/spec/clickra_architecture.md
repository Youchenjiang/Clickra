# Clickra Architecture



## 1. Purpose



This document describes Clickra's current as-built architecture across the five active projects (`Clickra.Core`, `Clickra.Desktop`, `Clickra.CLI`, `ClickraLauncher`, and `ClickraShell`) after the v4.0.2.0 removal of legacy UI surfaces.



It is the **canonical current-state architecture map** for the product. The major architecture goals are now implemented and guarded:



- application workflows have authoritative owners;

- processors are isolated from mutable presentation/storage state;

- persistence has focused storage owners;

- Convert, History, Settings, and Compact Progress have shared Presentation/Application owners consumed by `Clickra.Desktop` and headless `Clickra.CLI`;

- UI surfaces no longer own application orchestration, storage policy, processor policy, or settings schema.



Related design records:



- [`application_ui_architecture_consolidation_plan.md`](../../development/archive/application_ui_architecture_consolidation_plan.md) — completed product/application/UI consolidation plan and rationale;

- [`storage_processor_architecture_cleanup_plan.md`](../../development/archive/storage_processor_architecture_cleanup_plan.md) — completed storage, processor-state, namespace, and shared-Core cleanup track.



### Canonical as-built architecture



This is both the current implementation map and the dependency contract the repository must preserve. The primary organization axis is capability/module ownership; technical roles are local to each capability rather than global repository layers. For interactive layer-by-layer dependency exploration and full file-level graphs, see the [Architecture Overview](../diagrams/overview.html) and [L4 Module Internal Map](../diagrams/l4_modules_internal.html).



```mermaid

flowchart TB

    User["User / Windows"]



    subgraph Hosts["Product hosts / OS adapters"]

        Launcher["ClickraLauncher\npackage activation + Native fallback"]

        Shell["ClickraShell\nWindows shell adapter"]

        Desktop["Clickra.Desktop\nAvalonia 12 NativeAOT GUI + compact window"]

        Cli["Clickra.CLI\nCross-platform headless CLI"]

    end



    subgraph Shared["Intentional shared Core boundaries"]

        SharedPresentation["Presentation\nConvert / History / Settings"]

        SharedApplication["Application\nconversion contracts, lifecycle, gateways"]

        SharedProcessors["Processors\ngeneric execution / file helpers"]

    end



    subgraph Pdf["Modules/PdfTranslation"]

        PdfApplication["Application\nTranslatePdfUseCase"]

        PdfExecution["Execution\nPdfTranslateProcessor"]

        PdfModel["Model"]

        PdfPipeline["Pipeline\nanalysis / layout / rendering / text processing"]

        PdfProviders["Translation\nprovider engines + fallback policy"]

        PdfApplication --> PdfExecution

        PdfExecution --> PdfPipeline

        PdfPipeline --> PdfModel

        PdfPipeline --> PdfProviders

    end



    subgraph PdfCompression["Modules/PdfCompression"]

        PdfCompressionApplication["Application\nCompressPdfUseCase"]

        PdfCompressionProcessing["Processing\noptions / engine / optimizer / processor"]

        PdfCompressionApplication --> PdfCompressionProcessing

    end



    subgraph PdfDecrypt["Modules/PdfDecrypt"]

        PdfDecryptApplication["Application\nDecryptPdfUseCase"]

        PdfDecryptProcessing["Processing\nPdfDecryptProcessor"]

        PdfDecryptApplication --> PdfDecryptProcessing

    end



    subgraph PdfMerge["Modules/PdfMerge"]

        PdfMergeApplication["Application\nMergePdfUseCase"]

        PdfMergeProcessing["Processing\nPdfMergeProcessor"]

        PdfMergeApplication --> PdfMergeProcessing

    end



    subgraph PdfSplit["Modules/PdfSplit"]

        PdfSplitPresentation["Presentation\nVisualSplitModel"]

        PdfSplitApplication["Application\nSplitPdfUseCase / PdfPageCountQuery"]

        PdfSplitProcessing["Processing\nPdfSplitProcessor"]

        PdfSplitPresentation --> PdfSplitProcessing

        PdfSplitApplication --> PdfSplitProcessing

    end



    subgraph PdfToImageModule["Modules/PdfToImage"]

        PdfToImageApplication["Application\nPdfToImageUseCase / PdfToImageOptions"]

        PdfToImageProcessing["Processing\nPdfToImageProcessor"]

        PdfToImageApplication --> PdfToImageProcessing

    end



    subgraph PdfToMarkdownModule["Modules/Pdf/ToMarkdown"]

        PdfToMarkdownApplication["Application\nPdfToMarkdownUseCase"]

        PdfToMarkdownProcessing["Processing\nReading / Lines / Regions / Formulas / Text / Pictures"]

        PdfToMarkdownApplication --> PdfToMarkdownProcessing

    end



    subgraph PdfToPptxModule["Modules/Pdf/ToPptx"]

        PdfToPptxApplication["Application\nPdfToPptxUseCase / PdfToPptxOptions"]

        PdfToPptxProcessing["Processing\nReading / Geometry / Text / Slides / Scan"]

        PdfToPptxInfrastructure["Infrastructure\nONNX Runtime / recognition models"]

        PdfToPptxApplication --> PdfToPptxProcessing

        PdfToPptxProcessing --> PdfToPptxInfrastructure

    end



    subgraph ImageModule["Modules/Image"]

        ImageApplication["Application\nformat / compression / stitch / merge / img2pdf"]

        ImageProcessing["Processing\nWIC / format conversion / compression / stitching / PDF"]

        ImageApplication --> ImageProcessing

    end



    subgraph OfficeModule["Modules/Office"]

        OfficeApplication["Application\nWord / Excel / PowerPoint to PDF"]

        OfficeProcessing["Processing\nOffice options + per-app processors"]

        OfficeInfrastructure["Infrastructure\nMicrosoft automation / LibreOffice runtime + installer"]

        OfficeApplication --> OfficeProcessing

        OfficeProcessing --> OfficeInfrastructure

    end



    subgraph ChineseTextModule["Modules/Doc/ChineseText"]

        ChineseTextApplication["Application\nChineseConversionUseCase / ChineseConversionOptions"]

        ChineseTextProcessing["Processing\nWord documents / text files / encodings"]

        ChineseTextInfrastructure["Infrastructure\nBig5 and GB18030 decoding"]

        ChineseTextApplication --> ChineseTextProcessing

        ChineseTextProcessing --> ChineseTextInfrastructure

        ChineseTextProcessing --> OfficeInfrastructure

    end



    subgraph Settings["Modules/Settings"]

        SettingsPresentation["Presentation\nSettingsPresentationController + descriptors"]

        SettingsApplication["Application\nSettingsController / StoragePathController /\nLibreOfficeSettingsController"]

        SettingsModel["Model\nNumericSettingRange"]

        SettingsPresentation --> SettingsApplication

        SettingsApplication --> SettingsModel

    end



    subgraph HistoryTasks["Modules/HistoryTasks"]

        HistoryPresentation["Presentation\nHistoryPresentationController / HistoryFeed"]

        HistoryApplication["Application\nHistoryController / HistoryQueryController /\nParkedTaskController / ITaskLifecycleRepository"]

        HistoryPresentation --> HistoryApplication

    end



    subgraph Markdown["Modules/Markdown"]

        MarkdownApplication["Application\nMarkdownToPdfUseCase / MarkdownToWordUseCase"]

        MarkdownProcessing["Processing\nrender profiles / templates / PDF + DOCX backends"]

        MarkdownApplication --> MarkdownProcessing

    end



    subgraph WordMarkdownModule["Modules/Doc/WordMarkdown"]

        WordMarkdownApplication["Application\nWordToMarkdownUseCase"]

        WordMarkdownProcessing["Processing\nWord reader / Markdown writer"]

        WordMarkdownApplication --> WordMarkdownProcessing

        WordMarkdownProcessing --> MarkdownProcessing

        WordMarkdownProcessing --> OfficeInfrastructure

    end



    subgraph SharedTechnical["Shared technical / platform boundaries"]

        Fonts["Fonts"]

        Diagnostics["Diagnostics"]

        Localization["Localization"]

    end



    subgraph Storage["Storage persistence SCC"]

        Compat["ClickraStorage\ncompatibility facade"]

        PersistenceOwners["Settings / History / Task records /\nParked transitions / Retention"]

        Runtime["StorageRuntime"]

        Compat --> PersistenceOwners

        PersistenceOwners --> Runtime

    end



    subgraph Files["Physical persistence"]

        SettingsFile["settings.conf"]

        HistoryFile["history.log"]

        TaskFiles["task-*.tmp"]

    end



    User --> Launcher

    User --> Shell

    Launcher -. "CLI fallback" .-> Cli

    Launcher --> Desktop

    Shell -->|"command/arguments only"| Native



    Desktop --> SharedPresentation

    Cli --> SharedApplication

    Desktop --> SettingsPresentation


    Desktop --> HistoryPresentation


    Desktop --> PdfSplitPresentation


    Native -->|"headless CLI only"| SharedApplication



    SharedPresentation --> SharedApplication

    SharedApplication --> SharedProcessors

    SharedApplication --> PdfApplication

    SharedApplication --> PdfCompressionApplication

    SharedApplication --> PdfDecryptApplication

    SharedApplication --> PdfMergeApplication

    SharedApplication --> PdfSplitApplication

    SharedApplication --> ImageApplication

    SharedApplication --> OfficeApplication

    SharedApplication --> MarkdownApplication

    SharedApplication --> SettingsApplication

    SharedApplication -->|"task lifecycle via ITaskLifecycleRepository"| HistoryApplication

    SharedProcessors --> SharedTechnical

    PdfPipeline --> SharedTechnical

    PdfCompressionProcessing --> SharedTechnical

    MarkdownProcessing --> SharedTechnical

    SettingsApplication --> Storage

    SettingsApplication --> OfficeInfrastructure

    HistoryApplication --> Storage

    Storage -.->|"implements"| HistoryApplication



    Storage --> SettingsFile

    Storage --> HistoryFile

    Storage --> TaskFiles

```



The repository is therefore **module-first, not globally layer-first**. Dependency roles still

matter, but they are local to the owning capability. For example, Settings has

`Presentation -> Application -> Storage/Infrastructure`, while PDF Translation has

`Application -> Execution -> Pipeline/Translation`. Headless CLI may enter an Application boundary

directly because it is an adapter rather than a screen renderer.



Global invariants are smaller and stronger:



1. product hosts stay at the edge;

2. a capability owns its private workflow/model/technical code;

3. module-to-module dependencies are intentional rather than accidental shared-bucket coupling;

4. persistence and external/platform integration stay behind narrow owners;

5. multiple UI renderers of the same product screen share one Presentation state/model;

6. each conversion use case retains one authoritative Application workflow.



---



## 2. Architecture in one sentence



> **Clickra is a feature-oriented modular monolith: thin hosts call capability modules; each capability owns its workflow, model, presentation, and technical roles as needed; shared persistence and platform boundaries stay narrow and explicit.**



Layering remains useful **inside** a capability, but it is no longer the primary repository

organization:



```mermaid

flowchart LR

    Hosts["Hosts / adapters"]

    subgraph Capability["Capability module"]

        Presentation["Presentation (when needed)"]

        Application["Application workflow"]

        Model["Capability model"]

        Technical["Execution / Pipeline / Ports"]

        Presentation --> Application

        Application --> Technical

        Technical --> Model

    end

    Shared["Explicit shared boundaries\nStorage / Infrastructure / Kernel"]



    Hosts --> Presentation

    Hosts -->|"headless adapter"| Application

    Application --> Shared

    Technical --> Shared

```



Capabilities do not need identical internal folders. Empty symmetry is explicitly avoided. Shared

code is extracted only when it is genuinely capability-neutral rather than merely reused by two

call sites.



---

## 3. Product and executable boundaries



Clickra is not one executable. It has several product entry points with intentionally different responsibilities.



```mermaid

flowchart LR

    User["User / Windows"]



    Launcher["ClickraLauncher\nNativeAOT entry router"]

    Desktop["Clickra.Desktop\nAvalonia 12 NativeAOT GUI"]

    Cli["Clickra.CLI\nCross-platform headless CLI\nNativeAOT"]

    Shell["ClickraShell\nWindows 11 shell extension\nNativeAOT COM"]

    Core["Clickra.Core\nshared product/application/technical core"]

    Shared["Shared command metadata"]



    User --> Launcher

    User --> Shell

    Launcher --> Desktop

    Launcher -. "CLI fallback" .-> Cli

    Desktop --> Core

    Cli --> Core

    Shell --> Shared

    Core --> Shared



    Shell -. "no ProjectReference" .-> Core

```



### Project responsibilities



| Project | Responsibility | Important boundary |

| --- | --- | --- |

| `ClickraLauncher` | Zero/low-dependency packaged entry router that launches `Clickra.Desktop.exe` and falls back to headless CLI when absent | Does not become a product workflow owner |

| `Clickra.Desktop` | Avalonia 12 NativeAOT desktop GUI (`MainWindow`, `CompactProgressWindow`, quiet mode) | References `Clickra.Core`; must not own a second conversion workflow |

| `Clickra.CLI` | Cross-platform headless console CLI and .NET Global Tool | References `Clickra.Core`; must not bypass application owners |

| `ClickraShell` | Thin Windows 11 modern-menu COM shell extension | Intentionally does **not** reference full `Clickra.Core`; preserve NativeAOT boundary |

| `Clickra.Core` | Product/application workflows, processors, persistence boundaries, translation services, shared presentation infrastructure | Must remain UI-technology independent at the application-contract level |



---



## 4. `Clickra.Core` modules and bounded contexts



The Core assembly is shared for deployment and NativeAOT reasons, but repository ownership is capability-first. New feature-private product code belongs under `Modules/<Capability>/...`; technical roles are secondary inside the owning capability. The remaining top-level `Application`, `Presentation`, `Processors`, and `Storage` directories are intentional shared-kernel, cross-capability presentation, generic execution, or persistence boundaries rather than product-feature ownership axes.



```mermaid

flowchart TB

    subgraph Core["Clickra.Core"]

        SharedApp["Shared Application\nconversion contracts, registry, lifecycle"]

        Modules["Modules/*\nfeature-owned capabilities + local technical roles"]

        Proc["Shared Processors\ngeneric execution / file helpers"]

        Store["Storage\nsingle persistence cluster + compatibility facade"]

        Pres["Presentation\ncross-capability / Native presentation helpers"]

        Diag["Diagnostics"]

        Fonts["Fonts"]

        Loc["Localization\ncentralized catalog ownership"]

    end



    Pres --> SharedApp

    Pres --> Modules

    SharedApp --> Modules

    SharedApp --> Proc

    SharedApp --> Store

    Modules --> Store

    Modules --> Proc

    Modules --> Loc

    Modules --> Diag

    Modules --> Fonts

    Proc --> Loc

    Proc --> Diag

    Proc --> Fonts

```



### Meaning of the major boundaries



#### Shared Application kernel



`Clickra.Core.Application` is the shared workflow kernel after feature-private use cases have moved under their modules. Important shared owners include:



- conversion contracts and the use-case registry;

- `ConversionRequest`, `ConversionPlan`, and `ConversionResult`;

- `ConversionTaskLifecycle` for application-level task creation/completion/parking orchestration;



The PDF translation use case has migrated to `Modules.PdfTranslation.Application.TranslatePdfUseCase`; PDF compression has migrated to `Modules/PdfCompression`; PDF decryption has migrated to `Modules/PdfDecrypt`; PDF merging has migrated to `Modules/PdfMerge`; PDF splitting has migrated to `Modules/PdfSplit`; image conversion has migrated to `Modules/Image`; Office conversion has migrated to `Modules/Office`; Markdown document conversion has migrated to `Modules.Markdown`; settings gateways have migrated to `Modules.Settings.Application`; history/parked-task query and action gateways have migrated to `Modules.HistoryTasks.Application`. These continue to consume shared contracts where appropriate. UI surfaces still ask these owners to perform product operations instead of coordinating persistence or processor behavior themselves.



#### PDF Translation module



`Modules/PdfTranslation` is the first migrated vertical capability:



- `Application/` — authoritative `TranslatePdfUseCase`;

- `Execution/` — `PdfTranslateProcessor`, adapting the shared processor execution contract;

- `Model/` — PDF paragraph, annotation, rendering, and diagnostics models that were previously misleadingly placed in the repository-wide `Models` bucket;

- `Pipeline/` — PDF-specific analysis, layout, table/diagram detection, rendering, and `TextProcessing`;

- `Translation/` — translation provider engines, fallback, timeout, and result-quality policy.



Provider infrastructure and PDF text processing remain distinct namespaces inside the same capability. This keeps their different responsibilities visible without pretending they belong to unrelated top-level layers.



Shared `Fonts`, `Rendering`, `Localization`, and `Diagnostics` remain outside the module because semantic dependency analysis shows real consumers outside PDF translation.



#### PDF Compression module



`Modules/PdfCompression` owns the cohesive PDF compression slice selected by semantic dependency locality:



- `Application/CompressPdfUseCase` — authoritative planning, saved-option snapshot, validation, and execution workflow;

- `Processing/PdfCompressionOptions` and `PdfCompressionLevel` — the shared compression preset contract used by product surfaces and processing;

- `Processing/PdfCompressionSettings`, `PdfCompressionEngine`, and `PdfStructuralCompressionOptimizer` — compression policy and native PDF optimization implementation;

- `Processing/PdfCompressionProcessor` — the capability-specific adapter over the shared single-file processor base.



Shared conversion contracts, generic processor base/progress helpers, Fonts, and Settings remain outside the module because they have real non-PDF-compression consumers. The move changes ownership and namespace boundaries only; compression presets, output planning, saved settings behavior, and NativeAOT execution remain unchanged.



#### PDF Decrypt module



`Modules/PdfDecrypt` owns the password-removal workflow and its PDF processor. The use case remains the authoritative owner of password interaction, planning, saved execution language, and task behavior; the processor remains responsible for opening and rewriting the PDF.



Shared interaction/contracts, localization execution options, Settings, and generic single-file/progress helpers remain outside the module. The ownership move does not change password retry behavior, output naming, exception semantics, or NativeAOT behavior.



#### PDF Merge module



`Modules/PdfMerge` owns the single-output PDF merge workflow and its processor. The application owner keeps output planning, collision semantics, and task behavior authoritative while the processor owns page aggregation.



Shared conversion contracts and the generic multi-file processor base remain outside the capability. The ownership move does not change input ordering, output naming, overwrite safety, or NativeAOT behavior.



#### PDF Split module



`Modules/PdfSplit` owns the PDF split workflow and the shared visual-splitter state used by both renderers:



- `Application/SplitPdfUseCase` — authoritative planning and execution workflow;

- `Application/PdfPageCountQuery` — presentation-safe page-count query boundary;

- `Processing/PdfSplitProcessor` — PDF page extraction and segment-spec execution;

- `Presentation/VisualSplitModel` — pure shared splitter state, selection, segment editing, and zoom behavior.



The semantic graph shows this slice has no domain-specific outgoing dependencies once the shared conversion kernel and processor base helpers are excluded. The Desktop visual splitter (`SplitWorkspaceViewModel`) consumes `VisualSplitModel`. Shared conversion contracts, generic processor base/progress helpers, and rendering helpers remain outside the module. The ownership move does not change split specs, page-count semantics, output naming, interaction flow, or NativeAOT behavior.



#### PDF to Image module



`Modules/PdfToImage` owns the multi-format PDF page rasterization workflow and its Direct2D rendering processor:



- `Application/PdfToImageUseCase.cs` — CLI option parsing, output filename sequencing, DPI clamping (72–300), page selection validation, task progress reporting, and collision protection;

- `Application/PdfToImageOptions.cs` — rasterization parameters (target format, DPI, page ranges, and target directory);

- `Processing/PdfToImageProcessor.cs` — Windows Direct2D / Windows.Data.Pdf native rendering pipeline with fallback WIC encoding into PNG, JPEG, and WebP formats.



Shared conversion contracts, Progress/Cancellation tokens, and Localization remain outside the capability. The module enforces triple-guard architecture invariants (Direct2D native rasterization, fallback WIC encoding, and comprehensive input bounds checking).



#### PDF to PPTX module



`Modules/Pdf/ToPptx` rebuilds PDF pages as presentations with editable text, shapes, lines, and pictures:



- `Application/PdfToPptxUseCase` — planning, in-place unlock, and execution;

- `Processing/PresentationConverter` — sends each page down the normal or the scanned path and collects notices;

- `Processing/Reading`, `Geometry`, `Text`, `Slides` — PdfPig page objects, polygon overlay, paragraphs, and direct PPTX writing;

- `Processing/Scan` — text recognition, text removal, and splitting a flat picture into colour areas and pictures;

- `Infrastructure/OnnxRuntimeApi` and `RecognitionModelStore` — the ONNX Runtime C interface, and models that are downloaded on first use and checked by SHA-256.



Pages are drawn through `PdfPageRendererProvider`, and pixels go through `BitmapServiceProvider`, so the module has no platform-specific code. See [pdf_to_pptx_plan.md](../../specs/pdf_to_pptx_plan.md).



#### PDF to Markdown module


`Modules/Pdf/ToMarkdown` turns papers and other PDF files into Markdown:


- `Application/PdfToMarkdownUseCase` — the command `pdf2md`, with in-place unlock;

- `Processing/Reading` and `Lines` — letters, lines, and pictures of a page, then columns and lines of text;

- `Processing/Regions` — captions, page furniture, figures, tables, code, and formulas;

- `Processing/Formulas` — the letters of a formula as LaTeX;

- `Processing/Text` — reading order, paragraphs, headings, lists, and footnotes;

- `Processing/Pictures` — figures, cut out of the drawn page.


`Modules/Pdf/Shared/Layout` holds what translation uses as well (math letters, code, chart labels, and the heading of the references), and `Clickra.Core/MarkdownText` writes the Markdown for this module and for Word. See [pdf_to_markdown_plan.md](../../specs/pdf_to_markdown_plan.md).



#### Image module



`Modules/Image` owns image format conversion, compression, stitching, image-to-PDF, and image merge workflows together with their shared WIC/output-safety implementation. Keeping these together avoids artificial cross-module coupling around `WicImageHelper`, `ImageFormatConvertProcessor`, and `ImageOutputSafety`.



Shared conversion contracts, generic multi-file execution/localization helpers, Settings, and Localization remain outside the capability because they have consumers beyond image conversion. The move preserves codec checks, saved compression settings, output collision safety, image orientation/multi-frame guards, and NativeAOT behavior.



#### Office module



`Modules/Office` owns the complete Office-to-PDF capability:



- `Application/OfficeToPdfUseCaseBase` plus the Word, Excel, and PowerPoint use cases — authoritative planning, saved engine settings, task lifecycle integration, and execution workflow;

- `Processing/OfficeConversionOptions` plus the per-application processors — normalized execution inputs and processor adapters;

- `Infrastructure/OfficeExportRunner`, `OfficeDocumentExport`, and `AutomationObject` — Microsoft Office automation through COM, without starting PowerShell;

- `Infrastructure/OfficeEngineDetector`, `OfficeConversionStrategyResolver`, and `LibreOfficeHelper` — engine readiness/fallback policy and LibreOffice execution;

- `Infrastructure/LibreOfficeEngineInstaller` — LibreOffice installation/adoption/removal infrastructure used by the Settings capability.



Settings may depend on Office infrastructure for LibreOffice management and readiness, but generic conversion contracts, `SingleFileProcessorBase`, `ProcessorExecutionOptions`, lifecycle storage, and localization remain shared. The installer retains its existing explicit per-owner settings allowlist; moving the owner does not change settings keys, management identity, install/uninstall semantics, fallback policy, or NativeAOT behavior.



#### Markdown module



`Modules/Markdown` owns the cohesive Markdown document-conversion slice selected by semantic dependency locality:



- `Application/MarkdownConversionUseCaseBase`, `MarkdownToPdfUseCase`, and `MarkdownToWordUseCase` — authoritative planning and execution workflows;

- `Processing/MarkdownPdfOptions` and `MarkdownRenderProfile` — normalized renderer-neutral conversion/presentation options;

- `Processing/MarkdownDocumentTemplate`, template loaders, layout/palette helpers, and table sizing — shared PDF/DOCX rendering policy;

- `Processing/MarkdownToPdfProcessor`, `MarkdownToWordProcessor`, and `MarkdownSingleFileProcessorBase` — Markdown-specific execution backends.



Shared conversion contracts, generic processor execution/localization helpers, `Fonts`, and Settings remain outside the module because they have real non-Markdown consumers. The move changes ownership and namespace boundaries only; PDF/DOCX output semantics, NativeAOT behavior, and interactive option flow remain unchanged.



#### Word to Markdown module



`Modules/Doc/WordMarkdown` turns Word documents into Markdown, the way back from `MarkdownToWordProcessor`:



- `Application/WordToMarkdownUseCase` — the command `word2md`;

- `Processing/WordPackage`, `WordStyles`, `WordNumbering`, `WordFields`, and `WordPictures` — the parts of a `.docx`;

- `Processing/WordDocumentReader`, `WordInlineReader`, and `WordBlockBuilder` — the document as headings, paragraphs, lists, tables, and code;

- `Processing/MarkdownDocumentWriter` and `MarkdownInlineWriter` — the Markdown, where every paragraph is read again and compared.



`Modules/Doc/Shared/Processing` holds what both directions and the PDF output share: `MarkdownSyntax` (the one definition of Markdown), `MarkdownInlineReader` (text, formats, and links), and `WordMarks` (names that keep what a Word document does not show). See [word_to_markdown_plan.md](../../specs/word_to_markdown_plan.md).



#### Chinese text module



`Modules/Doc/ChineseText` converts documents and text files between Simplified and Traditional Chinese:



- `Application/ChineseConversionUseCase` — both commands, `to-traditional` and `to-simplified`, with planning, saved engine settings, and execution;

- `Processing/WordDocumentConverter` — uses the converter of Word through the Office module, or `WordDocumentText`, which changes the text inside a `.docx` and nothing else;

- `Processing/TextFileConverter` and `TextFileEncoding` — plain text, Markdown, and subtitles in UTF-8, UTF-16, Big5, or GB18030;

- `Infrastructure/CodePageDecoder` — decodes Big5 and GB18030 with Windows, and with .NET elsewhere.



The words are in `Localization/ChineseTextConverter`, which PDF translation uses as well. See [chinese_conversion_plan.md](../../specs/chinese_conversion_plan.md).



#### Rotate, turn, and crop modules



`Modules/Pdf/Rotate` owns the three rotate commands for PDF files and images; `Modules/Img/Turn` and `Modules/Img/Crop` own what only images can do:



- `Pdf/Rotate/Application/RotateUseCase` — `rotate-right`, `rotate-left`, and `rotate-180`, which send each file to the processor of its kind;

- `Pdf/Rotate/Processing/PdfRotateProcessor` — changes the direction of every page and draws nothing again;

- `Img/Turn` — `flip-horizontal`, `flip-vertical`, and the rotation of images;

- `Img/Crop` — `img-crop`, the text form of an area (`CropArea`), and the pictures for the screen on which an area is chosen (`ImagePreviewQuery`);

- `Img/Shared/Infrastructure/ImageRewriter` — opens an image, changes it, and saves it in its own format with its photo details.



`Rendering` holds what is not about files: `PixelMover`, `AreaFrame` (the frame, measured in any picture or page), and the editors that keep EXIF, XMP, and color profiles true after a change. See [rotate_and_crop_plan.md](../../specs/rotate_and_crop_plan.md).



#### Settings module



`Modules/Settings` owns the product-facing settings capability without splitting persistence out of the shared Storage SCC:



- `Application/SettingsController` — typed settings gateway;

- `Application/StoragePathController` — application-facing output-path resolution;

- `Application/LibreOfficeSettingsController` — LibreOffice settings/lifecycle gateway;

- `Application/SettingsContract` — presentation-neutral setting names and scalar metadata;

- `Presentation/SettingsPresentationController` and `SettingDescriptor` — shared settings-screen state and schema;

- `Model/NumericSettingRange` — settings-specific value type.



`ClickraSettings`, `SettingsStore`, and `StoragePathResolver` intentionally remain in `Clickra.Core.Storage` because the semantic SCC shows persistence is one coupled compatibility boundary. Moving application/presentation ownership does not authorize changing settings keys, file formats, caching, mutex behavior, or watcher semantics.



#### HistoryTasks module



`Modules/HistoryTasks` owns the safe application/presentation boundary around history, task lifecycle contracts, and parked-task actions:



- `Application/HistoryQueryController` — immutable history/task query facts;

- `Application/HistoryController` — completed-history actions/path access;

- `Application/ParkedTaskController` — parked-task retention/cancel/resume gateway;

- `Application/ITaskLifecycleRepository` — task lifecycle abstraction decoupling application orchestration from storage implementations;

- `Presentation/HistoryPresentationController` and `HistoryFeed` — authoritative History screen state, wording, and available actions.



This migration establishes a clean, decoupled lifecycle boundary. `ConversionTaskLifecycle` orchestrates task recording, progression, completion, and rollback through `ITaskLifecycleRepository` rather than coupling directly to `ClickraStorage` or concrete store internals. Concrete persistence (`TaskRecordStore`, `TaskQueueStore`, and `ParkedTaskCoordinator`) resides in `Clickra.Core.Storage` and implements `ITaskLifecycleRepository`.



#### Updates module

`Modules/Sys/Updates` helps people notice what an update brought:

- `Application/NewFeatureCatalog` — the cards added since 4.3 and the release that added each one;
- `Application/NewFeatureMarks` — which cards carry the "new" mark; state is two settings behind `SettingsController`, and use is read through `HistoryQueryController`;
- `Application/ReleaseCheck` — one request to GitHub for the latest version number, made only on macOS and Linux.

#### Shared Processors



The remaining `Clickra.Core.Processors` bucket intentionally owns only generic execution mechanics shared by multiple capabilities: execution/localization option carriers, output backup/rollback, generic single- and multi-file bases, processor contracts, and progress calculation. Feature-specific processors live under their owning modules. Existing guards continue to prevent hidden mutable settings/storage access.



#### Storage



`Clickra.Core.Storage` owns persistence details rather than product presentation behavior.



MSBuild/Roslyn dependency analysis shows these persistence files form one strongly connected cluster. They therefore remain one persistence boundary during the module-first migration rather than being split into artificial Settings/History/Task modules merely to mirror filenames.



Important ownership includes:



- `StorageRuntime` — data paths, the shared file lock, and the historical cross-process mutex contract;

- `SettingsStore` — `settings.conf` caching, persistence, freshness, watcher synchronization, and change events;

- `StoragePathResolver` — persisted output-directory policy to filesystem-path resolution;

- `HistoryStore` — `history.log` parsing and append/delete behavior;

- `TaskRecordStore` — the `task-*.tmp` file format and record I/O;

- `TaskQueueStore` — normal task lifecycle persistence over task records;

- `ParkedTaskCoordinator` — private/internal owner of parked-task atomic transitions;

- `TaskPruningCoordinator` / `TaskRetentionPolicy` — stale-task cleanup and retention policy;

- `ClickraStorage.*` — a compatibility facade that delegates to those focused owners rather than containing their implementations.



`ParkedTaskCoordinator` is intentionally not a presentation/application API. Storage returns retention facts through `Modules.HistoryTasks.Application`; localized retention wording is owned by `Modules.HistoryTasks.Presentation.HistoryFeed` with an explicit language input.



#### Translation providers versus PDF text processing



The two translation-related contexts are deliberately separate:



```mermaid

flowchart LR

    PdfUseCase["Modules.PdfTranslation.Application\nTranslatePdfUseCase"]

    PdfPipeline["Modules.PdfTranslation.Pipeline.TextProcessing\nbatching, paragraph stages, reference bypass, post-processing"]

    Engines["Modules.PdfTranslation.Translation\nITranslationEngine + providers + quality guards"]



    PdfUseCase --> PdfPipeline

    PdfPipeline --> Engines

```



`Modules.PdfTranslation.Translation` is provider/engine infrastructure. `Modules.PdfTranslation.Pipeline.TextProcessing` is the PDF-specific text-processing pipeline. The ambiguous `Pipeline/Translation` context is explicitly guarded against returning.



#### Infrastructure



Infrastructure owns platform integrations only when ownership is explicit. For example, `LibreOfficeEngineInstaller` may persist the small allowlisted set of LibreOffice lifecycle keys it owns.



Infrastructure persistence is guarded by a per-file/key allowlist rather than being a generic escape hatch from application ownership.



#### Presentation helpers inside Core



Presentation code is intentionally shared in the Core assembly so Desktop and CLI share one product state:



- `Presentation.Convert.ConvertWorkspaceController` — command catalog, selection, compatibility, validation, and run-state owner;

- `Presentation.Convert.ConversionExecutionController` — presentation-facing execution session over the Application use-case layer;

- `Modules.HistoryTasks.Presentation.HistoryPresentationController` / `HistoryFeed` — history/task state, derived wording, retention presentation, and available actions;

- `Modules.Settings.Presentation.SettingsPresentationController` / `SettingDescriptor` — settings screen state, descriptors, bounds, and LibreOffice presentation actions;

- `Presentation.Convert.ConvertCommandMetadata` — source-driven command metadata and color governance;


- `Presentation.Shared.VectorIcons` — single-source presentation geometry shared across UI technologies.



Their presence in the Core assembly does not make them domain/application logic; their namespaces make that ownership explicit.



---



## 5. Conversion workflow



Every migrated conversion command has one authoritative application use-case owner, reached by UI renderers through the shared Presentation execution owner.



```mermaid

sequenceDiagram

    actor U as User

    participant UI as Desktop / CLI surface

    participant PS as Presentation controller/state

    participant UC as Application use case

    participant LC as ConversionTaskLifecycle

    participant P as Processor / engine

    participant S as Storage / TaskRecordStore



    U->>UI: choose command, files, options

    UI->>PS: forward intent + platform callbacks

    PS->>UC: ConversionRequest + interaction capabilities

    UC->>UC: validate + normalize + plan outputs

    UC->>LC: create / attach task lifecycle

    LC->>S: persist task state

    UC->>P: execute explicit ConversionPlan/options

    P-->>UC: technical result / progress

    UC->>LC: checkpoint / complete / park

    LC->>S: persist transition

    UC-->>PS: ConversionResult

    PS-->>UI: presentation result/state

    UI-->>U: render result

```



### Ownership rule



The UI may provide platform-specific capabilities (password prompt, visual page splitter, notifications, dialogs), but Presentation owns screen semantics and the shared Application use case owns the workflow in which those capabilities are used.



In other words:



> **Inject platform differences into one workflow; do not fork the workflow by UI technology.**



---



## 6. Task, history, resume, and persistence flow



Task persistence intentionally has more than one internal component, but each has a narrow owner.



```mermaid

flowchart TB

    DesktopUI["Clickra.Desktop"]

    CliUI["Clickra.CLI"]



    HistoryPresentation["Modules.HistoryTasks.Presentation\nHistoryPresentationController / HistoryFeed"]

    HistoryQuery["Modules.HistoryTasks.Application\nHistoryQueryController / HistoryController"]

    Parked["Modules.HistoryTasks.Application\nParkedTaskController"]

    Lifecycle["ConversionTaskLifecycle"]



    Facade["ClickraStorage\ncompatibility facade"]

    Queue["TaskQueueStore"]

    Records["TaskRecordStore\ntask-*.tmp format"]

    HistoryStore["HistoryStore\nhistory.log"]

    Coordinator["ParkedTaskCoordinator\nprivate atomic transition owner"]

    Pruner["TaskPruningCoordinator"]



    DesktopUI --> HistoryPresentation

    CliUI --> HistoryPresentation




    HistoryPresentation --> HistoryQuery

    HistoryPresentation --> Parked



    HistoryQuery --> Facade

    Parked --> Facade

    Lifecycle --> Facade



    Facade --> Queue

    Facade --> Coordinator

    Queue --> Records

    Queue --> HistoryStore

    Coordinator --> Records

    Coordinator --> HistoryStore

    Queue --> Pruner

    Coordinator --> Pruner

```



Preserved behavior includes:



- task-record formats;

- parked-task atomic claim/cancel transitions;

- resume identity/index semantics;

- retention semantics;



---



## 7. Settings flow



Settings is now a capability module. Its Application subcontext owns typed gateways, its Presentation subcontext owns screen schema/state, and persistence remains in the shared Storage SCC. Persisted keys and string encodings stop below the module-facing boundaries.



```mermaid

flowchart LR

    Desktop["Clickra.Desktop"]

    Cli["Clickra.CLI"]

    UseCases["Application use cases"]

    Presentation["Modules.Settings.Presentation\nSettingsPresentationController + descriptors"]

    Gateway["Modules.Settings.Application\nSettingsController / StoragePathController"]

    LibreOffice["Modules.Settings.Application\nLibreOfficeSettingsController"]

    Facade["ClickraStorage\ncompatibility facade"]

    Store["SettingsStore\nsettings.conf owner"]

    Processors["Processors"]



    Desktop --> Presentation

    Cli --> Presentation

    Presentation --> Gateway

    Presentation --> LibreOffice

    UseCases --> Gateway

    Gateway --> Facade

    Facade --> Store

    UseCases -->|"snapshotted normalized options"| Processors



    Processors -. "forbidden: mutable settings reads" .-> Facade

```



`Clickra.Desktop` and `Clickra.CLI` consume `Modules.Settings.Presentation.SettingsPresentationController` plus module-owned `SettingDescriptor` metadata. They do not call raw Storage settings APIs, interpret persisted `"true"` / `"false"` strings, or know `ClickraSettings` keys/ranges. Application use cases consume the typed `Modules.Settings.Application` gateways and snapshot normalized options before processor execution, preventing a conversion from silently changing behavior mid-run because a processor rereads mutable global settings.



---



## 8. Architecture guardrails



Architecture is enforced by tests, not only by documentation.



The current architecture-boundary test suite pins, among other rules:



- UI/application violation baseline: **0**;

- processor global-state baseline: **0**;

- processors do not depend on `ClickraStorage`;

- infrastructure settings access stays on an explicit allowlist;

- application contracts stay UI-independent;

- settings persistence has one application gateway;

- presentation settings use one shared Presentation owner and Presentation-owned descriptor catalog;

- parked-task actions have one application gateway;

- presentation code does not depend on raw `ClickraStorage`;

- `Clickra.Desktop` views/ViewModels depend on shared Presentation/Application owners rather than directly orchestrating Processor/Infrastructure policy;

- `Clickra.Core.Presentation` depends inward through Application contracts and presentation-neutral shared models, not Storage/Processors/Infrastructure implementation details;

- `ConvertCommandRegistry` belongs to Application rather than Processors;

- the `ClickraStorage` compatibility facade delegates persistence implementation to focused storage owners;

- storage code does not own localized presentation wording;

- Core bounded contexts declare their owned namespaces;

- presentation/platform helpers have explicit ownership;

- translation provider and PDF text-processing contexts stay distinct;

- each migrated conversion workflow has a single execution owner;

- duplicate use-case ownership is rejected.



Important prohibited regressions include:



- reintroducing `ConvertCommandRunner` as a parallel workflow owner;

- reintroducing `ConvertCommandRegistry.EstimateOutputs`;

- adding legacy conversion fallback paths;

- adding a new Native `switch(command)` execution router;

- making UI surfaces own task lifecycle transitions or raw output planning;

- exposing `ParkedTaskCoordinator` as an application/UI service;

- adding full `Clickra.Core` as a dependency of `ClickraShell` merely for code sharing.



---



## 9. Architecture completion status



### Completed and strongly guarded



The following architecture areas are implemented and guarded in the current codebase:



1. **One application execution owner for migrated conversion commands.**

2. **Processor isolation from mutable storage/settings state.**

3. **Typed/narrow application gateways for settings, parked tasks, history, storage paths, task progress, and task lifecycle.**

4. **Focused storage owners for settings, paths, history, task records/lifecycle, retention/pruning, and legacy compatibility; `ClickraStorage` is a compatibility facade rather than the implementation owner.**

5. **Capability-first Core ownership:** PDF Translation now lives under `Modules/PdfTranslation`, Settings has begun migrating under `Modules/Settings`, and shared Storage/Infrastructure/Diagnostics/Fonts boundaries remain explicit.

6. **One authoritative Presentation owner for the major product screens:** Convert, History/Tasks, Settings, and Compact Progress.

7. **Presentation-owned derived state and UI schema:** command grouping/compatibility/validation, history wording/retention state, settings descriptors/bounds, and progress semantics live in Core Presentation/Application owners.

8. **Thin UI layer:** `Clickra.Desktop` (`MainWindow`, `CompactProgressWindow`) forwards user intent and renders shared state rather than directly orchestrating storage, Office/LibreOffice policy, or settings schema.

9. **NativeAOT boundaries for CLI, Launcher, and Shell remain intentional.**

10. **Zero architecture-violation and processor-global-state baselines for the guarded legacy patterns.**



The definition of done from `application_ui_architecture_consolidation_plan.md` is therefore satisfied:



> **One Product Model + One Application Workflow per Use Case + One Presentation State per Screen + Multiple Thin UI Renderers**



This does not mean the repository can never need future architecture work. New product areas can introduce new boundaries, and existing implementation details can still be improved. It means the architecture consolidation project described by the two development plans is complete: the intended ownership graph is now represented by production code and protected by automated guards.



Local completion evidence for this consolidation slice:



- 5 product warnings-as-errors builds plus the test project: 0 warnings / 0 errors;

- 79 architecture/localization guards: 79 passed, 0 failed, 0 skipped;

- 352 functional tests: 352 passed, 0 failed, 0 skipped;

- fixture-required full runner: 431 passed, 0 failed, 0 skipped;

- 34 Store publishing unit tests passed;

- product icon asset verification passed;

- NativeAOT publish succeeded for CLI, ClickraShell, and ClickraLauncher.



### Native execution lifecycle follow-up



Office batch conversion now verifies engine readiness from the plan-time

engine/path/removal snapshot inside the Application use case, before invoking

the processor. Desktop preflight checks remain early user feedback,

not a substitute for enforcement in a headless execution path. Tests cover

an unavailable engine and a plan snapshot that differs from later settings.

Per-file, single-output, and Office batch execution families also share

lifecycle result mapping through `ConversionLifecycleResultRunner`; their

individual conversion loops, resume checkpoints, and batch processing remain

separate. An architecture guard prevents reintroducing duplicated success,

cancellation, parking, and failure completion mapping in those families.



---



## 10. Contributor dependency checklist



Before adding a new feature, determine its owner in this order:



1. **Which product capability owns the change?** New Core product code is organized capability-first under Modules/<Capability>/...; technical role is the second axis. See [module_first_architecture_decision.md](../../development/archive/module_first_architecture_decision.md).

2. **Is it product workflow policy?** Keep it in that capability's application workflow, not in `Clickra.Desktop` or `Clickra.CLI`.

3. **Is it a technical conversion operation?** Keep it with the owning capability and pass explicit execution inputs.

4. **Is it persistence?** Keep it behind the owning capability's application/persistence boundary; do not expose raw persistence to presentation.

5. **Is it platform interaction?** Implement a platform adapter/capability and inject it into the shared workflow.

6. **Is it visual rendering/layout only?** It may remain surface-specific, or shared under explicit presentation ownership when single-source behavior is valuable.

7. **Is it Windows shell/packaging behavior?** Preserve the dedicated Launcher/Shell/Infrastructure boundary instead of pulling the full Core graph into it.



When in doubt, dependency direction should continue to point inward from Renderer to Presentation to Application and then to technical/storage owners, never outward from Core into a UI technology.



The existing top-level Application, Presentation, Processors, Storage, and Models directories are a shrinking migration baseline, not the preferred location for new feature-private files. Architecture guards prevent those generic buckets from expanding and prevent technical-role names from becoming the first axis under Modules.



---



## 11. Maintenance rule



Update this document when a change alters a real ownership or dependency boundary. Do not update it for cosmetic file moves that do not change architecture.



For detailed migration history and rationale, keep the architecture plans as the decision records; this file should remain the concise map of the architecture that a new contributor can understand first.

