using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// Agreement kinds and types (WP06-T04): the seven kinds are registered and an agreement or type of another kind is
/// refused; a new agreement from a type copies its template (kind, term, rounding, currency, entitlements with new ids)
/// and later changes to the type don't reach it.
/// </summary>
public sealed class AgreementTypesTests
{
    [Fact]
    public async Task NewFromType_CopiesTemplate()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var type = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementTypeManager>();
            var created = await manager.NewAsync();
            created.Name = "Managed services";
            created.Kind = AgreementKinds.RecurringService;
            created.TermMonths = 12;
            created.RoundingMinutes = 15;
            created.Currency = "USD";
            created.Entitlements =
            [
                new AgreementEntitlement { Id = "tpl", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, Rollover = new EntitlementRollover { Mode = RolloverMode.CarryCapped, CapPercent = 50, ExpiresAfterPeriods = 1 } },
            ];

            var validation = await manager.ValidateAsync(created);
            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await manager.CreateAsync(created);

            return created;
        });

        // Act
        var agreement = await harness.RunAsync(services => services.GetRequiredService<IAgreementTypeService>().NewFromTypeAsync(type.ItemId), commit: false);
        type.Entitlements[0].Amount = 1;

        // Assert
        Assert.Equal(type.ItemId, agreement.TypeId);
        Assert.Equal(AgreementKinds.RecurringService, agreement.Kind);
        Assert.Equal("Managed services", agreement.Name);
        Assert.Equal("USD", agreement.Currency);
        Assert.Equal(15, agreement.Hours.RoundingMinutes);
        Assert.Equal(AgreementHoursKind.None, agreement.Hours.Kind);
        Assert.Equal(agreement.StartDate.AddMonths(12).AddDays(-1), agreement.EndDate);
        var entitlement = Assert.Single(agreement.Entitlements);
        Assert.NotEqual("tpl", entitlement.Id);

        // The form is filled from the type again when it is posted, and finds its entitlements by their ids.
        var again = new Agreement();
        AgreementTypeService.Apply(type, again);
        Assert.Equal(agreement.Entitlements.Select(item => item.Id), again.Entitlements.Select(item => item.Id));
        Assert.Equal(600, entitlement.Amount);
        Assert.Equal((RolloverMode.CarryCapped, 50, 1), (entitlement.Rollover.Mode, entitlement.Rollover.CapPercent, entitlement.Rollover.ExpiresAfterPeriods));
    }

    [Fact]
    public async Task UnknownKind_Refused()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();

        // Act
        var (agreementErrors, typeErrors, kinds) = await harness.RunAsync(async services =>
        {
            var agreements = services.GetRequiredService<IAgreementManager>();
            var agreement = await agreements.NewAsync();
            agreement.Name = "Odd";
            agreement.Kind = "Barter";

            var types = services.GetRequiredService<IAgreementTypeManager>();
            var type = await types.NewAsync();
            type.Name = "Odd";
            type.Kind = "Barter";

            return (
                (await agreements.ValidateAsync(agreement)).Errors.Select(error => error.MemberNames.Single()).ToList(),
                (await types.ValidateAsync(type)).Errors.Select(error => error.MemberNames.Single()).ToList(),
                services.GetServices<IAgreementKind>().Select(kind => kind.Name).ToList());
        }, commit: false);

        // Assert
        Assert.Equal([nameof(Agreement.Kind)], agreementErrors);
        Assert.Equal([nameof(AgreementType.Kind)], typeErrors);
        Assert.Equal(
            [AgreementKinds.RecurringService, AgreementKinds.BlockHours, AgreementKinds.Retainer, AgreementKinds.PerIncident, AgreementKinds.TimeAndMaterials, AgreementKinds.FixedPrice, AgreementKinds.Umbrella],
            kinds);
    }

    private static Task<CalendarTestHarness> CreateHarnessAsync()
        => CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddAgreementsCore();
                services.AddScoped<ICatalogEntryHandler<AgreementType>, AgreementTypeHandler>();
                services.AddScoped<ICatalogEntryHandler<AgreementAmendment>, AgreementAmendmentHandler>();
                services.AddScoped<ICatalogEntryHandler<Agreement>, AgreementHandler>();
                services.AddSingleton(Mock.Of<IClock>(value => value.UtcNow == AgreementsTests.Noon));
                services.AddSingleton<INumberSequence, InMemoryNumberSequence>();
            },
            AgreementsIndexSchema.CreateAsync,
            [new AgreementIndexProvider(), new AgreementTypeIndexProvider()],
            [AgreementsConstants.CollectionName]);
}
