using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Clickra.Core.Modules.Pdf.Print.Application;
using Clickra.Core.Modules.Pdf.Print.Ports;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    private const string PrintPdfCommand = "print-pdf";
    private const string OfficePrinter = "Office Laser";
    private const string HomePrinter = "Home Inkjet";
    private const string CardPaper = "Card 100x150";

    public static void RegisterPrinterStateTests(TestRunner runner)
    {
        runner.Run("Printer state: a computer without a printer cannot start printing and says why", TestNoPrinterBlocksPrinting);
        runner.Run("Printer state: a failing print service counts as no printer", TestFailingPrintServiceCountsAsNoPrinter);
        runner.Run("Printer state: printing waits while the printers are being looked up", TestPrintingWaitsForPrinterLookup);
        runner.Run("Printer state: the saved printer wins over the default one while it is installed", TestSavedPrinterWinsWhileInstalled);
        runner.Run("Printer state: a one-sided printer switches double-sided printing off", TestOneSidedPrinterTurnsDuplexOff);
        runner.Run("Printer state: Settings lists the installed printers, or only the default choice", TestSettingsPrinterChoices);
    }

    private static void TestNoPrinterBlocksPrinting() => WithDefaultPrintSettings(() => RunOnUiThread(_ =>
    {
        ActionOptionsViewModel options = OpenPrintOptions(new FakePrinters());

        Assert.True(!options.HasPrinters, "Without a printer HasPrinters must be false.");
        Assert.True(!options.IsReady, "Without a printer the start button must stay off.");
        Assert.Equal(Strings.T("ui_print_cant_find_the_printer"), options.BlockingText);
        Assert.Equal(-1, options.PrinterIndex);
        Assert.True(!options.CanDuplex, "Without a printer double-sided printing must be off.");
        Assert.True(!options.ShowSaveDefault, "Without a printer there are no settings to save.");
        return Task.CompletedTask;
    }));

    private static void TestFailingPrintServiceCountsAsNoPrinter() => WithDefaultPrintSettings(() => RunOnUiThread(async ct =>
    {
        ActionOptionsViewModel options = OpenPrintOptions(new FakePrinters
        {
            HasCache = false,
            Lookup = () => throw new InvalidOperationException("The print service is not running."),
        });
        await WaitUntilAsync(() => !options.IsLoadingPrinters, ct);

        Assert.True(!options.HasPrinters && !options.IsReady, "A failing print service must leave printing off.");
        Assert.Equal(Strings.T("ui_print_cant_find_the_printer"), options.BlockingText);
    }));

    private static void TestPrintingWaitsForPrinterLookup() => WithDefaultPrintSettings(() => RunOnUiThread(async ct =>
    {
        var lookup = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        ActionOptionsViewModel options = OpenPrintOptions(new FakePrinters
        {
            HasCache = false,
            Lookup = () => lookup.Task.GetAwaiter().GetResult(),
            Default = OfficePrinter,
        });

        Assert.True(options.IsLoadingPrinters && options.HasPrinters, "The list must show that it is still looking.");
        Assert.True(!options.IsReady, "Printing must wait for the printer list.");
        Assert.Equal(Strings.T("ui_print_searching_printers"), options.BlockingText);

        lookup.SetResult([HomePrinter, OfficePrinter]);
        await WaitUntilAsync(() => !options.IsLoadingPrinters, ct);

        Assert.True(options.IsReady, "Printing must be possible once the printers are known.");
        Assert.Equal(OfficePrinter, options.Printers[options.PrinterIndex]);
    }));

    private static void TestSavedPrinterWinsWhileInstalled() => WithDefaultPrintSettings(() => RunOnUiThread(_ =>
    {
        var printers = new FakePrinters { Lookup = () => [OfficePrinter, HomePrinter], Default = OfficePrinter };

        SettingsController.PrintPrinter = HomePrinter;
        ActionOptionsViewModel saved = OpenPrintOptions(printers);
        Assert.Equal(HomePrinter, saved.Printers[saved.PrinterIndex]);
        Assert.Equal(HomePrinter, saved.Build()[PrintPdfOptions.PrinterNameKey]);

        SettingsController.PrintPrinter = "Printer that was removed";
        ActionOptionsViewModel removed = OpenPrintOptions(printers);
        Assert.Equal(OfficePrinter, removed.Printers[removed.PrinterIndex]);
        return Task.CompletedTask;
    }));

    private static void TestOneSidedPrinterTurnsDuplexOff() => WithDefaultPrintSettings(() => RunOnUiThread(_ =>
    {
        SettingsController.PrintDuplex = nameof(PrintDuplexMode.DuplexLongEdge);
        ActionOptionsViewModel options = OpenPrintOptions(new FakePrinters
        {
            Lookup = () => [OfficePrinter, HomePrinter],
            Default = OfficePrinter,
            TwoSided = [OfficePrinter],
            PaperSizes = name => name == HomePrinter ? [CardPaper] : ["A4", "A3"],
        });

        Assert.True(options.CanDuplex, "The office printer prints on both sides.");
        Assert.Equal((int)PrintDuplexMode.DuplexLongEdge, options.DuplexIndex);
        Assert.True(options.PaperSizes.Contains("A3"), "The paper list must come from the chosen printer.");

        options.PrinterIndex = 1;

        Assert.True(!options.CanDuplex, "The home printer prints on one side only.");
        Assert.Equal((int)PrintDuplexMode.Simplex, options.DuplexIndex);
        Assert.True(options.PaperSizes.Contains(CardPaper) && !options.PaperSizes.Contains("A3"),
            "Changing the printer must change the paper list.");
        return Task.CompletedTask;
    }));

    private static void TestSettingsPrinterChoices() => WithDefaultPrintSettings(() => RunOnUiThread(_ =>
    {
        var none = new SettingsViewModel(new DesktopServices { Printers = new FakePrinters() });
        Assert.Equal(1, none.PrinterChoices.Count);

        var failing = new SettingsViewModel(new DesktopServices
        {
            Printers = new FakePrinters { Lookup = () => throw new InvalidOperationException("The print service is not running.") },
        });
        Assert.Equal(1, failing.PrinterChoices.Count);

        var settings = new SettingsViewModel(new DesktopServices { Printers = new FakePrinters { Lookup = () => [OfficePrinter, HomePrinter] } });
        Assert.Equal(3, settings.PrinterChoices.Count);
        settings.PrintPrinterIndex = 2;
        Assert.Equal(HomePrinter, SettingsController.PrintPrinter);
        Assert.Equal(2, settings.PrintPrinterIndex);
        return Task.CompletedTask;
    }));

    private static ActionOptionsViewModel OpenPrintOptions(IPrinterDiscoveryService printers)
    {
        var options = new ActionOptionsViewModel(printers);
        options.Reset(PrintPdfCommand);
        return options;
    }

    private static void WithDefaultPrintSettings(Action test)
    {
        string printer = SettingsController.PrintPrinter;
        string duplex = SettingsController.PrintDuplex;
        string paper = SettingsController.PrintPaper;
        try
        {
            SettingsController.PrintPrinter = "";
            SettingsController.PrintDuplex = nameof(PrintDuplexMode.Simplex);
            SettingsController.PrintPaper = "";
            test();
        }
        finally
        {
            SettingsController.PrintPrinter = printer;
            SettingsController.PrintDuplex = duplex;
            SettingsController.PrintPaper = paper;
        }
    }

    /// <summary>The printers of an imaginary computer; none unless a test adds them.</summary>
    private sealed class FakePrinters : IPrinterDiscoveryService
    {
        public bool HasCache { get; init; } = true;
        public Func<IReadOnlyList<string>> Lookup { get; init; } = () => [];
        public string? Default { get; init; }
        public IReadOnlyList<string> TwoSided { get; init; } = [];
        public Func<string?, IReadOnlyList<string>> PaperSizes { get; init; } = _ => [];

        public IReadOnlyList<string> GetInstalledPrinters() => Lookup();
        public string? GetDefaultPrinter() => Default;
        public bool IsPrinterInstalled(string printerName) => Lookup().Contains(printerName);
        public IReadOnlyList<string> GetSupportedPaperSizes(string? printerName = null) => PaperSizes(printerName);
        public bool CanDuplex(string? printerName = null) => printerName is not null && TwoSided.Contains(printerName);
    }
}
