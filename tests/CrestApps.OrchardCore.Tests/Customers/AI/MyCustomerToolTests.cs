using CrestApps.OrchardCore.Addresses.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Customers;
using CrestApps.OrchardCore.Customers.AI;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Customers.AI;

/// <summary>
/// The self-service customer tools of the follow-up to PR 1334 (issue #1412, M7) act only on the signed-in person's own
/// profile, as their account pages find it, through the pages' own service: the profile form keeps what is not given
/// (the tax id included), a marketing change goes through the consent service, the address book's rules apply, and the
/// tax id is never read or taken.
/// </summary>
public sealed class MyCustomerToolTests
{
    private static readonly DateTime _now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly InMemoryCustomerStore _customers = new();
    private readonly List<(string Channel, string Address, ConsentChange Change)> _consent = [];

    public MyCustomerToolTests()
    {
        var dana = new Customer
        {
            ItemId = "c-dana",
            UserId = AgentToolTestContext.UserId,
            FirstName = "Dana",
            LastName = "Reyes",
            CompanyName = "Reyes Design",
            TaxId = "EU123456789",
            Email = "dana@example.com",
            Phone = "+15555550100",
            AcceptsMarketing = true,
            CreatedUtc = _now.AddDays(-30),
        };

        dana.Addresses.Add(new CustomerAddress
        {
            AddressId = "home",
            Label = "Home",
            Address = new Address { Name = "Dana Reyes", AddressLine1 = "1 Main St", City = "Springfield", Region = "IL", PostalCode = "62701", Country = "US", Phone = "+15555550100" },
        });
        dana.DefaultBillingAddressId = "home";
        dana.DefaultShippingAddressId = "home";

        _customers.Customers.Add(dana);
        _customers.Customers.Add(new Customer { ItemId = "c-other", UserId = "u-other", FirstName = "Olga", Email = "olga@example.com", TaxId = "OTHER-TAX" });
    }

