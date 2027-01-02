using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Moq;
using OrchardCore.Data.Documents;
using OrchardCore.Documents;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// The document manager shares a change with later reads only once the request's changes are committed. The store must
/// show it to the rest of the request: an AI turn creates a profile and saves a template into it right after.
/// </summary>
public sealed class ThemeProfileStoreTests
{
    private const string UserId = "designer-1";

    [Fact]
    public async Task GetStateAsync_AfterAChangeInTheSameRequest_ReturnsWhatWasSaved()
    {
        // Arrange: the designer works on another profile already, and so does someone else.
        await using var harness = await ThemeDesignHarness.CreateAsync();
        await harness.Store.SetStateAsync(UserId, "standard", null, TestContext.Current.CancellationToken);
        await harness.Store.SetStateAsync("designer-2", "standard", "standard", TestContext.Current.CancellationToken);
        await harness.CommitAsync();

        // Act
        await harness.Store.SetStateAsync(UserId, "holiday", "holiday", TestContext.Current.CancellationToken);
        var changed = await harness.Store.GetStateAsync(UserId, TestContext.Current.CancellationToken);
        var (profileId, previewId) = (changed.CurrentProfileId, changed.PreviewProfileId);

        // Going back to what is committed is a change too.
        await harness.Store.SetStateAsync(UserId, "standard", null, TestContext.Current.CancellationToken);
        var changedBack = await harness.Store.GetStateAsync(UserId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("holiday", profileId);
        Assert.Equal("holiday", previewId);
        Assert.Equal("standard", changedBack.CurrentProfileId);
        Assert.Null(changedBack.PreviewProfileId);
        Assert.Equal("standard", (await harness.Store.GetStateAsync("designer-2", TestContext.Current.CancellationToken)).PreviewProfileId);
    }

    [Fact]
    public async Task GetPublishedAsync_AfterAPublishInTheSameRequest_ReturnsWhatWasPublished()
    {
        // Arrange
        var store = CreateStore();
        var version = new ThemeProfileVersion { VersionId = "version-1", ProfileId = "standard" };
        version.Items.Add(new ThemeProfileItem { ItemId = "item-1", Kind = ThemeProfileItemKinds.SiteTemplate, Name = "Menu", Content = "<ul></ul>" });

        // Act
        await store.SetPublishedAsync(new ThemeProfile { ProfileId = "standard", Name = "Standard" }, version, TestContext.Current.CancellationToken);
        var published = await store.GetPublishedAsync(TestContext.Current.CancellationToken);
        var publishedId = published.ProfileId;
        var content = published.Content;
        await store.RenamePublishedAsync("Everyday", TestContext.Current.CancellationToken);
        var renamed = (await store.GetPublishedAsync(TestContext.Current.CancellationToken)).ProfileName;
        await store.SetPublishedAsync(null, null, TestContext.Current.CancellationToken);
        var unpublished = await store.GetPublishedAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("standard", publishedId);
        Assert.Equal("<ul></ul>", content.Find(ThemeProfileItemKinds.SiteTemplate, "Menu").Content);
        Assert.Equal("Everyday", renamed);
        Assert.Null(unpublished.ProfileId);
        Assert.Empty(unpublished.Content.Items);
    }

    // What is read is always the committed document, which stays as it is here.
    private static ThemeProfileStore CreateStore()
        => new(
            Mock.Of<ISession>(),
            CreateManager(new ThemePublishedProfileDocument(), new ThemePublishedProfileDocument()),
            Mock.Of<IClock>());

    private static IDocumentManager<TDocument> CreateManager<TDocument>(TDocument committed, TDocument mutable)
        where TDocument : class, IDocument, new()
    {
        var manager = new Mock<IDocumentManager<TDocument>>();
        manager.Setup(documents => documents.GetOrCreateImmutableAsync(It.IsAny<Func<Task<TDocument>>>())).ReturnsAsync(committed);
        manager.Setup(documents => documents.GetOrCreateMutableAsync(It.IsAny<Func<Task<TDocument>>>())).ReturnsAsync(mutable);

        return manager.Object;
    }
}
