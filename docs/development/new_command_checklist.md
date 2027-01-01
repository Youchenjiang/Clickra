# New Convert Command End-to-End Wiring Checklist

When introducing a new conversion capability or command into Clickra, follow this 7-stage lifecycle to ensure end-to-end completeness, architectural compliance, and 100% test guard coverage.

---

## 1. Core Module Implementation (`Clickra.Core/Modules/<Module>/`)

- [ ] **Application Layer**: Create `Application/<Command>UseCase.cs` inheriting from `PerFileConversionUseCaseBase` or `SingleOutputConversionUseCaseBase`.
  - Declare a public constant `public const string CommandName = "<command-id>";`.
- [ ] **Processing Layer**: Create `Processing/<Command>Processor.cs` inheriting from `SingleFileProcessorBase` or `MultiFileProcessorBase`.
  - Implement conversion logic with cancellation and progress reporting.
- [ ] **Unit Tests**: Add unit tests in `tests/Clickra.Core.Tests/TestSuite.<Module>.cs`.

---

## 2. Central Use Case Registration (`Clickra.Core/Application/`)

- [ ] Register the new use case in `src/Clickra.Core/Application/ConversionUseCases.cs`:
  - Add instance to `Registry` in `ConversionUseCases`.
  - Verify `ConversionUseCases.TryGet(command, ...)` and `ConversionUseCases.Commands` include the new command ID.

---

## 3. Shared Metadata & Visual Governance (`src/Shared/`)

- [ ] In `src/Shared/ConvertCommandMetadata.cs`:
  - Register the command in `Commands` with source file type, valid extensions, minimum files, and localization label key.
  - **Color Governance Policy**: Verify the command's color strictly derives from its source input file type (`Word`, `Excel`, `PowerPoint`, `Markdown`, `Image`, or `PDF`). Never define ad-hoc target output colors.

---

## 4. CLI & Desktop UI Adapters (`src/Clickra.CLI/` & `src/Clickra.Desktop/`)

- [ ] **CLI Dispatch**:
  - `src/Clickra.CLI/Cli/ClickraCli.cs`: Wire into the appropriate `Dispatch<Type>Command` branch (`DispatchPdfCommand`, `DispatchImageCommand`, etc.) using `ConversionUseCases`.
- [ ] **Desktop UI (`Clickra.Desktop`)**:
  - `src/Clickra.Desktop/ViewModels/ConvertActionCatalog.cs`: Add action item with matching `<command-id>`, localized title/tooltip/feature keys, and geometry.
  - `src/Clickra.Core/Modules/Sys/Updates/Application/NewFeatureCatalog.cs`: List the new card with the version that releases it, so the card carries the small "new" mark after the update ([whats_new_hints_plan.md](../specs/whats_new_hints_plan.md)). Set the version when it is decided; a guard fails when the card is missing or names a later version.
  - `src/Clickra.Desktop/ViewModels/ActionOptionsViewModel.cs` (and `CompactProgressViewModel.cs` if right-click options apply): Wire command options and execution parameters.
  - `tests/Clickra.Desktop.Tests/`: Add headless behavioral tests for the new action and options.

---

## 5. Shell Extension & MSIX Packaging Assets

- [ ] **Explorer Context Menu (`ClickraShell`)**:
  - `src/ClickraShell/ComMethods.cs`: Add command string to `SubArgs`, label key to `MenuKeys`, and icon filename to `IconFiles` (if exposed in Explorer right-click menu).
- [ ] **Localization Strings**:
  - Add menu and UI translations across all 5 supported languages (`en-US`, `zh-TW`, `zh-CN`, `ja-JP`, `ko-KR`) in `src/Clickra.Core/Resources/Locales/*.json` and `Clickra.Desktop` localization resources, following `docs/specs/ui_writing_guide.md`.
- [ ] **Icon Assets**:
  - Place feature/menu icons under `assets/features/` / `packaging/msix/Layout/menu-<command-id>.ico` and run `pwsh scripts/verify_icon_assets.ps1`.

---

## 6. Architecture Guard & Coverage Verification

Run the full local test suites and coverage gate:
```powershell
dotnet run --project tests/Clickra.Core.Tests/Clickra.Core.Tests.csproj -c Release
dotnet run --project tests/Clickra.Desktop.Tests/Clickra.Desktop.Tests.csproj -c Release
powershell -ExecutionPolicy Bypass -File scripts/measure_coverage.ps1 -Configuration Release -CheckThresholds
```
Verify all guards pass:
1. `Convert execution: every ConvertCommandMetadata command is covered in ConversionUseCases`
2. `Shell menu: commands reconcile with ConvertCommandRegistry metadata`
3. `Convert registry: every command label key is declared and translated in all 5 languages`
4. `Color governance: every command tag color strictly adheres to input source file policy`
5. `Icon verification`: `pwsh scripts/verify_icon_assets.ps1`

---

## 7. Documentation & Testing Status Sync

- [ ] **Testing Status**:
  - Update [docs/development/testing_status.md](testing_status.md) whenever adding new features/screens, fixing a bug (record or close gaps), or raising CI coverage thresholds.
- [ ] **Roadmap Synchronization**:
  - Check `docs/ROADMAP.md` for the corresponding milestone ID and update its status.
- [ ] **Product Documentation**:
  - Update `README.md` and `README.zh-TW.md` feature lists to include the new command and supported formats.
- [ ] **Architecture Records**:
  - Update `docs/architecture/spec/clickra_architecture.md` if a new module was introduced under `src/Clickra.Core/Modules/`.
