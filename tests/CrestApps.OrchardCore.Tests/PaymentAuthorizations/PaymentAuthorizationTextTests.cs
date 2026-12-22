using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Recipes;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.PaymentAuthorizations;

/// <summary>
/// The text a payer signs: the site's own or the built-in draft, filled in as plain text, with a version that goes up
/// with every change and never comes back.
/// </summary>
public sealed class PaymentAuthorizationTextTests
{
    private const string Card = PaymentAuthorizationsConstants.Rails.Card;

    private readonly SiteSettings _site = new() { SiteName = "Contoso" };

    [Fact]
    public async Task TheBuiltInDraft_NamesThePayerTheMethodAndTheLimits()
    {
        // Act
        var text = await CreateTexts().RenderAsync(Create());

        // Assert
        Assert.Equal("default-1", text.Version);
        Assert.StartsWith("Fabrikam <b>Inc</b> authorizes Contoso to charge the saved card described below.", text.Text, StringComparison.Ordinal);
        Assert.Contains("Contoso Card, ending in 4242", text.Text, StringComparison.Ordinal);
        Assert.Contains("at most once in each calendar month", text.Text, StringComparison.Ordinal);
        Assert.Contains("any amount owed", text.Text, StringComparison.Ordinal);
        Assert.Contains("until this authorization is revoked", text.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("DRAFT", text.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", text.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSitesOwnText_IsUsed_WithItsVersion_AndAnUnknownRailHasNone()
    {
        // Arrange
        var settings = new PaymentAuthorizationSettings { CompanyName = "Contoso Services", RevocationInstructions = "Write to us." };
        var texts = CreateTexts();
        texts.SetTemplate(settings, Card, "First");
        texts.SetTemplate(settings, Card, "{{ Payer.Name }} pays {{ Company.Name }}. {{ RevocationInstructions }}\r\n");
        _site.Put(settings);
        var unknown = Create();
        unknown.Rail = "Unknown";

        // Act
        var text = await texts.RenderAsync(Create());

        // Assert
        Assert.Equal(("Fabrikam <b>Inc</b> pays Contoso Services. Write to us.", "2"), (text.Text, text.Version));
        Assert.Null(await texts.RenderAsync(unknown));
    }

    [Fact]
    public void AVersion_GoesUpWithAChange_AndIsNeverUsedAgain()
    {
        // Arrange
        var texts = CreateTexts();
        var settings = new PaymentAuthorizationSettings();

        // Act and assert
        Assert.True(texts.SetTemplate(settings, Card, "One"));
        Assert.False(texts.SetTemplate(settings, Card, "One\r\n"));
        Assert.Equal(1, settings.Templates[Card].Version);

        Assert.True(texts.SetTemplate(settings, Card, null));
        Assert.Null(settings.Templates[Card].Text);

        Assert.True(texts.SetTemplate(settings, Card, "Two"));
        Assert.Equal(2, settings.Templates[Card].Version);
    }

    [Fact]
    public async Task TheRecipeStep_ChangesOnlyWhatItNames_AndSavesNothingWhenATextIsBroken()
    {
        // Arrange
        _site.Put(new PaymentAuthorizationSettings { CompanyName = "Contoso Services", RetentionYears = 5 });
        var siteService = CreateSiteService();
        var step = new PaymentAuthorizationSettingsStep(siteService.Object, CreateTexts());

        // Act
        var good = await RunAsync(step, new JsonObject
        {
            ["name"] = PaymentAuthorizationsConstants.SettingsRecipeStep,
            ["Templates"] = new JsonArray(new JsonObject { ["Rail"] = Card, ["Text"] = "{{ Payer.Name }} agrees." }),
        });
        var saved = _site.GetOrCreate<PaymentAuthorizationSettings>();
        var broken = await RunAsync(step, new JsonObject
        {
            ["name"] = PaymentAuthorizationsConstants.SettingsRecipeStep,
            ["Templates"] = new JsonArray(new JsonObject { ["Rail"] = Card, ["Text"] = "{% if Payer %}" }),
        });
        var tooLong = await RunAsync(step, new JsonObject
        {
            ["name"] = PaymentAuthorizationsConstants.SettingsRecipeStep,
            ["RetentionYears"] = 0,
        });

        // Assert
        Assert.Empty(good.Errors);
        Assert.Equal(("Contoso Services", 5, 1), (saved.CompanyName, saved.RetentionYears, saved.Templates[Card].Version));
        Assert.Single(broken.Errors);
        Assert.Single(tooLong.Errors);
        siteService.Verify(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Once);
    }

    private static async Task<RecipeExecutionContext> RunAsync(PaymentAuthorizationSettingsStep step, JsonObject json)
    {
        var context = new RecipeExecutionContext { Name = PaymentAuthorizationsConstants.SettingsRecipeStep, Step = json };

        await step.ExecuteAsync(context);

        return context;
    }

    private static PaymentAuthorization Create()
        => new()
        {
            Payer = new PartyRef("Account", "fabrikam"),
            PayerName = "Fabrikam <b>Inc</b>",
            Rail = Card,
            MethodReference = "pm_1",
            MethodLabel = "Contoso Card",
            Last4 = "4242",
            SignerName = "Pat Payer",
            Scope = new PaymentAuthorizationScope
            {
                SourceScope = PaymentAuthorizationSourceScope.Any,
                MaxAmount = 100,
                Currency = "USD",
                Frequency = PaymentAuthorizationFrequency.Monthly,
                StartDate = new DateOnly(2026, 12, 1),
            },
        };

    private Mock<ISiteService> CreateSiteService()
    {
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(_site);
        siteService.Setup(service => service.LoadSiteSettingsAsync()).ReturnsAsync(_site);

        return siteService;
    }

    private DefaultPaymentAuthorizationTextService CreateTexts()
    {
        // The rails the feature registers.
        var rails = new ServiceCollection()
            .AddOptions()
            .AddPaymentAuthorizationsCore()
            .BuildServiceProvider()
            .GetRequiredService<IOptions<PaymentAuthorizationRailOptions>>();

        return new DefaultPaymentAuthorizationTextService(
            rails,
            CreateSiteService().Object,
            new Mock<ILocalClock>().Object,
            new PaymentAuthorizationDescriptions(rails, new PassThroughStringLocalizerFactory(), new PassThroughStringLocalizer<PaymentAuthorizationDescriptions>()),
            new PassThroughStringLocalizer<DefaultPaymentAuthorizationTextService>());
    }
}
