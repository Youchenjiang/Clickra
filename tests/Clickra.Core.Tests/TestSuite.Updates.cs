using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Modules.Sys.Updates.Application;

namespace Clickra.Core.Tests;

/// <summary>The "new" marks on the cards of the main window, and the check for a newer version.</summary>
static partial class TestSuite
{
    private const string MarkedCard = "card-b";
    private const string SecondMarkedCard = "card-c";
    private const string VersionBefore = "1.1.0";
    private const string VersionWithMarks = "1.2.0";
    private const string NoNewerVersion = "none";
    private const string InstalledVersion = "4.9.0";

    private static readonly DateTime FirstDay = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly NewFeature[] SampleFeatures =
    [
        new("card-a", VersionBefore),
        new(MarkedCard, VersionWithMarks, MarkedCard, "card-b-other-way"),
        new(SecondMarkedCard, "1.3.0"),
    ];

    public static void RegisterUpdateTests(TestRunner runner)
    {
        runner.Run("New marks: a fresh installation marks nothing, also when the right-click menu came first", TestFreshInstallMarksNothing);
        runner.Run("New marks: an update marks what it added, over skipped versions too", TestUpdateMarksWhatItAdded);
        runner.Run("New marks: people from before the marks see every listed feature", TestUpdateFromBeforeTheMarks);
        runner.Run("New marks: a mark goes away after two weeks or a wrong clock", TestMarksExpire);
        runner.Run("New marks: a mark goes away once the feature was used, here or in the right-click menu", TestMarksGoAfterUse);
        runner.RunGuard("New marks: every card is listed as new or was there before the marks", TestEveryCardIsListed);
        runner.Run("Newer version: GitHub's forward names the newest release", TestReleaseCheckReadsTheForward);
        runner.Run("Newer version: no answer means no hint", TestReleaseCheckWithoutAnswer);
    }

    private static void TestFreshInstallMarksNothing() => WithUpdateSettings(() =>
    {
        File.Delete(ClickraStorage.GetSettingsFilePath());
        ClickraStorage.ClearHistory();
        ClickraStorage.ReloadSettings();

        NewFeatureMarks.NoteFirstStart(VersionWithMarks);
        AppendUse("card-a"); // used from the right-click menu before the main window ever opened
        var marks = MarksAt(FirstDay);
        marks.Open(VersionWithMarks);
        AssertMarked(marks);
        Assert.Equal(VersionWithMarks, SettingsController.LastOpenedVersion);
    });

    private static void TestUpdateMarksWhatItAdded() => WithUpdateSettings(() =>
    {
        SettingsController.LastOpenedVersion = VersionBefore;
        var marks = MarksAt(FirstDay);
        marks.Open(VersionWithMarks);
        AssertMarked(marks, MarkedCard);

        marks.Open(VersionWithMarks);
        AssertMarked(marks, MarkedCard);

        SettingsController.NewFeatureMarks = "";
        SettingsController.LastOpenedVersion = VersionBefore;
        marks.Open("1.4.0"); // 1.2 and 1.3 were skipped
        AssertMarked(marks, MarkedCard, SecondMarkedCard);

        marks.Open(VersionWithMarks); // an older version opened afterwards adds nothing and is not remembered
        Assert.Equal("1.4.0", SettingsController.LastOpenedVersion);
    });

    private static void TestUpdateFromBeforeTheMarks() => WithUpdateSettings(() =>
    {
        SettingsController.LastOpenedVersion = "";
        SettingsController.CheckForUpdates = true; // there are settings, so this is not a fresh installation
        Assert.True(StoragePathController.HasUserData(), "Saved settings must count as user data.");
        var marks = MarksAt(FirstDay);
        marks.Open(VersionWithMarks);
        AssertMarked(marks, "card-a", MarkedCard);
    });

    private static void TestMarksExpire() => WithUpdateSettings(() =>
    {
        var start = FirstDay.AddHours(23);
        SettingsController.LastOpenedVersion = VersionBefore;
        MarksAt(start).Open(VersionWithMarks);

        AssertMarked(MarksAt(start.AddDays(13)), MarkedCard);
        AssertMarked(MarksAt(start.AddDays(14)));
        AssertMarked(MarksAt(start.AddDays(-1)));

        SettingsController.NewFeatureMarks = "card-b,card-c:soon,:,card-b:2027-01-01:1";
        AssertMarked(MarksAt(start));
    });

    private static void TestMarksGoAfterUse() => WithUpdateSettings(() =>
    {
        SettingsController.LastOpenedVersion = VersionBefore;
        var marks = MarksAt(FirstDay);
        marks.Open("1.3.0");
        AssertMarked(marks, MarkedCard, SecondMarkedCard);

        marks.MarkUsed(SecondMarkedCard);
        AssertMarked(marks, MarkedCard);

        AppendUse("card-b-other-way"); // the right-click menu lists each way by itself
        marks.Refresh();
        AssertMarked(marks);

        ClickraStorage.ClearHistory();
        SettingsController.LastOpenedVersion = VersionBefore;
        marks.Open(VersionWithMarks);
        marks.MarkUsed("card-b-other-way");
        AssertMarked(marks);
    });

