# Clickra Technical Specifications & RFCs

Welcome to the technical design specifications and RFC directory. This folder contains design records, active rules, and planned feature specifications.

---

## 🗺️ Specifications Index

### 現行規範（Active）

| Specification | Target Scope | Status | Description |
| :--- | :--- | :--- | :--- |
| **[ui_writing_guide.md](ui_writing_guide.md)** | Interface writing rules (zh-TW, applies to all languages) | 現行規範 | Agreed vocabulary (處理、停止、完成／沒有完成、再處理一次…), punctuation, spacing, and locale key format. |
| **[v4_desktop_ui_layout.md](v4_desktop_ui_layout.md)** | `4.0` Desktop GUI | 現行規範 | Window size, page layouts, overflow/scroll rules, and visual tokens for the Avalonia desktop UI. |
| **[translation_rules.md](translation_rules.md)** | `[F2-16]` PDF Translation | 現行規範 | Layout analysis, math formula protection, bypass rules, and repair pipelines. |

### 進行中（In Progress）

| Specification | Target Scope | Status | Description |
| :--- | :--- | :--- | :--- |
| **[v4_cross_platform_unification.md](v4_cross_platform_unification.md)** | `v3.19.0` → `v4.0.0+` | 三個階段都已發布；共用頁面預覽與合併縮圖延後 | Three-phase cross-platform unification RFC; macOS/Linux desktop, packaging, and shell integration released as unsigned previews. |
| **[v4_cross_platform_master_plan.md](v4_cross_platform_master_plan.md)** | `v3.19.0` → `v4.0.0+` | 三個階段都已發布；共用頁面預覽與合併縮圖延後 | Cross-platform era master implementation plan; macOS/Linux desktop, packaging, and shell integration released as unsigned previews. |

### 計畫中（Planned）

| Specification | Target Scope | Status | Description |
| :--- | :--- | :--- | :--- |
| **[unix_desktop_plan.md](unix_desktop_plan.md)** | `[F1-17]` macOS / Linux Desktop | 計畫中 | Compile, test, package, and add Finder/Nautilus quick actions for `Clickra.Desktop` on macOS and Linux. |
| **[unix_feature_parity_plan.md](unix_feature_parity_plan.md)** | `[F1-17]` macOS / Linux Feature Parity & Context Menu | 計畫中 | Replace System.Drawing/WIC dependencies with SkiaSharp on Unix and add Finder/Nautilus context menu integration. |
| **[unix_pdf_render_plan.md](unix_pdf_render_plan.md)** | `[F1-17]` macOS / Linux PDF Render, Split Thumbnails & Print | 計畫中 | Render PDF pages via PDFium (P/Invoke) and print via CUPS on macOS/Linux without changing Windows output or bundle size. |
| **[feature_icon_recognition_plan.md](feature_icon_recognition_plan.md)** | Feature icons (context menu + Desktop) | 計畫中 | Improve 16 px and dark-background icon distinguishability across all actions. |
| **[collage_layout_plan.md](collage_layout_plan.md)** | Collage onto a sized canvas | 計畫中 | Lay out mixed images and PDF pages onto a sized canvas. |
| **[pdf_compression_future_roadmap.md](pdf_compression_future_roadmap.md)** | `[F2-9]` Extreme Compression | 計畫中 | Four-phase compression strategy: DFS GC, ObjStm, JBIG2, and font subset merging. |
| **[pdf_compression_image_plan.md](pdf_compression_image_plan.md)** | `[F2-9]` PDF Image & Stream Recompression | 計畫中 | Lossless Flate/SMask recompression, image deduplication, drawn-DPI sizing, graphics vs photos, and stream decoding. |

### 已實作（Implemented）

