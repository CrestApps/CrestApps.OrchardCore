using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Moq;
using OrchardCore.Documents;
using OrchardCore.Environment.Cache;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// The document manager shares a change with later reads only once the request's changes are committed. The store must
/// show it to the rest of the request: an AI tool saves a template right after the stylesheet it asks for.
/// </summary>
public sealed class ThemeDesignDraftStoreTests
{
    private const string UserId = "designer-1";

    [Fact]
    public async Task GetAsync_AfterASaveInTheSameRequest_ReturnsWhatWasSaved()
    {
        // Arrange
        var store = CreateStore();
        var draft = new ThemeDesignDraft { UserId = UserId };
        draft.Templates.Add(new TemplateDraft { Name = "Menu", Content = "one" });

        // Act
        var before = await store.GetAsync(UserId);
        await store.SaveAsync(draft);
        var after = await store.GetAsync(UserId);
        await store.DeleteAsync(UserId);
        var deleted = await store.GetAsync(UserId);

        // Assert
        Assert.Null(before);
        Assert.Same(draft, after);
        Assert.Null(deleted);
    }

    [Fact]
    public async Task GetAsync_AfterTheLastChangeWasDropped_ReturnsNoDraft()
    {
        // Arrange
        var store = CreateStore();

        // Act
        await store.SaveAsync(new ThemeDesignDraft { UserId = UserId });

        // Assert
        Assert.Null(await store.GetAsync(UserId));
    }

    // What is read is always the committed document, which stays empty here.
    private static ThemeDesignDraftStore CreateStore()
    {
        var mutable = new ThemeDesignDraftsDocument();
        var documentManager = new Mock<IDocumentManager<ThemeDesignDraftsDocument>>();
        documentManager.Setup(manager => manager.GetOrCreateImmutableAsync(It.IsAny<Func<Task<ThemeDesignDraftsDocument>>>())).ReturnsAsync(new ThemeDesignDraftsDocument());
        documentManager.Setup(manager => manager.GetOrCreateMutableAsync(It.IsAny<Func<Task<ThemeDesignDraftsDocument>>>())).ReturnsAsync(mutable);

        return new ThemeDesignDraftStore(documentManager.Object, Mock.Of<ITagCache>());
    }
}
