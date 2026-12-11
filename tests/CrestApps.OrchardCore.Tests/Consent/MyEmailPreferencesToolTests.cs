using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.AI;
using CrestApps.OrchardCore.Consent.Unsubscribe;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Users;
using PassThroughLocalizer = CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<CrestApps.OrchardCore.Consent.ConsentAIToolsStartup>;

namespace CrestApps.OrchardCore.Tests.Consent;

/// <summary>
/// The self-service e-mail preference tools act only for the signed-in person, on their own account e-mail once the account
/// has confirmed it (the proof the sign-up widget uses), never take an address, change choices through the same sources as
/// the e-mail preferences page with the account as the proof, and never opt anyone back into all marketing.
/// </summary>
public sealed class MyEmailPreferencesToolTests
{
    private const string Address = "sam@example.com";

    private readonly Mock<IEmailPreferenceSource> _source = new();
    private readonly Mock<IConsentService> _consent = new();
    private readonly List<(string Channel, string Address, ConsentChange Change)> _recorded = [];
    private readonly List<EmailPreferenceContext> _contexts = [];

    public MyEmailPreferencesToolTests()
    {
        _source.Setup(source => source.ListAsync(Address, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new EmailPreferenceChoice { Scope = new UnsubscribeScope { Kind = "MailingList", Id = "news" }, Title = "Weekly news", IsOn = true },
            new EmailPreferenceChoice { Scope = new UnsubscribeScope { Kind = "MailingList", Id = "offers" }, Title = "Offers", IsOn = false },
        ]);
        _source.Setup(source => source.SetAsync(Address, It.IsAny<UnsubscribeScope>(), It.IsAny<bool>(), It.IsAny<EmailPreferenceContext>(), It.IsAny<CancellationToken>()))
            .Callback((string _, UnsubscribeScope _, bool _, EmailPreferenceContext context, CancellationToken _) => _contexts.Add(context))
            .ReturnsAsync((string _, UnsubscribeScope scope, bool on, EmailPreferenceContext _, CancellationToken _) => scope.Id == "offers" ? EmailPreferenceChange.ConfirmationSent : EmailPreferenceChange.Changed);
        _consent.Setup(consent => consent.GetAsync(It.IsAny<ConsentQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(ConsentStatus.NotOptedOut);
        _consent.Setup(consent => consent.RecordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<ConsentChange>(), It.IsAny<CancellationToken>()))
            .Callback((string channel, string address, ConsentChange change, CancellationToken _) => _recorded.Add((channel, address, change)))
            .Returns(Task.CompletedTask);
    }

    public static TheoryData<string> ToolNames => new()
    {
        ListMyEmailPreferencesTool.TheName,
        UpdateMyEmailPreferencesTool.TheName,
    };

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        // Act
        var result = await InvokeAsync(toolName, Build(signedIn: false), Arguments(toolName));

        // Assert
        Assert.Equal(MyEmailPreferencesToolBase.NotSignedInMessage, result);
        Assert.Empty(_source.Invocations);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesAnAccountWhoseEmailIsNotConfirmed(string toolName)
    {
        // Act
        var result = await InvokeAsync(toolName, Build(confirmed: false), Arguments(toolName));

        // Assert
        Assert.Equal(MyEmailPreferencesToolBase.UnconfirmedMessage, result);
        Assert.Empty(_source.Invocations);
        Assert.Empty(_recorded);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_NeverTakesAnAddress(string toolName)
    {
        // Arrange
        var arguments = Arguments(toolName);
        arguments["email"] = "someone.else@example.com";

        // Act
        var result = await InvokeAsync(toolName, Build(), arguments);

        // Assert
        Assert.StartsWith("Nothing was done: 'email' is not an argument", result, StringComparison.Ordinal);
        Assert.Empty(_source.Invocations);
    }

    [Fact]
    public async Task ListMyEmailPreferences_ShowsTheChoicesOfTheAccountsOwnAddress()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListMyEmailPreferencesTool.TheName, Build(accountEmail: "Sam@Example.com"), []));

        // Assert
        var choices = json.GetProperty("choices").EnumerateArray().ToArray();