    /// <summary>
    /// A new card needs a decision: list it in NewFeatureCatalog with the version that releases it. Only the cards that
    /// were there before the marks are exempt, so this list never grows.
    /// </summary>
    private static void TestEveryCardIsListed()
    {
        string[] olderThanTheMarks =
        [
            "compress-pdf", "merge-pdf", "split-pdf", "pdf2img", "translate-pdf", "decrypt-pdf", "print-pdf",
            "word2pdf", "excel2pdf", "ppt2pdf", "md2pdf", "md2word", "img2pdf", "img-merge", "img-stitch",
            "img-compress", "img-to-png", "batch-rename",
        ];
        string[] listed = NewFeatureCatalog.All.Select(f => f.Card).ToArray();
        string[] expected = PlatformCapabilityCatalog.AllCatalogCommands.Except(olderThanTheMarks).Order(StringComparer.Ordinal).ToArray();
        Assert.True(expected.SequenceEqual(listed.Order(StringComparer.Ordinal)),
            "NewFeatureCatalog must list exactly the cards added since 4.3. Missing or extra: " +
            string.Join(", ", expected.Except(listed).Concat(listed.Except(expected))));

        Version current = ReleaseVersion.Parse(typeof(NewFeatureCatalog).Assembly.GetName().Version?.ToString()) ?? new Version();
        string[] early = NewFeatureCatalog.All.Where(f => f.AddedIn > current).Select(f => f.Card).ToArray();
        Assert.True(early.Length == 0,
            $"These features name a version after {ReleaseVersion.Format(current)}, so nobody would see their mark: {string.Join(", ", early)}");
        Assert.True(NewFeatureCatalog.All.All(f => f.Commands.Contains(f.Card)), "Using a card's own command must count as using it.");
    }

    private static void TestReleaseCheckReadsTheForward()
    {
        HttpRequestMessage? asked = null;
        string Ask(string current, string? location) => new ReleaseCheck(() => new ForwardAnswer(request =>
        {
            asked = request;
            var answer = new HttpResponseMessage(HttpStatusCode.Found);
            if (location is not null) answer.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
            return answer;
        })).FindNewerAsync(current).GetAwaiter().GetResult() ?? NoNewerVersion;

        const string newest = "https://github.com/Youchenjiang/Clickra/releases/tag/v4.10.0.0";
        Assert.Equal("4.10.0", Ask(InstalledVersion, newest));
        Assert.Equal(NoNewerVersion, Ask("4.10.0", newest));
        Assert.Equal(NoNewerVersion, Ask("4.11.0", newest));
        Assert.Equal(NoNewerVersion, Ask(InstalledVersion, "https://github.com/Youchenjiang/Clickra/releases"));
        Assert.Equal(NoNewerVersion, Ask(InstalledVersion, null));

        Assert.Equal("HEAD", asked!.Method.Method);
        Assert.Equal(ReleaseCheck.LatestReleaseUrl, asked.RequestUri!.AbsoluteUri);
        Assert.Equal("Clickra", asked.Headers.UserAgent.ToString());
        Assert.Equal(1, asked.Headers.Count());
    }

    private static void TestReleaseCheckWithoutAnswer()
    {
        foreach (Exception failure in new Exception[] { new HttpRequestException("offline"), new TaskCanceledException("too slow") })
        {
            string? found = new ReleaseCheck(() => new ForwardAnswer(_ => throw failure)).FindNewerAsync(InstalledVersion).GetAwaiter().GetResult();
            Assert.True(found is null, "Without an answer there must be no newer version.");
        }
    }

    private static NewFeatureMarks MarksAt(DateTime now) => new(SampleFeatures, () => now);

    private static void AssertMarked(NewFeatureMarks marks, params string[] expected) =>
        Assert.Equal(string.Join(", ", expected), string.Join(", ", marks.GetMarked().Order(StringComparer.Ordinal)));

    private static void AppendUse(string command) =>
        File.AppendAllText(
            Path.Combine(ClickraStorage.GetDataDir(), ClickraStorage.HistoryFileName),
            $"2027-01-01 10:00:00|{command}|1|Success||2027-01-01 10:00:01|10|a.pdf|b.pdf{Environment.NewLine}");

    private static void WithUpdateSettings(Action test)
    {
        string version = SettingsController.LastOpenedVersion;
        string marks = SettingsController.NewFeatureMarks;
        try
        {
            SettingsController.NewFeatureMarks = "";
            ClickraStorage.ClearHistory();
            test();
        }
        finally
        {
            ClickraStorage.ClearHistory();
            SettingsController.LastOpenedVersion = version;
            SettingsController.NewFeatureMarks = marks;
        }
    }

    private sealed class ForwardAnswer(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
