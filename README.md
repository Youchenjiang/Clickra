<div align="center">
<img src="assets/primary/clickra-icon-primary-256.png" alt="Clickra Logo" width="80" height="80" />
<h1>Clickra</h1>
<p>High-performance document conversion and PDF utility suite for Windows 10 &amp; 11</p>
<p>
<a href="https://apps.microsoft.com/detail/9NGLBF6P1KLD"><img src="https://img.shields.io/badge/Microsoft%20Store-Clickra-blue?style=flat-square&logo=microsoft-store" alt="Microsoft Store" /></a>
<a href="LICENSE"><img src="https://img.shields.io/badge/License-Apache%202.0-blue?style=flat-square" alt="License: Apache 2.0" /></a>
</p>
<p>
<b>English</b> | <a href="README.zh-TW.md">繁體中文</a>
</p>
</div>

**Clickra** is a local-first document conversion and PDF utility suite for Windows 10 and Windows 11. It brings 19 file-processing tools to File Explorer's right-click menu and a unified desktop app, with zero Python runtime cold-start overhead.

## Core Features

### Right-Click Context Menu & Compact Window
- **Explorer Integration**: All enabled actions live in the `Clickra` right-click submenu with localized titles and per-command icons.
- **Whole Folders**: Right-click one or more folders to convert the files directly inside them. The menu shows the actions that fit those files.
- **Compact Progress Window**: Launching an action from the right-click menu opens a lightweight progress window that supports multiple concurrent batches, Office engine queue notices, and per-file password unlock, skip, or stop controls.
- **Per-Action Options & Quiet Mode**: Print, Batch Rename, Markdown, and Split open their dedicated option screens before starting. You can also enable quiet mode in Settings to run right-click tasks in the background with completion notifications.

### Main Window (Convert, History, Settings)
- **Convert**: Drop or select files to run up to 2 jobs concurrently while additional jobs queue automatically. Use **Prioritize** to pause/yield and run a queued job next, or remove and stop jobs at any time. Recent items refresh automatically when switching back from History or Settings.
- **History**: Browse past tasks grouped by date, filter by status (All, Completed, Failed), expand failure details, **Process again**, resume paused tasks (kept until manually stopped), or open the diagnostic log.
- **Settings**: Configure output folder preferences, interface language (System or 5 languages: English, Traditional Chinese, Simplified Chinese, Japanese, Korean), appearance (Light, Dark, System), right-click menu behavior and visible items, per-action defaults (PDF compression, PDF-to-images, PDF translation, Print, Office engine, Markdown, image compression), and About/Logs/Problem Report links.

### Office to PDF
Converts Word, Excel, and PowerPoint documents to PDF in the background via installed **Microsoft Office** or local **LibreOffice**. Supports Auto, Microsoft Office, and LibreOffice modes — LibreOffice can be downloaded and managed directly from Settings as a local fallback.

### Markdown Documents
- **Markdown to PDF / Word**: Convert `.md` and `.markdown` files while preserving headings, paragraphs, lists, quotes, code blocks, tables, links, and local relative images.
- **Word to Markdown**: Turn Word documents (`.docx`, `.doc`) into Markdown with their headings, lists, tables, footnotes, formulas, and pictures. A document that Clickra made from Markdown becomes the same Markdown again.
- **Document Templates & Options**: Choose built-in Default, Minimal, or Academic styles, or import a Word `.docx` template, with per-conversion paper size, text scaling, and code theme options.

### Simplified and Traditional Chinese
- **Convert either way**: Convert Word documents (`.docx`, `.doc`), plain text, Markdown, and subtitles (SRT, VTT, ASS). Characters are chosen by the whole word, and wording can change to what people say locally (软件 becomes 軟體).
- **Layout stays the same**: Uses the converter of Microsoft Word when it is installed, and otherwise a built-in dictionary directly on the document. Reads older Big5 and GBK text files and saves UTF-8.

### PDF Tools
- **Compress**: Shrink PDF file size with a 4-stop quality slider.
- **Merge**: Combine multiple PDFs into one document in custom order.
- **Split**: Visual PDF splitter with page thumbnails and custom-segment, every-page, or fixed-page modes.
- **PDF to Images**: Export pages to PNG, JPG, or WebP with configurable DPI (72–300) and page ranges.
- **Rotate**: Turn every page left, right, or upside down, together with images if you like. Text and bookmarks stay as they are.
- **PDF to PPTX**: Rebuild each page as an editable slide with separate text, shapes, lines, and pictures; text on scanned pages is recognized first (please proofread it).
- **PDF to Markdown**: Turn papers and other PDF files into Markdown in reading order, with headings, lists, tables, footnotes, LaTeX formulas, and algorithms as code blocks; figures and tables that are too complex are saved as pictures next to it. Scanned pages stay pictures.
- **PDF Translation**: Translate PDF text while preserving layout, CJK font scaling, and technical identifiers, using **Google Translate** (free) or a **Custom AI service** (OpenAI-compatible endpoint, model, and API key).
- **Decrypt**: Remove passwords or usage restrictions from protected PDFs; all PDF tools also support in-place password unlock and per-file skip.
- **Print**: Live print preview workspace with multi-up sheet layouts (1/2/4/6/9/16 pages per sheet), paper/color/copies/scaling options, and zoom preview.

