# Clickra

Clickra converts and processes documents, PDFs and images from the command line. The files stay on your computer.

It runs on Windows (x64), macOS (Apple Silicon) and Linux (x64) with .NET 8 or newer.

## Install

```bash
dotnet tool install -g Clickra
```

To update it later, run `dotnet tool update -g Clickra`.

## Examples

```bash
clickra pdf2md paper.pdf
clickra pdf2pptx slides.pdf
clickra md2word report.md
clickra merge-pdf first.pdf second.pdf
clickra compress-pdf --level balanced scan.pdf
clickra img-to-webp photo.png
```

The result is saved next to the original file, or in the folder you name with `--out-dir`. Run `clickra --help` for every command.

## Good to know

- Word, Excel and PowerPoint files become PDF only when Microsoft Office (on Windows) or LibreOffice is installed.
- `translate-pdf` sends the text of the PDF to a translation service.
- `pdf2pptx` downloads a text recognition model (about 27 MB) the first time it gets a scanned PDF. Your document is not uploaded.

- On Windows, WebP pictures and text recognition need the Microsoft Visual C++ runtime, which most computers already have.

## More

- [Source code and full documentation](https://github.com/Youchenjiang/Clickra)
- [說明（繁體中文）](https://github.com/Youchenjiang/Clickra/blob/main/README.zh-TW.md)
- [Report a problem](https://github.com/Youchenjiang/Clickra/issues)
- [Privacy](https://github.com/Youchenjiang/Clickra/blob/main/PRIVACY.md)