| Specification | Target Scope | Status | Description |
| :--- | :--- | :--- | :--- |
| **[package_size_plan.md](package_size_plan.md)** | `[F1-17]` Smaller package and small-window memory | 已實作（v4.8.1.0） | What fills the Store package, which unused code was left out and how that was checked, and the larger cuts that would change something. |
| **[pdf_to_markdown_plan.md](pdf_to_markdown_plan.md)** | `[F2-17]` PDF → Markdown | 已於 v4.8.0.0 發布 | Turn papers and other PDF files into Markdown on the device: reading order, headings, LaTeX formulas, tables, algorithms, and figures as pictures. |
| **[whats_new_hints_plan.md](whats_new_hints_plan.md)** | `[F1-19]` New feature marks and update hint | 已於 v4.7.1.0 發布 | A small mark on cards that an update added, a link to the changes, and a quiet line on macOS and Linux when a newer version can be downloaded. |
| **[rotate_and_crop_plan.md](rotate_and_crop_plan.md)** | `[F2-39]` Rotate, flip, and crop | 已於 v4.7.0.0 發布 | Rotate PDF files and images, mirror images, and crop images with a frame that a later PDF screen can reuse. |
| **[word_to_markdown_plan.md](word_to_markdown_plan.md)** | `[F2-31]` Word → Markdown | 已於 v4.6.0.0 發布 | Turn Word documents into Markdown, and keep in Word what a round trip needs, so that Markdown comes back unchanged. |
| **[chinese_conversion_plan.md](chinese_conversion_plan.md)** | `[F2-24]` Simplified ↔ Traditional Chinese | 已實作（v4.5.0.0） | Convert Word documents, text, Markdown, and subtitles with Word's own converter or an OpenCC-based dictionary; reads Big5 and GBK. |
| **[pdf_to_pptx_plan.md](pdf_to_pptx_plan.md)** | `[F2-11]` PDF → PPTX, mode 2 | 已實作（v4.3.0.0） | Rebuild PDF pages as editable PowerPoint objects; scanned pages use PP-OCRv6 through ONNX Runtime, downloaded on first use. |
| **[office_com_direct_plan.md](office_com_direct_plan.md)** | `[F3-6]` Office → PDF and completion notification | 已實作，Office 轉檔已實機確認，通知待確認 | Call Word/Excel/PowerPoint via NativeAOT-compatible COM and show notifications through the Windows API instead of PowerShell. |
| **[libreoffice_engine_plan.md](libreoffice_engine_plan.md)** | `[F2-5]` LibreOffice Engine | 已實作 | Local LibreOffice headless document conversion engine and installer automation. |
| **[markdown_document_templates.md](markdown_document_templates.md)** | `[F2-31]` Markdown to PDF/DOCX | 已實作 | Template architecture, typographic CSS models, and Word `.docx` template import. |
| **[v4_localization_plan.md](v4_localization_plan.md)** | Desktop + Core locales | 已實作（v3.22.1.0） | Five-language localization, per-language fonts, and source guards for `Clickra.Desktop` and `Clickra.Core`. |
| **[print_preview_plan.md](print_preview_plan.md)** | Print preview & multi-file printing | 已實作（v3.22.6.0） | Shared Core layout planner, multi-up sheet options, and desktop print preview workspace. |
| **[pdf_password_unlock_plan.md](pdf_password_unlock_plan.md)** | Password-protected PDFs | 已實作（v3.22.9.0） | In-place PDF password unlock (`PdfUnlockStep`) and per-file skip across all PDF actions. |
| **[error_log_plan.md](error_log_plan.md)** | Error log (`ClickraLog`) | 已實作（v3.23.0.0） | Daily rotating error logs under `logs/`, redaction, cross-process mutex, and 14-day retention. |
| **[powerpoint_user_instance_plan.md](powerpoint_user_instance_plan.md)** | Office → PDF (`Clickra.Core`) | 已實作（v3.23.1.0） | Preserve user PowerPoint instances, read-only Excel, and terminate only Clickra-owned Office PIDs on timeout. |
| **[context_menu_desktop_plan.md](context_menu_desktop_plan.md)** | Right-click compact window | 已實作（4.0.0.0） | `CompactProgressWindow`, quiet mode, `ClickraLauncher`/`ClickraShell` routing, and per-action compact options. |
| **[main_window_queue_plan.md](main_window_queue_plan.md)** | Main window job queue | 已實作（4.0.1.0） | Concurrent 2-job execution, per-tool quotas, Prioritize/yield, and 10 s completion banner auto-dismiss. |
| **[remove_legacy_ui_plan.md](remove_legacy_ui_plan.md)** | Remove Legacy UI | 已實作（4.0.2.0） | Remove `Clickra.Fluent`, legacy CLI progress windows, and `--deploy`; switch Windows CLI to headless console. |
| **[test_coverage_plan.md](test_coverage_plan.md)** | Test coverage (`Clickra.Core` + `Clickra.Desktop`) | 六批已完成（目標未達） | Batch 0–5 completed; CI coverage gate enabled. Ongoing status tracked in [testing_status.md](../development/testing_status.md). |

### 封存（Archived）

| Specification | Target Scope | Status | Description |
| :--- | :--- | :--- | :--- |
| **[v4_release_plan.md](archive/v4_release_plan.md)** | `v4.0.0` release scope | 已完成（4.0.0.0） | 4.0 release scope, narrowing decisions, and acceptance round. |

---

## ✅ Before Writing a Spec

Read these two documents first. A plan that contradicts them is stopped by the push checks, usually after the work is already done.

- **[.agent/guidelines.md](../../.agent/guidelines.md)** §1: branch naming, commit format, PR rules.
- **[docs/development/release/release_guideline.md](../development/release/release_guideline.md)** §1–§2: what each part of the version number means.
- **[docs/ROADMAP.md](../ROADMAP.md)**: First determine which `ROADMAP.md` item the work belongs to (using the new-ID vs phase criteria at the top of `ROADMAP.md`); if no existing item covers it, propose a new ID and get the user's approval before starting work.

The three rules that plans most often break:

1. **A PR that changes `src/` or `packaging/` must bump the version in the same PR.** `main` always equals a released version, and merging publishes to the Store. There is no "merge now, release later" for code changes.
2. **`chore/`, `docs/`, `test/`, `style/` branches cannot bump the version.** A branch that will bump must be `feat/`, `fix/` or `hotfix/`.
3. **The bump type (Major / Minor / Patch) needs the user's explicit approval** each time.

Consequences for how specs are written:

- **Do not assign version numbers to planned work.** Plans list work in order only. The version is decided when the PR is opened, from what the PR actually changes.
- Every spec's commit section ends with: *Version: decided before opening the PR per release_guideline §2, with the user's approval.*
- When handing a spec to an implementing agent: have it check the spec's branch name, version and commit plan against the guidelines **before writing code**, and run `python scripts/pr_tool.py prepare` after the first commit instead of at the end.

---

## 🏛️ Relationship with Architecture & Roadmap

- **[docs/ROADMAP.md](../ROADMAP.md)**: Product-level milestone tracking and priority snapshots.
- **[docs/architecture/spec/module_architecture_unification_manifesto.md](../architecture/spec/module_architecture_unification_manifesto.md)**: Engineering manifesto for capability module standardization and execution pipeline unification.
- **[docs/development/module_conventions.md](../development/module_conventions.md)**: Capability module folder hierarchy and layer boundary rules.
