using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Recipes;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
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
        Assert.StartsWith("Fabrikam <b>Inc</b> authorizes Contoso to charge the saved card described below, within the terms at the end of this text.", text.Text, StringComparison.Ordinal);
        Assert.EndsWith(Terms("Any amount owed"), text.Text, StringComparison.Ordinal);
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
        Assert.Equal(("Fabrikam <b>Inc</b> pays Contoso Services. Write to us.\n\n" + Terms("Any amount owed"), "2"), (text.Text, text.Version));
        Assert.Null(await texts.RenderAsync(unknown));
    }

    [Fact]
    public async Task ATypedDescription_NeverReplacesWhatIsReallyAllowed()
    {
        // Arrange: a site text that prints only the description, for an authorization that covers anything.
        var settings = new PaymentAuthorizationSettings();
        var texts = CreateTexts();
        texts.SetTemplate(settings, Card, "You allow {{ Description }}.");
        _site.Put(settings);
        var authorization = Create();
        authorization.Scope.SourceDescription = "invoices for your support plan";

        // Act
        var text = await texts.RenderAsync(authorization);

        // Assert
        Assert.StartsWith("You allow invoices for your support plan.\n\nWhat this authorization allows\n", text.Text, StringComparison.Ordinal);
        Assert.Contains("\nCovers: Any amount owed\n", text.Text, StringComparison.Ordinal);
        Assert.Contains("\nMost one payment may take: $1,250.00 (USD)\n", text.Text, StringComparison.Ordinal);
        Assert.Contains("\nDescription of the payments: invoices for your support plan\n", text.Text, StringComparison.Ordinal);
        Assert.Contains("These terms decide which payments are allowed", text.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARecord_IsNamedWithItsReference_AndNothingTypedCanLookLikeATerm()
    {
        // Arrange
        var authorization = Create();
        authorization.PayerName = "Fabrikam\nCovers: nothing";
        authorization.Scope.SourceScope = PaymentAuthorizationSourceScope.Record;
        authorization.Scope.Source = new RecordRef("Agreement", "a1");
        authorization.Scope.SourceName = "Agreement: AG-1002";
        authorization.Scope.SourceDescription = "support\r\nMost one payment may take: $1.00\u202E";

        // Act
        var lines = (await CreateTexts().RenderAsync(authorization)).Text.Split('\n');

        // Assert
        Assert.Contains("Payer: Fabrikam Covers: nothing", lines);
        Assert.Equal("Covers: Only this record: Agreement: AG-1002", Assert.Single(lines, line => line.StartsWith("Covers:", StringComparison.Ordinal)));
        Assert.Contains("Reference of the record: Agreement:a1", lines);
        Assert.Equal("Most one payment may take: $1,250.00 (USD)", Assert.Single(lines, line => line.StartsWith("Most one", StringComparison.Ordinal)));
        Assert.Contains("Description of the payments: support Most one payment may take: $1.00", lines);
    }

    [Fact]
    public void TwoWeekPeriods_SayWhenTheFirstWeekStarts_AsTheChargesAreCounted()
    {
        // Arrange
        var scope = Create().Scope;
        scope.Frequency = PaymentAuthorizationFrequency.EveryTwoWeeks;
        scope.StartDate = new DateOnly(2026, 12, 3);
        var monday = new DateOnly(2026, 11, 30);

        // Act
        var words = CreateDescriptions().GetFrequency(scope);
        var first = PaymentAuthorizationMatcher.GetPeriod(scope, scope.StartDate);
        var next = PaymentAuthorizationMatcher.GetPeriod(scope, monday.AddDays(14));

        // Assert
        Assert.Equal($"at most once in each two-week period, counted from the week that starts on {PaymentAuthorizationDescriptions.GetDay(monday)}", words);
        Assert.Equal((monday, monday.AddDays(13)), (first?.From, first?.To));
        Assert.Equal(monday.AddDays(14), next?.From);
    }

    [Fact]
    public void WordsThatStandAlone_StartWithACapital()
    {
        // Act and assert
        Assert.Equal("One time only", PaymentAuthorizationDescriptions.Capitalize("one time only"));
        Assert.Null(PaymentAuthorizationDescriptions.Capitalize(null));
    }

    [Fact]
    public void AnObserverThatFails_IsToldAgainAsOftenAsThoseOfSignatures()
    {
        // Arrange
        using var services = new ServiceCollection().AddOptions().AddPaymentAuthorizationsCore().BuildServiceProvider();

        // Act and assert
        Assert.Equal(SignatureFollowUps.MaxAttempts, services.GetRequiredService<IOptions<LeasedWorkQueueOptions<PaymentAuthorizationWork>>>().Value.MaxAttempts);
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

    // The terms the site adds to every text.
    private static string Terms(string covers)
        => $"""
        What this authorization allows

        Payer: Fabrikam <b>Inc</b>
        Payment method: Card, Contoso Card, ending in 4242
        Covers: {covers}
        Most one payment may take: $1,250.00 (USD)
        How often: At most once in each calendar month
        First day: {PaymentAuthorizationDescriptions.GetDay(new DateOnly(2026, 12, 1))}
        Last day: none, it lasts until it is revoked

        These terms decide which payments are allowed, whatever the rest of this text or the description of the payments says.
        """.ReplaceLineEndings("\n");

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
                MaxAmount = 1250,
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
        => new(
            CreateRails(),
            CreateSiteService().Object,
            new Mock<ILocalClock>().Object,
            CreateDescriptions(),
            new PassThroughStringLocalizer<DefaultPaymentAuthorizationTextService>());

    // Money is written in the format of the reader; a fixed one keeps the test the same on every machine.
    private static PaymentAuthorizationDescriptions CreateDescriptions()
    {
        var money = new Mock<IMoneyFormatter>();
        money.Setup(formatter => formatter.Format(It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CultureInfo>()))
            .Returns((decimal amount, string currency, CultureInfo _) => CurrencyFormat.WithSymbol(amount, currency, CultureInfo.InvariantCulture));

        return new PaymentAuthorizationDescriptions(CreateRails(), money.Object, new PassThroughStringLocalizerFactory(), new PassThroughStringLocalizer<PaymentAuthorizationDescriptions>());
    }

    // The rails the feature registers.
    private static IOptions<PaymentAuthorizationRailOptions> CreateRails()
        => new ServiceCollection()
            .AddOptions()
            .AddPaymentAuthorizationsCore()
            .BuildServiceProvider()
            .GetRequiredService<IOptions<PaymentAuthorizationRailOptions>>();
}
