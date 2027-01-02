using System.Security.Claims;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets.Drivers;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// A ticket is opened only for someone the agent can find, and a guessed id is not answered with the name of its owner.
/// </summary>
public sealed class TicketRequesterAccessTests
{
    private static readonly Permission _searchContacts = new("SearchContacts");

    [Theory]
    [InlineData("", true, true)]
    [InlineData("Contact:anna", true, true)]
    [InlineData("Contact:anna", false, false)]
    [InlineData("Contact:supplier", true, false)]
    [InlineData("Customer:anna", true, false)]
    public async Task OnlyWhoTheAgentCanFind_MayBeTheRequester(string requester, bool canSearch, bool expected)
    {
        // Arrange
        var party = PartyRef.TryParse(requester, out var parsed) ? parsed : default;

        // Act
        var mayChoose = await Access(canSearch).MayChooseAsync(new ClaimsPrincipal(), party, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, mayChoose);
    }

    [Theory]
    [InlineData("Contact:anna", "Contact:anna", 0)]
    [InlineData("Contact:supplier", null, 1)]
    public async Task TheForm_KeepsNoRequesterItRefused(string posted, string kept, int errors)
    {
        // Arrange
        var driver = new TicketCreateEditDisplayDriver(Access(true), new HttpContextAccessor { HttpContext = new DefaultHttpContext() }, RecipeRoundTrip.Localizer<TicketCreateEditDisplayDriver>());
        var model = new TicketCreateViewModel();
        var context = PostedFormUpdateModel.CreateContext(new TicketCreateViewModel { Requester = posted }, isNew: true, TicketCreateEditDisplayDriver.RequestGroup);

        // Act
        await driver.UpdateAsync(model, context);

        // Assert
        Assert.Equal(kept, model.Requester);
        Assert.Equal(errors, context.Updater.ModelState.ErrorCount);
    }

    internal static TicketRequesterAccess Access(bool canSearch)
    {
        var authorization = new Mock<IAuthorizationService>();

        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                canSearch && requirements.OfType<PermissionRequirement>().All(requirement => requirement.Permission.Name == _searchContacts.Name) ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var parties = new Mock<IPartyDirectory>();

        parties.Setup(directory => directory.GetSource(PartyKinds.Contact)).Returns(new StubPartySource(PartyKinds.Contact, ("anna", "Anna"), ("supplier", "Anders Supply")) { Hidden = ["supplier"] });

        var options = new PartySourceOptions();

        options.Kinds[PartyKinds.Contact] = new PartyKindDescriptor { SearchPermission = _searchContacts };

        return new TicketRequesterAccess(authorization.Object, parties.Object, Options.Create(options));
    }
}
