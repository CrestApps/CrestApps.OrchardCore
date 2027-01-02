using System.Text.Json;
using System.Text.Json.Nodes;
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
    [InlineData(nameof(Cpa005OriginatorSettings.OriginatorId), "CONTOSO-01")]
    [InlineData(nameof(Cpa005OriginatorSettings.DestinationDataCentre), "610")]
    [InlineData(nameof(Cpa005OriginatorSettings.ShortName), "More than fifteen")]
    [InlineData(nameof(Cpa005OriginatorSettings.ShortName), "\u0391\u03bb\u03ad\u03be\u03b7\u03c2")]
    [InlineData(nameof(Cpa005OriginatorSettings.LongName), " ")]
    [InlineData(nameof(Cpa005OriginatorSettings.DirectClearerUserId), "ELEVENCHARS")]
    [InlineData(nameof(Cpa005OriginatorSettings.TransactionCode), "45")]
    [InlineData(nameof(Cpa005OriginatorSettings.TestFileNumber), "TESTS")]
    [InlineData(nameof(Cpa005OriginatorSettings.FirstLine), "\u0391")]
    [InlineData(nameof(Cpa005OriginatorSettings.FirstFileCreationNumber), 10_000)]
    [InlineData(nameof(Cpa005OriginatorSettings.MaxDaysAhead), 174)]
    public async Task AWrongCanadianValue_IsRefusedNextToItsField(string member, object value)
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var account = await context.Banking.CreateCanadianAsync();
        var profile = Another(account.ItemId, settings => typeof(Cpa005OriginatorSettings).GetProperty(member)!.SetValue(settings, value));

        // Act
        var result = await context.ProfileManager.ValidateAsync(profile, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([member], Assert.Single(result.Errors).MemberNames);
    }

    [Theory]
    [InlineData(nameof(EftOriginatorProfile.MaxFileCredits))]
    [InlineData(nameof(EftOriginatorProfile.BankAccountId))]
    [InlineData(nameof(EftOriginatorProfile.Format))]
    public async Task AWrongValue_IsRefusedNextToItsField(string member)
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var profile = Another((await context.Banking.CreateCanadianAsync()).ItemId);

        switch (member)
        {
            case nameof(EftOriginatorProfile.MaxFileCredits):
                profile.MaxFileCredits = 0;
                break;
            case nameof(EftOriginatorProfile.Format):
                profile.Format = "Unknown";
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
        var origin = await source.OriginAsync(
            settings =>
            {
                settings.DirectClearerUserId = "USER01";
                settings.TransactionCode = "460";
                settings.FirstFileCreationNumber = 12;
                settings.FirstLine = "$$FIRST$$";
                settings.TestFileNumber = "TEST";
                settings.MaxDaysAhead = 45;
                settings.IsOneDirection = true;
            },
            limit: 5000.25m);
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
        var settings = EftOriginationTestContext.SettingsOf(imported);
        Assert.Equal(("Payroll", true, origin.ItemId, "Cpa005", 5000.25m), (imported.Name, imported.IsEnabled, imported.BankAccountId, imported.Format, imported.MaxFileCredits));
        Assert.Equal(("CONTOSO001", "00610", "CONTOSO", "Contoso Ltd"), (settings.OriginatorId, settings.DestinationDataCentre, settings.ShortName, settings.LongName));
        Assert.Equal(("USER01", "460", 12), (settings.DirectClearerUserId, settings.TransactionCode, settings.FirstFileCreationNumber));
        Assert.Equal(("$$FIRST$$", "TEST", 45, true), (settings.FirstLine, settings.TestFileNumber, settings.MaxDaysAhead, settings.IsOneDirection));
    }

    [Fact]
    public async Task ARecipe_TrimsEveryText_KeepsWhatItLeavesOut_AndPicksTheOnlyFormat()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var account = await context.Banking.CreateCanadianAsync();

        static JsonObject Settings(JsonObject settings)
            => new() { [nameof(Cpa005OriginatorSettings)] = settings };

        // Act: as a site does, whose recipe step hands a new entry and a change to the manager's handlers.
        var created = await context.ProfileManager.NewAsync(new JsonObject
        {
            ["Name"] = " Payroll ",
            ["BankAccountId"] = $" {account.ItemId} ",
            ["Properties"] = Settings(new JsonObject
            {
                ["OriginatorId"] = " CONTOSO001 ",
                ["DestinationDataCentre"] = "00610 ",
                ["ShortName"] = " CONTOSO",
                ["LongName"] = " Contoso Ltd ",
            }),
        }, TestContext.Current.CancellationToken);
        await context.ProfileManager.CreateAsync(created, TestContext.Current.CancellationToken);
        await context.ProfileManager.UpdateAsync(created, new JsonObject { ["Properties"] = Settings(new JsonObject { ["ShortName"] = " CONTOSO 2 " }) }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True((await context.ProfileManager.ValidateAsync(created, TestContext.Current.CancellationToken)).Succeeded);
        var imported = Assert.Single(context.Profiles.Entries);
        var settings = EftOriginationTestContext.SettingsOf(imported);
        Assert.Equal(("Payroll", account.ItemId, "Cpa005"), (imported.Name, imported.BankAccountId, imported.Format));
        Assert.Equal(("CONTOSO001", "00610", "CONTOSO 2", "Contoso Ltd"), (settings.OriginatorId, settings.DestinationDataCentre, settings.ShortName, settings.LongName));
    }

    [Fact]
    public async Task TheRecipeSchema_DescribesTheFormatAndItsSettings()
    {
        // Arrange
        var step = new EftOriginatorProfilesRecipeStepSchema([new Cpa005SettingsSchema()]);

        // Act
        var schema = JsonSerializer.SerializeToNode(await step.GetSchemaAsync(TestContext.Current.CancellationToken));

        // Assert
        var originator = schema!["properties"]!["Originators"]!["items"]!["properties"]!.AsObject();
        Assert.True(originator.ContainsKey("Format"));
        Assert.Equal(
            typeof(Cpa005OriginatorSettings).GetProperties().Select(property => property.Name).Order(StringComparer.Ordinal),
            originator["Properties"]!["properties"]![nameof(Cpa005OriginatorSettings)]!["properties"]!.AsObject().Select(property => property.Key).Order(StringComparer.Ordinal));
    }

    private static EftOriginatorProfile Another(string bankAccountId, Action<Cpa005OriginatorSettings> change = null)
    {
        var profile = new EftOriginatorProfile { ItemId = "another" };

        EftOriginationTestContext.Fill(profile, bankAccountId, change);
        profile.Name = "Second";

        return profile;
    }
}