### Images
- **Images to PDF**: Convert each image (JPG, PNG, WebP) into its own PDF.
- **Merge Images**: Combine multiple images into a single multi-page PDF.
- **Stitch Images**: Join multiple images vertically into one long image.
- **Rotate and Flip Images**: Turn images left, right, or upside down, or mirror them. Photos keep their date, place, and colors.
- **Crop Images**: Draw a frame around the part to keep, in any shape or a fixed ratio, for one image or many.
- **Compress Images**: Shrink image file sizes while keeping visual clarity.
- **Format Conversion**: Convert images between PNG, JPG, WebP, GIF, and HEIC.

### Batch Renaming
- Rename files and folders with sequential numbering, prefix/suffix, search & replace (plain text or regex), timestamps, case transforms, extension edits, and cyclic swap safety (`A ⇄ B`).

### Local-First & Privacy
- **100% Local Processing for Core Operations**: PDF merging, splitting, compression, decryption, PPTX conversion (including text recognition), Markdown conversion, Office-to-PDF conversion, Chinese script conversion, image conversion, compression, rotation, cropping, and stitching are performed 100% locally on your device.
- **Zero Collection or Telemetry**: Clickra does not collect or transmit any personal information, telemetry, analytics data, or usage logs to external servers. Conversion history (`history.log`) and diagnostic logs (`logs/`) are stored strictly locally on your device.
- **Explicit Network Operations**: Only optional **PDF Translation** (`translate-pdf`), the optional **On-Demand LibreOffice Download** in Settings, and the one-time download of a **text recognition model** (about 27 MB; your documents are not uploaded) when a scanned PDF is first converted to PPTX connect to external services. On macOS and Linux, opening the main window also asks GitHub for the latest version number; you can turn this off in Settings. See [PRIVACY.md](PRIVACY.md) for details.

## Installation

> **Platform availability**: **Windows** has the full signed release (Desktop UI + Explorer right-click context menu). **macOS (Apple Silicon and Intel)** and **Linux (x64 and ARM64, GNOME)** have **unsigned Desktop UI previews** and the command-line tool (`Clickra.CLI`) on GitHub Releases.

