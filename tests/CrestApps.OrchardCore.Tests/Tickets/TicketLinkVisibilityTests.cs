using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.TenantHierarchy;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Drivers;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// A ticket and the records it links to are named only to users who may see them.
/// </summary>
public sealed class TicketLinkVisibilityTests
{
    private static readonly ClaimsPrincipal _user = new(new ClaimsIdentity("test"));

    [Theory]
    [InlineData("t1", true, true)]
    [InlineData("t1", false, false)]
    [InlineData("page", true, false)]
    [InlineData("gone", true, false)]
    [InlineData(null, true, false)]
    public async Task TheTicketSource_AsksTheTicketAccess(string id, bool isAllowed, bool expected)
    {
        // Arrange
        var ticket = new ContentItem { ContentItemId = "t1", ContentType = TicketsConstants.DefaultContentType };
        ticket.Apply(new TicketPart { Number = "T-1" });
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync("t1", VersionOptions.Latest)).ReturnsAsync(ticket);
        contentManager.Setup(manager => manager.GetAsync("page", VersionOptions.Latest)).ReturnsAsync(new ContentItem { ContentItemId = "page" });
        var access = new Mock<ITicketAccessService>();
        access.Setup(service => service.CanAsync(_user, It.IsAny<ContentItem>(), TicketOperation.ViewAssigned, It.IsAny<CancellationToken>())).ReturnsAsync(isAllowed);
        var source = new TicketRecordSource(null, access.Object, contentManager.Object, null, null, RecipeRoundTrip.Localizer<TicketRecordSource>());

        // Act
        var canView = await source.CanViewAsync(_user, id, TestContext.Current.CancellationToken);
        var isAnonymousAllowed = await source.CanViewAsync(null, id, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, canView);
        Assert.False(isAnonymousAllowed);
    }

    [Fact]
    public async Task TheTicketPage_DoesNotNameARecordTheUserCannotSee()
    {
        // Arrange
        var records = new TestRecordSource("Contract", ("seen", "Contract one"), ("hidden", "Contract two"));
        records.Hidden.Add("hidden");
        await using var services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
        var options = new TicketLinkOptions();
        options.RecordKindNames["MessagingConversation"] = LocalizationSource.Create<TicketLinkVisibilityTests>("Conversation");
        var driver = new TicketPartDisplayDriver(
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            new RecordDirectory([records]),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = _user } },
            null,
            services,
            services.GetRequiredService<IStringLocalizerFactory>(),
            Options.Create(options),
            RecipeRoundTrip.Localizer<TicketPartDisplayDriver>());
        var part = new TicketPart
        {
            Links =
            [
                new TicketLink { Record = new RecordRef("Contract", "seen"), Kind = TicketLinkKinds.Related },
                new TicketLink { Record = new RecordRef("Contract", "hidden"), Kind = TicketLinkKinds.Related },
                new TicketLink { Record = new RecordRef("MessagingConversation", "m1"), Kind = TicketLinkKinds.Related },
                new TicketLink { Record = new RecordRef("Boat", "b1"), Kind = TicketLinkKinds.Related },
            ],
        };

        // Act
        var links = await driver.BuildLinkViewsAsync(part);

        // Assert
        Assert.Equal("Contract one", links[0].Name);
        Assert.Equal("/Admin/contracts/seen", links[0].Url);
        Assert.Equal("A record you can't see", links[1].Name);

        // Of a kind no module describes, only the kind is shown.
        Assert.All(links.Skip(2), link => Assert.Null(link.Name));
        Assert.Equal(["Conversation", "Boat"], links.Skip(2).Select(link => link.KindName));
        Assert.All(links.Skip(1), link => Assert.Null(link.Url));
    }

    [Fact]
    public void TheModules_NameTheKindsNoRecordSourceDescribes()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new CrestApps.OrchardCore.Tickets.Startup().ConfigureServices(services);
        new CrestApps.OrchardCore.Tickets.ContactCenter.Startup().ConfigureServices(services);

        // Assert
        using var provider = services.BuildServiceProvider();
        var names = provider.GetRequiredService<IOptions<TicketLinkOptions>>().Value.RecordKindNames;

        Assert.Equal(["MessagingConversation", "OmnichannelActivity"], names.Keys.Order(StringComparer.Ordinal));
    }
}
