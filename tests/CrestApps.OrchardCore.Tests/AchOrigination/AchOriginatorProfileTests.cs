using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Deployments;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Recipes;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// ACH originators: what is refused, and that they move between sites.
/// </summary>
public sealed class AchOriginatorProfileTests
{
    [Fact]
    public async Task ASecondOriginatorOfAnAccount_IsRefusedWhileTheFirstIsOn()
    {
        // Arrange
        var context = new AchOriginationTestContext();
        var first = await context.OriginatorAsync();
        var second = Copy(first, "Second");

        // Act
        var refused = await context.ProfileManager.ValidateAsync(second, TestContext.Current.CancellationToken);
        second.IsEnabled = false;
        var off = await context.ProfileManager.ValidateAsync(second, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("Turn it off first", Assert.Single(refused.Errors).ErrorMessage, StringComparison.Ordinal);
        Assert.True(off.Succeeded);
    }

    [Theory]
    [InlineData(nameof(AchOriginatorProfile.OriginatingRoutingNumber))]
    [InlineData(nameof(AchOriginatorProfile.ImmediateDestination))]
    [InlineData(nameof(AchOriginatorProfile.CompanyName))]
    [InlineData(nameof(AchOriginatorProfile.ImmediateOrigin))]
    [InlineData(nameof(AchOriginatorProfile.MaxDayDebits))]
    [InlineData(nameof(AchOriginatorProfile.UnauthorizedReturnRateLimit))]
    [InlineData(nameof(AchOriginatorProfile.TransportName))]
    [InlineData(nameof(AchOriginatorProfile.BankAccountId))]
    public async Task AWrongValue_IsRefusedNextToItsField(string member)
    {
        // Arrange
        var context = new AchOriginationTestContext();
        var profile = Copy(await context.OriginatorAsync(), "Second");
        profile.IsEnabled = false;

        switch (member)
        {
            case nameof(AchOriginatorProfile.OriginatingRoutingNumber):
                profile.OriginatingRoutingNumber = "021000022";
                break;
            case nameof(AchOriginatorProfile.ImmediateDestination):
                profile.ImmediateDestination = "12345";
                break;
            case nameof(AchOriginatorProfile.CompanyName):
                profile.CompanyName = "A name of more than sixteen";
                break;
            case nameof(AchOriginatorProfile.ImmediateOrigin):
                profile.ImmediateOrigin = " ";
                break;
            case nameof(AchOriginatorProfile.MaxDayDebits):
                profile.MaxDayDebits = 0;
                break;
            case nameof(AchOriginatorProfile.UnauthorizedReturnRateLimit):
                profile.UnauthorizedReturnRateLimit = 101;
                break;
            case nameof(AchOriginatorProfile.TransportName):
                profile.TransportName = "Gone";
                break;
            default:
                // A person's account never sends the business's files.
                profile.BankAccountId = (await context.AccountAsync()).ItemId;
                break;
        }

        // Act
        var result = await context.ProfileManager.ValidateAsync(profile, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([member], Assert.Single(result.Errors).MemberNames);
    }

    [Fact]
    public async Task RoundTrip_CarriesEveryValue_AndRunsTwice()
    {
        // Arrange
        var source = new AchOriginationTestContext();
        var profile = await source.OriginatorAsync(change: profile =>
        {
            profile.AllowSameDay = true;
            profile.MaxFileCredits = 5000.25m;
            profile.UnauthorizedReturnRateLimit = 0.4m;
            profile.CompanyDiscretionaryData = "BRANCH 1";
        });
        var step = await RecipeRoundTrip.ExportAsync(new AchOriginatorProfilesDeploymentSource(source.ProfileManager), new AchOriginatorProfilesDeploymentStep());
        var target = new AchOriginationTestContext();
        var account = await target.Banking.CreateAsync("900000001", name: "Payroll funding");
        account.ItemId = profile.BankAccountId;

        // Act
        var errors = await RecipeRoundTrip.RunAsync(new AchOriginatorProfilesRecipeStep(target.ProfileManager), step);
        var errorsAgain = await RecipeRoundTrip.RunAsync(new AchOriginatorProfilesRecipeStep(target.ProfileManager), step);

        // Assert
        Assert.Empty(errors);
        Assert.Empty(errorsAgain);
        var imported = Assert.Single(target.Profiles.Entries);
        Assert.Equal((profile.Name, true, true, 5000.25m, 0.4m, "BRANCH 1", "1123456789"), (imported.Name, imported.IsEnabled, imported.AllowSameDay, imported.MaxFileCredits, imported.UnauthorizedReturnRateLimit, imported.CompanyDiscretionaryData, imported.ImmediateOrigin));
    }

    [Fact]
    public async Task ABankAccountOfAnOriginatorOrAnEntry_IsInUse()
    {
        // Arrange
        var context = new AchOriginationTestContext();
        var profile = await context.OriginatorAsync();
        var payee = await context.AccountAsync();
        var free = await context.AccountAsync("5550001112222", "lee");
        await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, "group-1", AchOriginationTestContext.Entry(payee, "p1", 10m)), TestContext.Current.CancellationToken);
        var usage = new AchOriginationBankAccountUsage(context.Profiles, context.Entries, RecipeRoundTrip.Localizer<AchOriginationBankAccountUsage>());
        var origin = await context.Banking.Manager.FindByIdAsync(profile.BankAccountId, TestContext.Current.CancellationToken);

        // Act + Assert
        Assert.NotNull(await usage.GetUsageAsync(origin, TestContext.Current.CancellationToken));
        Assert.NotNull(await usage.GetUsageAsync(payee, TestContext.Current.CancellationToken));
        Assert.Null(await usage.GetUsageAsync(free, TestContext.Current.CancellationToken));
    }

    private static AchOriginatorProfile Copy(AchOriginatorProfile profile, string name)
        => new()
        {
            ItemId = "copy",
            Name = name,
            IsEnabled = true,
            BankAccountId = profile.BankAccountId,
            ImmediateOrigin = profile.ImmediateOrigin,
            CompanyName = profile.CompanyName,
            CompanyIdentification = profile.CompanyIdentification,
        };
}
