using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Roles.Core.Models;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Tests.Modules.ContentAccessControl;

/// <summary>
/// SEC-P8: the roles of a type's items were indexed again only when the type editor turned its restriction on or off,
/// so restricting a type through a recipe or a deployment hid its items from everyone but administrators. Every change
/// of a type goes through the content definition manager, which now schedules the indexing whenever the type's
/// restriction changes. A recipe's content definition step alters the type exactly as these tests do.
/// </summary>
public sealed class ContentAccessDefinitionManagerTests
{
    private const string Page = "Page";

    [Fact]
    public async Task RestrictingATypeTheWayARecipeDoes_SchedulesItsItemsToBeIndexed_AndUnrestrictingItDoesToo()
    {
        // Arrange
        var site = new DefinitionSite();

        // Act: one recipe adds the role picker with "Restrict content?" on; a later one turns it off.
        await site.NewScope().AlterTypeDefinitionAsync(Page, type => type.WithPart(nameof(RolePickerPart), part => part.WithSettings(new RolePickerPartContentAccessControlSettings { IsContentRestricted = true })));
        var afterRestricting = site.Scheduled.ToList();

        await site.NewScope().AlterTypeDefinitionAsync(Page, type => type.WithPart(nameof(RolePickerPart), part => part.WithSettings(new RolePickerPartContentAccessControlSettings { IsContentRestricted = false })));

        // Assert
        Assert.Equal([Page], afterRestricting);
        Assert.Equal([Page, Page], site.Scheduled);
    }

    [Fact]
    public async Task AChangeThatLeavesTheRestrictionAlone_SchedulesNothing()
    {
        // Arrange
        var site = new DefinitionSite();
        await site.NewScope().AlterTypeDefinitionAsync(Page, type => type.WithPart(nameof(RolePickerPart), part => part.WithSettings(new RolePickerPartContentAccessControlSettings { IsContentRestricted = true })));
        site.Scheduled.Clear();

        // Act
        await site.NewScope().AlterTypeDefinitionAsync(Page, type => type.WithDisplayName("Pages"));

        // Assert
        Assert.Empty(site.Scheduled);
    }

    // Type definitions kept in memory, as Orchard Core keeps them in the definition document, and a manager per request.
    private sealed class DefinitionSite
    {
        private readonly Dictionary<string, ContentTypeDefinition> _types = new(StringComparer.Ordinal);
        private readonly IContentDefinitionManager _store;

        public DefinitionSite()
        {
            var store = new Mock<IContentDefinitionManager>();

            store.Setup(manager => manager.LoadTypeDefinitionAsync(It.IsAny<string>())).ReturnsAsync((string name) => _types.GetValueOrDefault(name));
            store.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>())).ReturnsAsync((string name) => _types.GetValueOrDefault(name));
            store.Setup(manager => manager.StoreTypeDefinitionAsync(It.IsAny<ContentTypeDefinition>()))
                .Callback((ContentTypeDefinition definition) => _types[definition.Name] = definition)
                .Returns(Task.CompletedTask);

            _store = store.Object;
        }

        public List<string> Scheduled { get; } = [];

        public ContentAccessDefinitionManager NewScope()
            => new(_store, contentType =>
            {
                Scheduled.Add(contentType);

                return Task.CompletedTask;
            });
    }
}
