using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;
using Moq;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

public sealed class MoodleAddressSitesTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("https://school.example", "school.example", "", "/course/view.php")]
    [InlineData("https://school.example/moodle", "school.example", "", "/moodle/course/view.php")]
    [InlineData("https://school.example/moodle/", "school.example", "", "/moodle/course/view.php")]
    [InlineData("https://school.example/moodle", "school.example", "/moodle", "/course/view.php")]
    [InlineData("https://old.example", "new.example", "/school", "/course/view.php")]
    [InlineData("https://old.example/moodle", "new.example", "/school", "/moodle/course/view.php")]
    [InlineData("https://old.example/moodle", "new.example", "", "/course/view.php")]
    [InlineData(null, "new.example", "", "/course/view.php")]
    public async Task Read_FindsTheAddress_WhereverTheMoodleWas(string wwwRoot, string host, string pathBase, string path)
    {
        // Arrange
        var sites = Create([Source("a", wwwRoot)]);

        // Act
        var address = await sites.ReadAsync(Request(host, pathBase, path), Cancellation);

        // Assert
        Assert.Equal(new MoodleAddress(MoodleAddressKind.Course, "5"), address);
    }

    [Theory]
    [InlineData("/elsewhere/course/view.php")]
    [InlineData("/wp-login.php")]
    public async Task Read_LeavesAlone_WhatNoMoodleHad(string path)
        => Assert.Null(await Create([Source("a", "https://old.example/moodle")]).ReadAsync(Request("new.example", "", path), Cancellation));

    [Fact]
    public async Task Read_WithoutAMove_LeavesEverythingAlone()
        => Assert.Null(await Create([]).ReadAsync(Request("new.example", "", "/course/view.php"), Cancellation));

    [Fact]
    public async Task Find_LooksInTheSite_TheAddressBelongsTo()
    {
        // Arrange: two sites that both have a course 5.
        MoodleSource[] sources = [Source("a", "https://a.example"), Source("b", "https://b.example")];
        var onOwnHost = Create(sources, "a", "b");
        var onNewHost = Create(sources, "a", "b");
        var onlyOne = Create(sources, "b");

        // Act
        await onOwnHost.ReadAsync(Request("b.example", "", "/course/view.php"), Cancellation);
        await onNewHost.ReadAsync(Request("new.example", "", "/course/view.php"), Cancellation);
        await onlyOne.ReadAsync(Request("new.example", "", "/course/view.php"), Cancellation);

        // Assert: a guess could lead to the wrong course.
        Assert.Equal("in-b", (await onOwnHost.FindAsync(MoodleTables.Courses, "5", Cancellation)).Target.Id);
        Assert.Null(await onNewHost.FindAsync(MoodleTables.Courses, "5", Cancellation));
        Assert.Equal("in-b", (await onlyOne.FindAsync(MoodleTables.Courses, "5", Cancellation)).Target.Id);
    }

    private static MoodleAddressSites Create(MoodleSource[] sources, params string[] withCourse)
    {
        var store = new Mock<IMoodleSourceStore>();
        store.Setup(store => store.PageNewestAsync(0, It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync((sources.Length, sources));

        var entries = withCourse.ToDictionary(
            site => new ExternalRecordKey(MoodleSource.GetSourceSystem(site), MoodleTables.Courses, "5"),
            site => new ImportLedgerEntry { Target = new RecordRef("ContentItem", "in-" + site) });
        var ledger = new Mock<IImportLedger>();
        ledger.Setup(ledger => ledger.FindAsync(It.IsAny<IReadOnlyCollection<ExternalRecordKey>>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<ExternalRecordKey> keys, ImportRun _, CancellationToken _) => entries.Where(entry => keys.Contains(entry.Key)).ToDictionary());

        return new MoodleAddressSites(store.Object, ledger.Object);
    }

    private static MoodleSource Source(string siteKey, string wwwRoot)
        => new() { ItemId = siteKey, SiteKey = siteKey, WwwRoot = wwwRoot };

    private static HttpRequest Request(string host, string pathBase, string path)
    {
        var request = new DefaultHttpContext().Request;
        request.Host = new HostString(host);
        request.PathBase = pathBase;
        request.Path = path;
        request.QueryString = new QueryString("?id=5");

        return request;
    }
}