        Assert.Equal(Address, json.GetProperty("email").GetString());
        Assert.Equal(["MailingList:news", "MailingList:offers"], choices.Select(choice => choice.GetProperty("key").GetString()));
        Assert.True(choices[0].GetProperty("isOn").GetBoolean());
        Assert.False(json.GetProperty("allMarketingStopped").GetBoolean());
        _consent.Verify(consent => consent.GetAsync(It.Is<ConsentQuery>(query => query.Address == Address && query.Purpose == ConsentPurposes.Marketing && query.Channel == ConsentChannels.Email), It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task UpdateMyEmailPreferences_SwitchesTheChoices_WithTheAccountAsTheProof()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(UpdateMyEmailPreferencesTool.TheName, Build(), new()
        {
            ["changes"] = new object[]
            {
                new Dictionary<string, object> { ["key"] = "MailingList:news", ["on"] = false },
                new Dictionary<string, object> { ["key"] = "MailingList:offers", ["on"] = true },
            },
        }));

        // Assert
        var results = json.GetProperty("changes").EnumerateArray().ToDictionary(change => change.GetProperty("key").GetString(), change => change.GetProperty("result").GetString());

        Assert.Equal("off", results["MailingList:news"]);
        Assert.Equal("confirmationSent", results["MailingList:offers"]);
        Assert.Equal(2, _contexts.Count);
        Assert.All(_contexts, context =>
        {
            Assert.Equal(EmailPreferenceOrigins.Assistant, context.Origin);
            Assert.Equal(AgentToolTestContext.UserId, context.UserId);
            Assert.True(context.AddressProvenByAccount);
            Assert.Equal(UpdateMyEmailPreferencesTool.ConsentForm, context.Form);
        });
        Assert.Contains("You no longer get Weekly news.", json.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Empty(_recorded);
    }

    [Fact]
    public async Task UpdateMyEmailPreferences_LeavesAChoiceAlreadyAsAsked_AndRefusesAKeyThatIsNotTheirs()
    {
        // Arrange
        var services = Build();

        // Act
        var unchanged = AgentToolTestContext.ReadJson(await InvokeAsync(UpdateMyEmailPreferencesTool.TheName, services, new()
        {
            ["changes"] = new object[] { new Dictionary<string, object> { ["key"] = "MailingList:news", ["on"] = true } },
        }));
        var unknown = await InvokeAsync(UpdateMyEmailPreferencesTool.TheName, services, new()
        {
            ["changes"] = new object[] { new Dictionary<string, object> { ["key"] = "MailingList:other", ["on"] = true } },
        });

        // Assert
        Assert.Equal("unchanged", Assert.Single(unchanged.GetProperty("changes").EnumerateArray()).GetProperty("result").GetString());
        Assert.Equal("Nothing was changed: 'MailingList:other' is not one of your choices. Use listMyEmailPreferences for their keys.", unknown);
        Assert.Empty(_contexts);
    }

    [Fact]
    public async Task UpdateMyEmailPreferences_StopsAllMarketingForTheAccountsOwnAddress()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(UpdateMyEmailPreferencesTool.TheName, Build(), new() { ["stopAllMarketing"] = true }));

        // Assert
        var (channel, address, change) = Assert.Single(_recorded);

        Assert.True(json.GetProperty("allMarketingStopped").GetBoolean());
        Assert.Equal(ConsentChannels.Email, channel);
        Assert.Equal(Address, address);
        Assert.True(change.OptedOut);
        Assert.Equal(ConsentPurposes.Marketing, change.Purpose);
        Assert.Equal(UpdateMyEmailPreferencesTool.ConsentSource, change.Source);
        Assert.Empty(_contexts);
    }

    [Fact]
    public void Startup_RegistersBothToolsAsSelectable_TheUpdateAskingForApproval_OnTheConsentFeature()
    {
        // Arrange
        var services = new ServiceCollection();

        new ConsentAIToolsStartup(new PassThroughLocalizer()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        // Act
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var feature = typeof(ConsentAIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();
        var required = typeof(ConsentAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        Assert.Equal(2, tools.Count);
        Assert.False(tools[ListMyEmailPreferencesTool.TheName].RequiresApproval);
        Assert.True(tools[UpdateMyEmailPreferencesTool.TheName].RequiresApproval);
        Assert.All(tools.Values, tool =>
        {
            Assert.True(tool.IsSelectable());
            Assert.Equal("E-mail Preferences", tool.Category);
            Assert.False(string.IsNullOrWhiteSpace(tool.Title));
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        });
        Assert.Equal(ConsentConstants.Features.Consent, feature.FeatureName);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
    }

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName == UpdateMyEmailPreferencesTool.TheName
            ? new() { ["stopAllMarketing"] = true }
            : [];

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName == UpdateMyEmailPreferencesTool.TheName
            ? new UpdateMyEmailPreferencesTool()
            : new ListMyEmailPreferencesTool();

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }

    private ServiceProvider Build(bool signedIn = true, bool confirmed = true, string accountEmail = Address)
    {
        var services = AgentToolTestContext.CreateServices(signedIn);
        var user = Mock.Of<IUser>();
        var users = new Mock<UserManager<IUser>>(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);

        users.Setup(manager => manager.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(user);
        users.Setup(manager => manager.IsEmailConfirmedAsync(user)).ReturnsAsync(confirmed);
        users.Setup(manager => manager.GetEmailAsync(user)).ReturnsAsync(accountEmail);

        services.AddSingleton(users.Object);
        services.AddSingleton(_source.Object);
        services.AddSingleton(_consent.Object);

        return services.BuildServiceProvider();
    }
}
