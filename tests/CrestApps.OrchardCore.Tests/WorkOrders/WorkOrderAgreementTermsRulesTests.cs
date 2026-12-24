using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.WorkOrders.Agreements;
using CrestApps.OrchardCore.WorkOrders.Agreements.ViewModels;
using CrestApps.OrchardCore.WorkOrders.Models;

namespace CrestApps.OrchardCore.Tests.WorkOrders;

/// <summary>
/// The Work Orders part of the agreement editor saves an agreement's field-service terms through
/// <see cref="WorkOrderAgreementTermsRules"/>. These tests pin what the part did before the rules moved there: texts are
/// trimmed and empty ones are none, an address needs a street, city or postal code, the price is kept only per visit,
/// schedule rows need a type or a name, and an agreement without terms keeps none.
/// </summary>
public sealed class WorkOrderAgreementTermsRulesTests
{
    /// <summary>
    /// The posted terms are saved tidied.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_SavesTheTidiedTerms()
    {
        // Arrange
        var agreement = new Agreement { ItemId = "agreement-1", AccountId = "account-1" };
        var model = new WorkOrderAgreementTermsViewModel
        {
            CustomerId = "  customer-1 ",
            ContactName = " Jane ",
            ContactPhone = " ",
            ContactEmail = "jane@example.com",
            AddressLine1 = " 1 Main St ",
            City = "Toronto",
            Region = " ON ",
            PostalCode = " ",
            Country = "CA",
            AccessNotes = "  Side door  ",
            AssetIds = ["asset-1", "", "asset-1", "asset-2"],
            Pricing = AgreementPricing.PerVisit,
            PricePerVisit = 85m,
            Schedules =
            [
                new ScheduleEditModel { Id = "schedule-1", Name = " Spring check ", TypeId = "type-1", Rule = "FREQ=YEARLY", CustomRule = "ignored", LeadDays = 21, AssetIds = ["asset-1", "asset-1", ""] },
                new ScheduleEditModel { Name = "Filter", Rule = string.Empty, CustomRule = " FREQ=MONTHLY " },
                new ScheduleEditModel { Name = "  ", TypeId = string.Empty },
            ],
        };

        // Act
        await WorkOrderAgreementTermsRules.ApplyAsync(agreement, model, customers: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(agreement.TryGet<WorkOrderAgreementTerms>(out var terms));
        Assert.Equal("customer-1", terms.CustomerId);
        Assert.Equal(("Jane", null, "jane@example.com"), (terms.Contact.Name, terms.Contact.Phone, terms.Contact.Email));
        Assert.Equal(("1 Main St", "Toronto", "ON", null, "CA"), (terms.ServiceAddress.AddressLine1, terms.ServiceAddress.City, terms.ServiceAddress.Region, terms.ServiceAddress.PostalCode, terms.ServiceAddress.Country));
        Assert.Equal("Side door", terms.AccessNotes);
        Assert.Equal(["asset-1", "asset-2"], terms.AssetIds);
        Assert.Equal((AgreementPricing.PerVisit, 85m), (terms.Pricing, terms.PricePerVisit));
        Assert.Collection(
            terms.Schedules,
            schedule =>
            {
                Assert.Equal(("schedule-1", "Spring check", "type-1", "FREQ=YEARLY", 21), (schedule.Id, schedule.Name, schedule.TypeId, schedule.Rule, schedule.LeadDays));
                Assert.Equal(["asset-1"], schedule.AssetIds);
            },
            schedule =>
            {
                Assert.False(string.IsNullOrEmpty(schedule.Id));
                Assert.Equal(("Filter", "FREQ=MONTHLY"), (schedule.Name, schedule.Rule));
            });
    }

    /// <summary>
    /// An address with only a region or a country is no address, and the price is kept only when visits are billed one
    /// by one.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_KeepsNoAddressWithoutAStreetCityOrPostalCode_AndNoPriceWhenIncluded()
    {
        // Arrange
        var agreement = new Agreement { ItemId = "agreement-1" };
        var model = new WorkOrderAgreementTermsViewModel { CustomerId = "customer-1", Region = "ON", Country = "CA", Pricing = AgreementPricing.Included, PricePerVisit = 85m };

        // Act
        await WorkOrderAgreementTermsRules.ApplyAsync(agreement, model, customers: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(agreement.TryGet<WorkOrderAgreementTerms>(out var terms));
        Assert.Null(terms.ServiceAddress);
        Assert.Equal(0m, terms.PricePerVisit);
    }

    /// <summary>
    /// An agreement without field-service terms, such as a support contract, keeps none when nothing is entered.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_WithNothingEntered_KeepsNoTermsOnAnAgreementWithout()
    {
        // Arrange
        var agreement = new Agreement { ItemId = "agreement-1" };

        // Act
        await WorkOrderAgreementTermsRules.ApplyAsync(agreement, new WorkOrderAgreementTermsViewModel(), customers: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(agreement.TryGet<WorkOrderAgreementTerms>(out _));
    }

    /// <summary>
    /// Terms that are cleared on an agreement that had some are saved empty, so nothing old is left.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_WithEverythingCleared_SavesEmptyTermsOnAnAgreementThatHadSome()
    {
        // Arrange
        var agreement = new Agreement { ItemId = "agreement-1" };
        agreement.Put(new WorkOrderAgreementTerms { CustomerId = "customer-1", AccessNotes = "Side door", AssetIds = ["asset-1"] });

        // Act
        await WorkOrderAgreementTermsRules.ApplyAsync(agreement, new WorkOrderAgreementTermsViewModel(), customers: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(agreement.TryGet<WorkOrderAgreementTerms>(out var terms));
        Assert.False(terms.HasAny);
    }

    /// <summary>
    /// With visits and no address typed, and no customers to read the account's location from, the address stays empty.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_WithVisitsAndNoAddress_AndNoCustomers_KeepsNoAddress()
    {
        // Arrange
        var agreement = new Agreement { ItemId = "agreement-1", AccountId = "account-1" };
        var model = new WorkOrderAgreementTermsViewModel { Schedules = [new ScheduleEditModel { TypeId = "type-1", Rule = "FREQ=YEARLY" }] };

        // Act
        await WorkOrderAgreementTermsRules.ApplyAsync(agreement, model, customers: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(agreement.TryGet<WorkOrderAgreementTerms>(out var terms));
        Assert.Single(terms.Schedules);
        Assert.Null(terms.ServiceAddress);
    }
}
