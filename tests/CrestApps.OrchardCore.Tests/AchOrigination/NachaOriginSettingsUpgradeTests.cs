using CrestApps.Core;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// The bank file settings accounts carried move to originators, once each, however often and wherever the move stops.
/// </summary>
public sealed class NachaOriginSettingsUpgradeTests
{
    [Fact]
    public async Task RunAsync_StoppedHalfway_GoesOnWhereItStopped_AndMakesOneOriginatorPerAccount()
    {
        // Arrange
        var context = new AchOriginationTestContext();
        var accounts = await AddAccountsAsync(context, 30);
        var step = new NachaOriginSettingsUpgradeStep(context.Banking.Manager);

        // Act
        var firstDone = await step.RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken);
        var afterFirst = context.Profiles.Entries.Count;

        // Stopped: another run starts with new services, as after a restart.
        var secondDone = await new NachaOriginSettingsUpgradeStep(context.Banking.Manager).RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken);
        var afterSecond = context.Profiles.Entries.Count;
        var thirdDone = await step.RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((false, 25), (firstDone, afterFirst));
        Assert.Equal((true, 30), (secondDone, afterSecond));
        Assert.True(thirdDone);
        Assert.Equal(accounts.Select(account => account.ItemId).Order(), context.Profiles.Entries.Select(profile => profile.BankAccountId).Order());
        Assert.Equal(30, context.Profiles.Entries.Select(profile => profile.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(accounts, account => Assert.False(NachaOriginSettingsUpgrade.IsNeeded(account)));
    }

    [Fact]
    public async Task ConvertAsync_WhenTheOriginatorWasSavedButTheAccountWasNot_AddsNoSecondOne()
    {
        // Arrange: the state a site is in when it stops between the two.
        var context = new AchOriginationTestContext();
        var account = Assert.Single(await AddAccountsAsync(context, 1));
        await context.Banking.Manager.UpdateAsync(account, cancellationToken: TestContext.Current.CancellationToken);
        var profile = Assert.Single(context.Profiles.Entries);
        profile.CompanyEntryDescription = "SALARY";
        account.Put(Settings());

        // Act
        await new NachaOriginSettingsUpgrade(context.ProfileManager).ConvertAsync(account, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("SALARY", Assert.Single(context.Profiles.Entries).CompanyEntryDescription);
        Assert.False(NachaOriginSettingsUpgrade.IsNeeded(account));
    }

    [Fact]
    public async Task ConvertAsync_KeepsEveryValue_AndAnAccountThatWasOffStaysOff()
    {
        // Arrange
        var context = new AchOriginationTestContext();
        var account = Assert.Single(await AddAccountsAsync(context, 1, settings =>
        {
            settings.Enabled = false;
            settings.IncludeOffset = true;
            settings.ImmediateDestination = "011000015";
        }));

        // Act
        await context.Banking.Manager.UpdateAsync(account, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var profile = Assert.Single(context.Profiles.Entries);
        Assert.Equal((false, true, "011000015", "1123456789", "CONTOSO LTD", "1123456789", "PAYROLL"), (profile.IsEnabled, profile.IncludeOffset, profile.ImmediateDestination, profile.ImmediateOrigin, profile.CompanyName, profile.CompanyIdentification, profile.CompanyEntryDescription));
        Assert.False(profile.AllowSameDay);
        Assert.Null(await context.ProfileService.FindForAccountAsync(account, TestContext.Current.CancellationToken));
        Assert.Equal("PAYROLL", await context.ProfileService.FindEntryDescriptionAsync(account, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task FindForAccountAsync_BeforeTheMoveReachedTheAccount_MovesItThen()
    {
        // Arrange
        var context = new AchOriginationTestContext();
        var account = Assert.Single(await AddAccountsAsync(context, 1));

        // Act
        var profile = await context.ProfileService.FindForAccountAsync(account, TestContext.Current.CancellationToken);
        var again = await context.ProfileService.FindForAccountAsync(account, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(account.ItemId, profile.BankAccountId);
        Assert.Same(profile, again);
        Assert.Single(context.Profiles.Entries);
    }

    private static async Task<List<BankAccount>> AddAccountsAsync(AchOriginationTestContext context, int count, Action<NachaOriginSettings> change = null)
    {
        var accounts = new List<BankAccount>();

        for (var index = 0; index < count; index++)
        {
            // All with one name: the originators' names still differ.
            var account = await context.Banking.CreateAsync("90000000" + index, name: "Operating");
            var settings = Settings();

            change?.Invoke(settings);
            account.Put(settings);
            accounts.Add(account);
        }

        return accounts;
    }

    private static NachaOriginSettings Settings()
        => new()
        {
            Enabled = true,
            ImmediateOrigin = "1123456789",
            ImmediateOriginName = "CONTOSO LTD",
            CompanyName = "CONTOSO LTD",
            CompanyIdentification = "1123456789",
            CompanyEntryDescription = "PAYROLL",
        };
}