### Recommended: Microsoft Store (auto-updates)
[![Microsoft Store Badge](https://developer.microsoft.com/en-us/store/badges/images/English_get-it-from-MS.png)](https://apps.microsoft.com/detail/9NGLBF6P1KLD)

### Cross-Platform .NET Global Tool (Windows, macOS, Linux)
Install the command-line tool from [nuget.org](https://www.nuget.org/packages/Clickra) with .NET 8 or newer, on Windows (x64), macOS (Apple Silicon), or Linux (x64):
```bash
dotnet tool install -g Clickra
```
Run `clickra --help` or `clickra --info` to get started.

### Desktop Preview (macOS & Linux — Unsigned)
Download the file for your computer from [GitHub Releases](https://github.com/Youchenjiang/Clickra/releases):

- **macOS 12 or newer** — `clickra-desktop-osx-arm64.dmg` for Apple Silicon, `clickra-desktop-osx-x64.dmg` for Intel:
  1. Open the `.dmg` file and drag **Clickra** onto **Applications**.
  2. Because this preview is not notarized with a paid Apple Developer certificate, macOS blocks the first launch:
     - Try opening Clickra from **Applications**; when the warning dialog says macOS cannot verify the developer, dismiss it.
     - Open **System Settings** → **Privacy & Security** → scroll to **Security** → click **Open Anyway** (available for about an hour after attempting to open the app), then authenticate with your Mac password.
- **Linux (GNOME; Ubuntu 24.04, Debian 13, Fedora 40, or newer)** — `clickra-desktop-linux-x64.AppImage` for most computers, `clickra-desktop-linux-arm64.AppImage` for ARM64:
  1. Move the file to a folder where it can stay, such as `~/Applications`. Clickra runs from this file, so there is nothing to extract or install.
  2. Right-click the file, open **Properties**, and turn on **Executable as Program** (or run `chmod +x clickra-desktop-linux-x64.AppImage`). Then double-click it.
  3. If nothing opens, install FUSE (`sudo apt install fuse3` on Ubuntu and Debian), which Linux needs to open AppImage files.
  4. After you move the file, open Clickra once so the right-click menu finds it again. To remove Clickra, turn off the right-click menu in **Settings** and delete the file.
- **Preview feature availability**:
  - **Available**: Compress PDF, Merge PDF, Split PDF (with page thumbnails and zoom preview), PDF → Images (PNG/JPG/WebP with missing-glyph detection), PDF → PPTX, PDF → Markdown, Print PDF (CUPS printers, paper/duplex capabilities, multi-up preview, and vector output), Unlock PDF, Translate PDF, Markdown → PDF, Markdown → Word, Word → Markdown, Simplified ↔ Traditional Chinese, Image → PDF, Merge Images, Stitch Images, Compress Images, Convert Image Format (JPEG/PNG/WebP/GIF/BMP inputs → PNG/JPG/WebP/GIF outputs; macOS also reads TIFF and HEIC/HEIF and saves HEIC where the system supports it), Batch Rename, Word / Excel / PPT → PDF when LibreOffice is installed, and right-click integration preview (macOS Finder **Services → Process with Clickra**; Linux file manager toggle in **Settings** for GNOME Files/Nautilus, Nemo, KDE Dolphin, and Thunar).
  - **Not available on Linux**: HEIC output and TIFF/HEIC/HEIF image inputs.

### Standalone CLI Binaries (NativeAOT)
The command-line tool is also available on [GitHub Releases](https://github.com/Youchenjiang/Clickra/releases) without a .NET installation:

- **Windows**: `clickra-cli-win-x64.zip`
- **macOS**: `clickra-cli-osx-arm64.tar.gz` (Apple Silicon) or `clickra-cli-osx-x64.tar.gz` (Intel)
- **Linux**: `clickra-cli-linux-x64.tar.gz` or `clickra-cli-linux-arm64.tar.gz`

Extract the archive and keep its files in one folder: the program needs the library files next to it, for example to read and write WebP images.

### Release MSIX Archive (GitHub Releases)
Each tagged release on [GitHub Releases](https://github.com/Youchenjiang/Clickra/releases) attaches `Clickra-store.msix` (a copy of the same package published to Microsoft Store, provided for verification and archival) alongside release notes. End users should install directly from Microsoft Store above rather than sideloading from GitHub Releases.

Clickra's signing policy and maintainer controls are documented in the [Code signing policy](docs/development/release/code_signing_policy.md).

### Uninstall
Open **Settings > Apps > Installed apps**, find **Clickra**, and choose **Uninstall**. The packaged Explorer integration is removed with the Clickra app package. Optional external software such as Microsoft Office or LibreOffice remains independently managed.

## Local Development

### Project Structure
Clickra consists of five projects: `Clickra.Core` (domain & processing engine), `Clickra.Desktop` (NativeAOT Avalonia UI), `Clickra.CLI` (cross-platform headless CLI), `ClickraLauncher` (NativeAOT entry router), and `ClickraShell` (NativeAOT Explorer context-menu COM server). See [docs/architecture/](docs/architecture/README.md).

### Requirements
- Windows 10 or 11
- .NET SDK 10
- Visual Studio with the C++ workload (for NativeAOT linking)

### Build
```bash
git clone https://github.com/Youchenjiang/Clickra.git
cd Clickra
powershell -File scripts/build_msix.ps1
```
> **Note**: Running `dotnet run` without `-r` defaults to universal `net8.0` (using text-layer PDF fallback). To run with the Windows built-in PDF engine and WIC decoders, pass `-r win-x64` (e.g. `dotnet run --project src/Clickra.Desktop/Clickra.Desktop.csproj -r win-x64`).

### Test
```bash
dotnet run --project tests/Clickra.Core.Tests/Clickra.Core.Tests.csproj -c Release
dotnet run --project tests/Clickra.Desktop.Tests/Clickra.Desktop.Tests.csproj -c Release
```

Full setup, coverage measurement, UI smoke checks, and Git workflow details: [local_build_notes.md](docs/development/local_build_notes.md)

## Contributing
Before opening a pull request, please see:
- [local_build_notes.md](docs/development/local_build_notes.md) — build, testing, packaging, and Git workflow
- [docs/development/release/release_guideline.md](docs/development/release/release_guideline.md) — versioning and release checklists
- [docs/development/shell/shell_extension_best_practices.md](docs/development/shell/shell_extension_best_practices.md) — COM and NativeAOT shell invariants
- [docs/development/shell/shell_diagnostic_guide.md](docs/development/shell/shell_diagnostic_guide.md) — shell extension logging and diagnostics
- [docs/architecture/](docs/architecture/README.md) — system architecture and layered diagrams
