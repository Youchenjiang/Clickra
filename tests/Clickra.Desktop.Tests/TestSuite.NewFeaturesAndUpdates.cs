using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Modules.Sys.Updates.Application;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    private const string NewerVersion = "99.1.0";
    private const string VersionWithoutMarks = "4.6.0";

    public static void RegisterNewFeaturesAndUpdatesTests(TestRunner runner)
    {
        runner.Run("New marks: an update marks its cards until the feature is started", TestMarkStaysUntilStarted);
        runner.Run("New marks: the mark sits in the corner of its card and changes no size", TestMarkKeepsTheCardSize);
        runner.Run("Newer version: only macOS and Linux look for one, and Settings turns it off", TestUpdateHintWhereItIsNeeded);
        runner.Run("Newer version: the hint in the top row opens the download page", TestUpdateHintOpensTheDownloadPage);
        runner.Run("Newer version: Settings links to the changes in a language people can read", TestChangesLink);
    }

    private static void TestMarkStaysUntilStarted() => RunWithPictures(directory => RunOnUiThread(async ct =>
    {
        string picture = SavePicture(directory, FirstPicture, 40, 20);
        SettingsController.LastOpenedVersion = VersionWithoutMarks;
        var main = new MainWindowViewModel(null, ServicesOn(DesktopPlatform.Windows, new FakeReleases(null)));
        main.Convert.AddFiles([picture]); // files given at start-up arrive before the window is on screen
        Assert.Equal("", MarkedCards(main.Convert));
        main.OnWindowOpened();
        Assert.Equal("img-crop, rotate-right", MarkedCards(main.Convert));

        ActionItemViewModel crop = main.Convert.AvailableActions.Single(a => a.Command == "img-crop");
        ActionItemViewModel stitch = main.Convert.AvailableActions.First(a => !a.IsNew);
        Assert.True(crop.SpokenName.Length > crop.Name.Length && stitch.SpokenName == stitch.Name, "Only a marked card says that it is new.");

        SelectCommand(main.Convert, RotateCard);
        main.Convert.BackToCatalog();
        Assert.Equal("img-crop, rotate-right", MarkedCards(main.Convert)); // looking at the options is not using it

        SelectCommand(main.Convert, RotateCard);
        await main.Convert.StartConversionAsync();
        await WaitUntilAsync(() => main.Convert.QueueItems[0].IsCompleted, ct);
        main.Convert.AddFiles([picture]);
        Assert.Equal("img-crop", MarkedCards(main.Convert));
    }));

    private static void TestMarkKeepsTheCardSize() => RunWithPictures(directory => RunOnUiThread(_ =>
    {
        SettingsController.LastOpenedVersion = VersionWithoutMarks;
        var main = new MainWindowViewModel(null, ServicesOn(DesktopPlatform.Windows, new FakeReleases(null)));
        var window = new MainWindow { DataContext = main };
        window.Show();
        try
        {
            main.Convert.AddFiles([SavePicture(directory, FirstPicture, 40, 20)]);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            List<Button> cards = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("catalogCard")).ToList();
            Assert.Equal(main.Convert.AvailableActions.Count, cards.Count);
            Assert.Equal(1, cards.Select(c => c.Bounds.Height).Distinct().Count());
            foreach (Button card in cards)
            {
                Border mark = card.GetVisualParent()!.GetVisualChildren().OfType<Border>().Single();
                Assert.Equal(((ActionItemViewModel)card.DataContext!).IsNew, mark.IsVisible);
                if (!mark.IsVisible) continue;
                Assert.True(card.Bounds.Contains(mark.Bounds) && mark.Bounds.Center.X > card.Bounds.Center.X && mark.Bounds.Center.Y < card.Bounds.Center.Y,
                    $"The mark {mark.Bounds} must be in the top right corner of the card {card.Bounds}.");
            }
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    }));

    private static void TestUpdateHintWhereItIsNeeded()
    {
        foreach ((DesktopPlatform platform, bool needed) in new[]
                 {
                     (DesktopPlatform.Windows, false), (DesktopPlatform.MacOS, true), (DesktopPlatform.Linux, true), (DesktopPlatform.Other, false),
                 })
        {
            var releases = new FakeReleases(NewerVersion);
            var main = new MainWindowViewModel(null, ServicesOn(platform, releases));
            main.OnWindowOpened();
            Assert.Equal(needed, main.Update.IsVisible);
            Assert.Equal(needed, main.Settings.ShowsUpdateCheck);
            Assert.Equal(needed ? 1 : 0, releases.Asked.Count);
            if (!needed) continue;

            Assert.Equal(ExternalOpen.AppVersion, releases.Asked[0]);
            Assert.True(main.Update.Text.Contains(NewerVersion, StringComparison.Ordinal), "The hint names the version.");
            var changed = new List<string?>();
            ((INotifyPropertyChanged)main.Update).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            main.Settings.CheckForUpdates = false;
            Assert.True(!main.Update.IsVisible && changed.Contains(nameof(UpdateHintViewModel.IsVisible)), "Turning it off takes the hint away at once.");
            main.OnWindowOpened();
            Assert.Equal(1, releases.Asked.Count);
            main.Settings.CheckForUpdates = true;
            Assert.True(main.Update.IsVisible && releases.Asked.Count == 2, "Turning it on looks again.");
        }

        var upToDate = new MainWindowViewModel(null, ServicesOn(DesktopPlatform.Linux, new FakeReleases(null)));
        upToDate.OnWindowOpened();
        Assert.True(!upToDate.Update.IsVisible && upToDate.Update.Text.Length == 0, "Without a newer version there is nothing to say.");
    }

    private static void TestUpdateHintOpensTheDownloadPage() => RunOnUiThread(_ =>
    {
        var opener = new RecordingOpener();
        var main = new MainWindowViewModel(null, ServicesOn(DesktopPlatform.MacOS, new FakeReleases(NewerVersion)) with { External = opener });
        var window = new MainWindow { DataContext = main };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Button link = window.FindControl<Button>("UpdateLink")!;
            Assert.True(link.IsVisible && link.Bounds.Width > 0, "The hint must be on screen.");
            Visual lastTab = window.GetVisualDescendants().OfType<RadioButton>().Last(tab => tab.Classes.Contains("tab"));
            double tabsEnd = (lastTab.TranslatePoint(new Point(lastTab.Bounds.Width, 0), window) ?? default).X;
            double linkStart = (link.TranslatePoint(default, window) ?? default).X;
            Assert.True(linkStart > tabsEnd && linkStart + link.Bounds.Width <= window.Bounds.Width, "The hint must be at the right end of the top row.");

            link.Command!.Execute(null);
            Assert.Equal((false, ReleaseCheck.LatestReleaseUrl), opener.Calls.Single());
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    private static void TestChangesLink()
    {
        var opener = new RecordingOpener();
        new SettingsViewModel(new DesktopServices { External = opener }).OpenChanges();
        Assert.Equal((false, ExternalOpen.GetChangesPage(L10n.Strings.Language)), opener.Calls.Single());

        Assert.Equal(ExternalOpen.RepositoryUrl + "/blob/main/CHANGELOG.md", ExternalOpen.GetChangesPage("zh-TW"));
        Assert.Equal(ExternalOpen.GetChangesPage("zh-TW"), ExternalOpen.GetChangesPage("zh-CN"));
        foreach (string language in new[] { "en-US", "ja-JP", "ko-KR" })
            Assert.Equal(ExternalOpen.RepositoryUrl + "/releases", ExternalOpen.GetChangesPage(language));
    }

    private static DesktopServices ServicesOn(DesktopPlatform platform, IReleaseCheck releases) =>
        new() { Platform = platform, Releases = releases, External = new RecordingOpener() };

    private static string MarkedCards(ConvertViewModel convert) =>
        string.Join(", ", convert.AvailableActions.Where(a => a.IsNew).Select(a => a.Command).Order(StringComparer.Ordinal));

    /// <summary>Answers without going online and remembers for which version it was asked.</summary>
    private sealed class FakeReleases(string? newer) : IReleaseCheck
    {
        public List<string> Asked { get; } = [];

        public Task<string?> FindNewerAsync(string version)
        {
            Asked.Add(version);
            return Task.FromResult(newer);
        }
    }
}
