using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Modules.Accounts;
using CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Authorization;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.Contents;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Parties;

/// <summary>
/// The right to list one content type is enough to look up its records, and opens no record of another type.
/// </summary>
public sealed class ContentPartySearchAccessTests
{
    private const string PersonType = ContactPhoneTestStore.ContactContentType;
    private const string LeadType = "Prospect";

    private static readonly ClaimsPrincipal _user = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "samir")], "test"));

    [Theory]
    [InlineData(PersonType, "c-1")]
    [InlineData(LeadType, "l-1")]
    [InlineData("*", "c-1 l-1")]
    [InlineData("Other", "")]
    public async Task AUser_FindsTheContacts_OfTheTypesTheyMayList(string listable, string expected)
    {
        // Arrange
        var databasePath = Path.Combine(Path.GetTempPath(), $"party-access-{Guid.NewGuid():N}.db");
        var store = await ContactPhoneTestStore.CreateAsync($"Data Source={databasePath};Pooling=False");

        try
        {
            await using (var session = store.CreateSession())
            {
                await session.SaveAsync(new ContentItem { ContentItemId = "c-1", ContentType = PersonType, DisplayText = "Lakeline front desk", Published = true, Latest = true }, cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(new ContentItem { ContentItemId = "l-1", ContentType = LeadType, DisplayText = "Lakeline prospect", Published = true, Latest = true }, cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await using var reading = store.CreateSession();
            var types = new Mock<IOmnichannelContactTypeProvider>();
            types.Setup(provider => provider.GetContactContentTypesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([PersonType, LeadType]);
            var authorization = new TypeAuthorization(listable);
            authorization.Handlers.Add(new ContactSearchAuthorizationHandler(types.Object, new Lazy<IAuthorizationService>(authorization)));

            var source = new ContactPartySource(reading, Mock.Of<IContentManager>(), types.Object, Mock.Of<IContactMethodsAccessor>(), authorization);
            var options = new PartySourceOptions();
            options.Kinds[PartyKinds.Contact] = new PartyKindDescriptor { Kind = PartyKinds.Contact, SearchPermission = ContactSearchAuthorizationHandler.SearchContacts };

            // Act
            var kinds = await authorization.GetSearchableKindsAsync(options, _user, [PartyKinds.Contact]);
            var found = await new PartyDirectory([source]).SearchAsync(PartyKinds.Contact, "lakeline", 10, _user, TestContext.Current.CancellationToken);
            var findsTheLead = await source.CanFindAsync("l-1", _user, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(expected.Length > 0, kinds.Count == 1);
            Assert.Equal(expected, string.Join(' ', found.Select(party => party.Id)));
            Assert.Equal(expected.Contains("l-1", StringComparison.Ordinal), findsTheLead);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    [Theory]
    [InlineData("Household", true)]
    [InlineData("Member", false)]
    public async Task AUser_MaySearchAccounts_WhenTheyMayListOneAccountType(string listable, bool expected)
    {
        // Arrange
        var definitions = new InMemoryContentDefinitionManager();
        await definitions.StoreTypeDefinitionAsync(new ContentTypeDefinitionBuilder().WithName("Account").WithPart("AccountPart").Build());
        await definitions.StoreTypeDefinitionAsync(new ContentTypeDefinitionBuilder().WithName("Household").WithPart("AccountPart").Build());
        await definitions.StoreTypeDefinitionAsync(new ContentTypeDefinitionBuilder().WithName("Member").Build());
        var authorization = new TypeAuthorization(listable);
        authorization.Handlers.Add(new AccountSearchAuthorizationHandler(new AccountContentTypeProvider(definitions, []), new Lazy<IAuthorizationService>(authorization)));

        // Act and assert
        Assert.Equal(expected, await authorization.AuthorizeAsync(_user, AccountSearchAuthorizationHandler.SearchAccounts));
    }

    // Grants listing one content type (or every one), and asks the handlers about everything else.
    private sealed class TypeAuthorization(string listable) : IAuthorizationService
    {
        public List<IAuthorizationHandler> Handlers { get; } = [];

        public async Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
        {
            var requirement = Assert.IsType<PermissionRequirement>(Assert.Single(requirements));

            if (requirement.Permission.Name == CommonPermissions.ListContent.Name || requirement.Permission.Name.StartsWith("ListContent_", StringComparison.Ordinal))
            {
                var type = (resource as ContentItem)?.ContentType ?? requirement.Permission.Name.Replace("ListContent_", string.Empty, StringComparison.Ordinal);

                return listable == "*" || type == listable ? AuthorizationResult.Success() : AuthorizationResult.Failed();
            }

            var context = new AuthorizationHandlerContext([requirement], user, resource);

            foreach (var handler in Handlers)
            {
                await handler.HandleAsync(context);
            }

            return context.HasSucceeded ? AuthorizationResult.Success() : AuthorizationResult.Failed();
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => Task.FromResult(AuthorizationResult.Failed());
    }
}
