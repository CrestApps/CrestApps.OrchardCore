using CrestApps.Core;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.ContentTransfer;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Drivers;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Rates.ViewModels;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tests.Rates;

/// <summary>
/// Where other records meet rates: the default work role on the staff member's editor, and rate cards imported from a
/// file through ContentTransfer.
/// </summary>
public sealed class RatesIntegrationPointsTests
{
    [Fact]
    public async Task StaffDefaultRole_Saved()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync(services => services.AddScoped<StaffWorkRoleDisplayDriver>(provider => new StaffWorkRoleDisplayDriver(
            provider.GetRequiredService<WorkRoleStore>(),
            TestSecurity.Granting(RatesPermissions.ManageRates),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } },
            provider.GetRequiredService<IStringLocalizer<StaffWorkRoleDisplayDriver>>())));
        var role = await kit.AddRoleAsync("TECH", "Technician");
        var staff = new StaffMember { ItemId = "staff-1", DisplayName = "Pat" };
        var context = PostedFormUpdateModel.CreateContext(new StaffWorkRoleViewModel { DefaultWorkRoleId = role.ItemId });

        // Act
        await kit.Harness.RunAsync(services => services.GetRequiredService<StaffWorkRoleDisplayDriver>().UpdateAsync(staff, context));

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.True(staff.TryGet<StaffWorkRole>(out var saved));
        Assert.Equal(role.ItemId, saved.DefaultWorkRoleId);
    }

    [Fact]
    public async Task StaffDefaultRole_UnknownRole_Refused()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync(services => services.AddScoped<StaffWorkRoleDisplayDriver>(provider => new StaffWorkRoleDisplayDriver(
            provider.GetRequiredService<WorkRoleStore>(),
            TestSecurity.Granting(RatesPermissions.ManageRates),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } },
            provider.GetRequiredService<IStringLocalizer<StaffWorkRoleDisplayDriver>>())));
        var staff = new StaffMember { ItemId = "staff-1", DisplayName = "Pat" };
        var context = PostedFormUpdateModel.CreateContext(new StaffWorkRoleViewModel { DefaultWorkRoleId = "missing" });

        // Act
        await kit.Harness.RunAsync(services => services.GetRequiredService<StaffWorkRoleDisplayDriver>().UpdateAsync(staff, context));

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.False(staff.TryGet<StaffWorkRole>(out _));
    }

    [Fact]
    public async Task Import_InvalidRow_Fails_WithReason()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync(services => services.AddScoped<RateCardsImportTarget>());

        await kit.AddRoleAsync("TECH", "Technician");
        kit.AddStage("stage-onsite", "Onsite");

        var entry = new ContentTransferEntry { EntryId = "e1", ContentType = RateCardsImportTarget.TargetName };
        var batch = new ContentTransferImportBatch(entry,
        [
            Row(1, ("Card", "Standard 2027"), ("Currency", "USD"), ("EffectiveFrom", "2027-01-01"), ("DefaultRate", "120")),
            Row(2, ("Card", "Standard 2027"), ("WorkRole", "TECH"), ("Rate", "150")),
            Row(3, ("Card", "Standard 2027"), ("WorkRole", "TECH"), ("Stage", "Onsite"), ("Kind", "Multiplier"), ("Rate", "1.5")),
            Row(4, ("Card", "Standard 2027"), ("WorkRole", "WIZARD"), ("Rate", "500")),
            Row(5, ("Card", "Standard 2027"), ("Stage", "Onsite"), ("Rate", "lots")),
            Row(6, ("Card", "Broken"), ("Currency", "usd1"), ("DefaultRate", "10")),
        ]);

        // Act
        await kit.Harness.RunAsync(services => services.GetRequiredService<RateCardsImportTarget>().ImportAsync(batch, TestContext.Current.CancellationToken));

        // Assert
        var rows = batch.Rows.ToDictionary(row => row.RowIndex);

        Assert.False(rows[1].Failed);
        Assert.False(rows[2].Failed);
        Assert.False(rows[3].Failed);
        Assert.Contains("WIZARD", rows[4].Error);
        Assert.Contains("lots", rows[5].Error);
        Assert.True(rows[6].Failed);
        Assert.False(string.IsNullOrWhiteSpace(rows[6].Error));

        var cards = (await kit.Harness.RunAsync(async services => await services.GetRequiredService<IRateCardManager>().GetAllAsync())).ToList();
        var card = Assert.Single(cards);

        Assert.Equal("Standard 2027", card.Name);
        Assert.Equal(RateCardStatus.Draft, card.Status);
        Assert.Equal(120m, card.DefaultRate);
        Assert.Equal(new DateOnly(2027, 1, 1), card.EffectiveFrom);
        Assert.Equal(2, card.Lines.Count);
        Assert.Contains(card.Lines, line => line is { TimeStageId: "stage-onsite", Kind: RateLineKind.Multiplier, Value: 1.5m });
    }

    [Fact]
    public async Task Import_IntoActiveCard_Refused()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync(services => services.AddScoped<RateCardsImportTarget>());

        await kit.AddCardAsync(card =>
        {
            card.Name = "Standard";
            card.DefaultRate = 100m;
            card.Status = RateCardStatus.Active;
        });

        var batch = new ContentTransferImportBatch(
            new ContentTransferEntry { EntryId = "e1", ContentType = RateCardsImportTarget.TargetName },
            [Row(1, ("Card", "Standard"), ("DefaultRate", "999"))]);

        // Act
        await kit.Harness.RunAsync(services => services.GetRequiredService<RateCardsImportTarget>().ImportAsync(batch, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(batch.Rows[0].Failed);

        var card = Assert.Single(await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IRateCardManager>().GetAllAsync()).ToList()));

        Assert.Equal(100m, card.DefaultRate);
    }

    private static ContentTransferImportRow Row(int index, params (string Column, string Value)[] cells)
        => new(index, cells.Select(cell => KeyValuePair.Create(cell.Column, cell.Value)));
}
