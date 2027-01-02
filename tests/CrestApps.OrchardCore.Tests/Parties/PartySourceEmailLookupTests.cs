using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Authorization;
using Moq;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentManagement;
using OrchardCore.Flows.Models;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Parties;

/// <summary>
/// Finding the parties at an e-mail address, which a personal data request asks each kind of party.
/// </summary>
public sealed class PartySourceEmailLookupTests
{
    [Fact]
    public async Task Customers_AreFound_ByTheWholeAddressOnly_OverEveryPage()
    {
        // Arrange: the search returns what starts with the address, or has it as a name, a page at a time.
        var customers = Enumerable.Range(0, 120).Select(number => new Customer { ItemId = $"longer-{number}", Email = $"ana@example.com{number}" })
            .Append(new Customer { ItemId = "same", Email = "Ana@Example.com" })
            .Append(new Customer { ItemId = "named", DisplayName = "ana@example.com" })
            .ToArray();
        var store = new Mock<ICustomerStore>();
        store.Setup(value => value.PageAsync(It.Is<CustomerQuery>(query => query.Search == "ana@example.com" && query.NotAnonymized), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CustomerQuery _, int skip, int take, CancellationToken _) => (customers.Length, customers.Skip(skip).Take(take).ToArray()));
        var source = new CustomerPartySource(store.Object);

        // Act
        var ids = await source.FindIdsByEmailAsync(" ANA@example.com ", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["same"], ids);
        Assert.Empty(await source.FindIdsByEmailAsync(" ", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Contacts_AreFound_ByTheirPrimaryAddress()
    {
        // Arrange
        var databasePath = Path.Combine(Path.GetTempPath(), $"party-emails-{Guid.NewGuid():N}.db");
        var store = await ContactPhoneTestStore.CreateAsync($"Data Source={databasePath};Pooling=False");

        try
        {
            await using (var session = store.CreateSession())
            {
                await session.SaveAsync(CreateContact("contact-1", "Ana@Example.com", "work@example.com"), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(CreateContact("contact-2", "other@example.com", "ana@example.com"), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await using var reading = store.CreateSession();
            var source = new ContactPartySource(reading, Mock.Of<IContentManager>(), Mock.Of<IOmnichannelContactTypeProvider>(), Mock.Of<IContactMethodsAccessor>(), Mock.Of<IAuthorizationService>());

            // Act
            var ids = await source.FindIdsByEmailAsync("ANA@example.com", TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(["contact-1"], ids);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    private static ContentItem CreateContact(string id, params string[] emails)
    {
        var contact = new ContentItem { ContentItemId = id, ContentType = ContactPhoneTestStore.ContactContentType, Published = true, Latest = true };
        var methods = new BagPart();

        foreach (var email in emails)
        {
            var method = new ContentItem { ContentType = OmnichannelConstants.ContentTypes.EmailAddress };
            method.Alter<EmailInfoPart>(part => part.Email = new TextField { Text = email });
            methods.ContentItems.Add(method);
        }

        contact.Alter<OmnichannelContactPart>(_ => { });
        contact.Apply(OmnichannelConstants.NamedParts.ContactMethods, methods);

        return contact;
    }
}
