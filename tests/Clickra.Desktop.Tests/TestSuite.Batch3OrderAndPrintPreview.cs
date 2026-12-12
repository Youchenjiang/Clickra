using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Threading;
using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Print.Application;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    public static void RegisterBatch3OrderAndPrintPreviewTests(TestRunner runner)
    {
        runner.Run("Batch 3 workspace: OrderWorkspaceViewModel sorts, moves, reverses, and builds options", TestOrderWorkspaceViewModelOperations);
        runner.Run("Batch 3 preview: PrintPreviewViewModel switches files, recalculates sheets, and zooms", TestPrintPreviewMultiFileAndLayout);
    }

    private static void TestOrderWorkspaceViewModelOperations()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b3_order_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string fAlpha = CreateValidPdf(Path.Combine(dir, "alpha.pdf"), pages: 1);
            string fBeta = CreateValidPdf(Path.Combine(dir, "beta.pdf"), pages: 1);
            string fGamma = CreateValidPdf(Path.Combine(dir, "gamma.pdf"), pages: 1);

            var order = new OrderWorkspaceViewModel();
            order.SetFiles("merge-pdf", [fGamma, fAlpha, fBeta]);
            Assert.Equal(".pdf", order.OutputExtension);
            Assert.Equal(3, order.Items.Count);
            Assert.True(order.HasOutputName && order.Title.Length > 0 && order.CountText.Length > 0,
                "OrderWorkspaceViewModel must expose title, count, and default output name.");

            // Move item up/down
            OrderItemViewModel secondItem = order.Items[1];
            order.MoveUp(secondItem);
            Assert.Equal(fAlpha, order.GetOrderedFiles()[0]);
            order.MoveDown(secondItem);
            Assert.Equal(fAlpha, order.GetOrderedFiles()[1]);

            // Reverse
            order.Reverse();
            Assert.Equal(fBeta, order.GetOrderedFiles()[0]);

            // Sort by name ascending (SortIndex = 0)
            order.SortIndex = 0;
            IReadOnlyList<string> sorted = order.GetOrderedFiles();
            Assert.Equal(fAlpha, sorted[0]);
            Assert.Equal(fBeta, sorted[1]);
            Assert.Equal(fGamma, sorted[2]);

            // OutputName & BuildOptions
            order.OutputName = "CombinedReport";
            Dictionary<string, object> opts = order.BuildOptions();
            Assert.Equal("CombinedReport", opts[SingleOutputConversionUseCaseBase.OutputNameOptionKey]?.ToString());

            // img-stitch mode
            order.SetFiles("img-stitch", [fAlpha, fBeta]);
            Assert.Equal(".png", order.OutputExtension);
        }
        finally
        {
            TryDeleteDir(dir);
        }
    }

    private static void TestPrintPreviewMultiFileAndLayout()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b3_ppv_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string pdf1 = CreateValidPdf(Path.Combine(dir, "doc1.pdf"), pages: 4);
        string pdf2 = CreateValidPdf(Path.Combine(dir, "doc2.pdf"), pages: 2);

        try
        {
            RunOnUiThread(async ct =>
            {
                var options = new ActionOptionsViewModel();
                options.Reset("print-pdf");
                var preview = new PrintPreviewViewModel();
                try
                {
                    preview.Update([pdf1, pdf2], options);
                    await WaitUntilAsync(() => preview.FileCount == 2 && preview.SheetCount == 4, ct);

                    Assert.True(preview.HasMultipleFiles && preview.CanNextFile && !preview.CanPreviousFile,
                        "Multi-file preview must start on file 0 with NextFile enabled.");
                    Assert.True(preview.FileIndicatorText.Length > 0 && preview.FileDetailsText.Length > 0,
                        "File indicator and details text must be populated.");

                    // Switch to file 2 and back
                    preview.NextFile();
                    Assert.Equal(1, preview.CurrentFileIndex);
                    Assert.Equal(2, preview.SheetCount);
                    Assert.True(preview.CanPreviousFile && !preview.CanNextFile,
                        "On file 2, PreviousFile must be enabled and NextFile disabled.");
                    preview.PreviousFile();
                    Assert.Equal(0, preview.CurrentFileIndex);

                    // 2 pages per sheet + page range 1-2 + landscape -> 1 sheet (ignoring range would yield 2 sheets)
                    options.PagesPerSheetIndex = 1; // 2-up
                    options.PrintPages = "1-2";
                    options.OrientationIndex = (int)PrintOrientation.Landscape;
                    preview.Update([pdf1, pdf2], options);
                    await WaitUntilAsync(() => preview.SheetCount == 1 && preview.CurrentSheet?.Landscape == true, ct);
                    Assert.Equal(1, preview.SheetCount);
                    Assert.Equal(2, preview.CurrentFile!.SelectedPagesCount);
                    Assert.True(preview.CurrentSheet!.Landscape, "Landscape orientation must update PrintSheetViewModel.Landscape.");

                    // Open zoom preview, exercise Retina viewport + zoom stepping, and close
                    preview.OpenZoom();
                    Assert.True(preview.IsPreviewOpen, "OpenZoom must open Zoom.");
                    preview.Zoom.SetViewport(900, 700, 2.0);
                    Assert.True(preview.Zoom.NeededRenderWidth >= preview.Zoom.PageWidth * 1.9,
                        "NeededRenderWidth must account for 2x RenderScaling.");
                    preview.Zoom.SetZoom(2.0);
                    Assert.Equal("200%", preview.Zoom.ZoomText);
                    preview.Zoom.ZoomIn();
                    Assert.True(preview.Zoom.PageWidth > 1, "ZoomIn must keep PageWidth positive.");
                    preview.Zoom.ZoomOut();
                    preview.Zoom.ToggleFit();
                    preview.Zoom.SetViewport(1000, 750, 1.5);
                    _ = preview.Zoom.ZoomScrollHint;
                    _ = preview.Zoom.ZoomInTooltip;
                    _ = preview.Zoom.ZoomOutTooltip;
                    preview.Zoom.Next();
                    preview.Zoom.Previous();
                    preview.Zoom.Close();
                    Assert.True(!preview.IsPreviewOpen, "Zoom.Close must close PrintPreview zoom.");
                }
                finally
                {
                    preview.Update([], options);
                    Dispatcher.UIThread.RunJobs();
                }
            });
        }
        finally
        {
            TryDeleteDir(dir);
        }
    }
}
