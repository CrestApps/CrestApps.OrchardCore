using CrestApps.OrchardCore.Banking.EftOrigination.Deployments;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Recipes;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.EftOrigination;

/// <summary>
/// EFT originators: what is refused, and that they move between sites.
/// </summary>
public sealed class EftOriginatorProfileTests
{
    [Fact]
    public async Task ASecondOriginatorOfAnAccount_IsRefusedWhileTheFirstIsOn()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var second = Another((await context.OriginAsync()).ItemId);

        // Act
        var refused = await context.ProfileManager.ValidateAsync(second, TestContext.Current.CancellationToken);
        second.IsEnabled = false;
        var off = await context.ProfileManager.ValidateAsync(second, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("Turn it off first", Assert.Single(refused.Errors).ErrorMessage, StringComparison.Ordinal);
        Assert.True(off.Succeeded);
    }

    [Theory]
    [InlineData(nameof(EftOriginatorProfile.OriginatorId))]
    [InlineData(nameof(EftOriginatorProfile.DestinationDataCentre))]
    [InlineData(nameof(EftOriginatorProfile.ShortName))]
    [InlineData(nameof(EftOriginatorProfile.LongName))]
    [InlineData(nameof(EftOriginatorProfile.TransactionCode))]
    [InlineData(nameof(EftOriginatorProfile.FirstFileCreationNumber))]
    [InlineData(nameof(EftOriginatorProfile.MaxFileCredits))]
    [InlineData(nameof(EftOriginatorProfile.BankAccountId))]
    public async Task AWrongValue_IsRefusedNextToItsField(string member)
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var profile = Another((await context.OriginAsync()).ItemId);
        profile.IsEnabled = false;

        switch (member)
        {
            case nameof(EftOriginatorProfile.OriginatorId):
                profile.OriginatorId = "CONTOSO-01";
                break;
            case nameof(EftOriginatorProfile.DestinationDataCentre):
                profile.DestinationDataCentre = "610";
                break;
            case nameof(EftOriginatorProfile.ShortName):
                profile.ShortName = "More than fifteen";
                break;
            case nameof(EftOriginatorProfile.LongName):
                profile.LongName = " ";
                break;
            case nameof(EftOriginatorProfile.TransactionCode):
                profile.TransactionCode = "45";
                break;
            case nameof(EftOriginatorProfile.FirstFileCreationNumber):
                profile.FirstFileCreationNumber = 10_000;
                break;
            case nameof(EftOriginatorProfile.MaxFileCredits):
                profile.MaxFileCredits = 0;
                break;
            default:
                // An American account can't send a Canadian file.
                profile.BankAccountId = (await context.Banking.CreateAsync("900000001")).ItemId;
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
        var source = new EftOriginationTestContext();
        var origin = await source.OriginAsync(profile =>
        {
            profile.DirectClearerUserId = "USER01";
            profile.TransactionCode = "460";
            profile.FirstFileCreationNumber = 12;
            profile.MaxFileCredits = 5000.25m;
        });
        var step = await RecipeRoundTrip.ExportAsync(new EftOriginatorProfilesDeploymentSource(source.ProfileManager), new EftOriginatorProfilesDeploymentStep());
        var target = new EftOriginationTestContext();
        var account = await target.Banking.CreateCanadianAsync("7654321", name: "Payroll funding");
        account.ItemId = origin.ItemId;

        // Act
        var errors = await RecipeRoundTrip.RunAsync(new EftOriginatorProfilesRecipeStep(target.ProfileManager), step);
        var errorsAgain = await RecipeRoundTrip.RunAsync(new EftOriginatorProfilesRecipeStep(target.ProfileManager), step);

        // Assert
        Assert.Empty(errors);
        Assert.Empty(errorsAgain);
        var imported = Assert.Single(target.Profiles.Entries);
        Assert.Equal(
            ("Payroll", true, origin.ItemId, "CONTOSO001", "00610", "CONTOSO", "Contoso Ltd"),
            (imported.Name, imported.IsEnabled, imported.BankAccountId, imported.OriginatorId, imported.DestinationDataCentre, imported.ShortName, imported.LongName));
        Assert.Equal(("USER01", "460", 12, 5000.25m), (imported.DirectClearerUserId, imported.TransactionCode, imported.FirstFileCreationNumber, imported.MaxFileCredits));
    }

    private static EftOriginatorProfile Another(string bankAccountId)
    {
        var profile = new EftOriginatorProfile { ItemId = "another" };

        EftOriginationTestContext.Fill(profile, bankAccountId);
        profile.Name = "Second";

        return profile;
    }
}