    public static TheoryData<string> ToolNames => new()
    {
        GetMyCustomerProfileTool.TheName,
        SaveMyCustomerProfileTool.TheName,
        SaveMyAddressTool.TheName,
        DeleteMyAddressTool.TheName,
    };

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn_OrMayNotManageTheirOwnProfile(string toolName)
    {
        // Act
        var anonymous = await InvokeAsync(toolName, Build(signedIn: false), new());
        var notAllowed = await InvokeAsync(toolName, Build(authorize: (permission, _) => permission.Name != CustomerPermissions.ManageOwnCustomerProfile.Name), new());

        // Assert
        Assert.Equal(CustomersAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(CustomersAIToolBase.NotAllowedMessage, notAllowed);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_TakesNoCustomerId(string toolName)
    {
        // Act
        var result = await InvokeAsync(toolName, Build(), new() { ["customerId"] = "c-other" });

        // Assert
        Assert.StartsWith("Nothing was done: 'customerId' is not an argument", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMyCustomerProfile_ShowsTheCallersOwnProfile_WithoutTheTaxId()
    {
        // Act
        var result = await InvokeAsync(GetMyCustomerProfileTool.TheName, Build(), new());

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var profile = json.GetProperty("profile");

        Assert.Equal("Dana Reyes", profile.GetProperty("name").GetString());
        Assert.True(profile.GetProperty("hasTaxId").GetBoolean());
        Assert.DoesNotContain("EU123456789", result, StringComparison.Ordinal);
        Assert.DoesNotContain("olga", result, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("home", Assert.Single(json.GetProperty("addresses").EnumerateArray()).GetProperty("addressId").GetString());
        Assert.Equal(25m, Assert.Single(json.GetProperty("storeCredit").EnumerateArray()).GetProperty("balance").GetDecimal());
    }

    [Fact]
    public async Task SaveMyCustomerProfile_KeepsWhatIsNotGiven_AndRecordsAMarketingChangeThroughConsent()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SaveMyCustomerProfileTool.TheName, Build(), new() { ["phone"] = "+15555550199", ["acceptsMarketing"] = false }));

        // Assert
        var dana = _customers.Customers[0];
        var (channel, address, change) = Assert.Single(_consent);

        Assert.Equal("+15555550199", dana.Phone);
        Assert.Equal("Dana", dana.FirstName);
        Assert.Equal("Reyes Design", dana.CompanyName);
        Assert.Equal("EU123456789", dana.TaxId);
        Assert.False(dana.AcceptsMarketing);
        Assert.Equal(ConsentChannels.Email, channel);
        Assert.Equal("dana@example.com", address);
        Assert.True(change.OptedOut);
        Assert.Equal(CustomerAccountPages.ConsentSource, change.Source);
        Assert.False(json.GetProperty("profile").GetProperty("acceptsMarketing").GetBoolean());
    }

    [Fact]
    public async Task SaveMyCustomerProfile_RefusesTheTaxId_AndABusinessWithoutACompanyName()
    {
        // Act
        var taxId = await InvokeAsync(SaveMyCustomerProfileTool.TheName, Build(), new() { ["taxId"] = "NEW-TAX" });
        var business = await InvokeAsync(SaveMyCustomerProfileTool.TheName, Build(), new() { ["kind"] = "Business", ["companyName"] = "" });

        // Assert
        Assert.StartsWith("Nothing was changed: your tax id is entered on your account page only", taxId, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed: A business needs a company name.", business, StringComparison.Ordinal);
        Assert.Equal("EU123456789", _customers.Customers[0].TaxId);
        Assert.Equal(CustomerKind.Person, _customers.Customers[0].Kind);
    }

    [Fact]
    public async Task SaveMyAddress_AddsAnAddress_AndChangesALabelKeepingTheAddress()
    {
        // Act
        var addedText = await InvokeAsync(SaveMyAddressTool.TheName, Build(), new()
        {
            ["label"] = "Office",
            ["address"] = new { addressLine1 = "200 Market St", city = "Chicago", region = "IL", postalCode = "60601", country = "US" },
            ["isDefaultShipping"] = true,
        });
        var relabeledText = await InvokeAsync(SaveMyAddressTool.TheName, Build(), new() { ["addressId"] = "home", ["label"] = "Old home" });

        // Assert
        Assert.StartsWith("{", addedText, StringComparison.Ordinal);
        Assert.StartsWith("{", relabeledText, StringComparison.Ordinal);

        var added = AgentToolTestContext.ReadJson(addedText);
        var relabeled = AgentToolTestContext.ReadJson(relabeledText);
        var dana = _customers.Customers[0];
        var office = dana.Addresses.Single(entry => entry.Label == "Office");

        Assert.True(added.GetProperty("created").GetBoolean());
        Assert.Equal("Dana Reyes", office.Address.Name);
        Assert.Equal(office.AddressId, dana.DefaultShippingAddressId);
        Assert.Equal("home", dana.DefaultBillingAddressId);
        Assert.False(relabeled.GetProperty("created").GetBoolean());
        Assert.Equal("1 Main St", dana.FindAddress("home").Address.AddressLine1);
        Assert.Equal("Old home", dana.FindAddress("home").Label);
    }

    [Fact]
    public async Task SaveCustomerAddress_ChangesALabel_KeepingTheAddress_WithTheSharedAddressForm()
    {
        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveCustomerAddressTool(), Build(), new() { ["customerId"] = "c-dana", ["addressId"] = "home", ["label"] = "Main home" });

        // Assert
        Assert.StartsWith("{", result, StringComparison.Ordinal);
        Assert.Equal("Main home", _customers.Customers[0].FindAddress("home").Label);
        Assert.Equal("1 Main St", _customers.Customers[0].FindAddress("home").Address.AddressLine1);
    }

    [Fact]
    public async Task SaveMyAddress_RefusesAnUnknownAddress_AndAnAddressTheCountryRefuses()
    {
        // Act
        var unknown = await InvokeAsync(SaveMyAddressTool.TheName, Build(), new() { ["addressId"] = "nowhere", ["label"] = "X" });
        var invalid = await InvokeAsync(SaveMyAddressTool.TheName, Build(), new() { ["address"] = new { city = "Chicago", country = "US" } });

        // Assert
        Assert.StartsWith("Nothing was changed: your address book has no address with the id 'nowhere'.", unknown, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed:", invalid, StringComparison.Ordinal);
        Assert.Single(_customers.Customers[0].Addresses);
    }

    [Fact]
    public async Task DeleteMyAddress_DeletesFromTheCallersOwnBook_Only()
    {
        // Act
        var otherBook = await InvokeAsync(DeleteMyAddressTool.TheName, Build(), new() { ["addressId"] = "olgas-home" });
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(DeleteMyAddressTool.TheName, Build(), new() { ["addressId"] = "home" }));

        // Assert
        Assert.StartsWith("Nothing was deleted: your address book has no address with the id 'olgas-home'.", otherBook, StringComparison.Ordinal);
        Assert.True(json.GetProperty("deleted").GetBoolean());
        Assert.Empty(_customers.Customers[0].Addresses);
    }

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton(typeof(IHtmlLocalizer<>), typeof(PassThroughHtmlLocalizer<>));
        services.AddAddressesCore();
        services.AddSingleton(Mock.Of<IShapeFactory>());
        services.AddSingleton(Mock.Of<INotifier>());
        services.AddScoped<CustomerAddressBook>();
        services.AddScoped<CustomerAccountPages>();
        services.AddSingleton<ICustomerStore>(_customers);

        var customerService = new Mock<ICustomerService>();
        customerService.Setup(service => service.GetOrCreateForUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => _customers.Customers.FirstOrDefault(customer => customer.UserId == userId));
        services.AddSingleton(customerService.Object);

        var consent = new Mock<IConsentService>();
        consent.Setup(value => value.RecordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ConsentChange>(), It.IsAny<CancellationToken>()))
            .Callback((string channel, string address, ConsentChange change, CancellationToken _) => _consent.Add((channel, address, change)))
            .Returns(Task.CompletedTask);
        services.AddSingleton(consent.Object);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);
        services.AddSingleton(clock.Object);

        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<CheckoutSettings>()).Returns(new CheckoutSettings { Currency = "USD" });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);
        services.AddSingleton(siteService.Object);

        var credit = new Mock<IStoreCreditStore>();
        credit.Setup(store => store.ListByCustomerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string customerId, CancellationToken _) => customerId == "c-dana"
                ? new List<StoreCreditAccount> { new() { ItemId = "credit-1", CustomerId = "c-dana", Currency = "USD", Balance = 25m } }
                : new List<StoreCreditAccount>());
        services.AddSingleton(credit.Object);

        return services.BuildServiceProvider();
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            GetMyCustomerProfileTool.TheName => new GetMyCustomerProfileTool(),
            SaveMyCustomerProfileTool.TheName => new SaveMyCustomerProfileTool(),
            SaveMyAddressTool.TheName => new SaveMyAddressTool(),
            _ => new DeleteMyAddressTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }
}
