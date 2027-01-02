using System.Net;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Telnyx.Services;
using CrestApps.OrchardCore.Tests.OutboundRules;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Telnyx;

/// <summary>
/// The outbound rules ask Telnyx whose a number is and how it is registered for texts.
/// </summary>
public sealed class TelnyxNumberRegisterTests
{
    private const string Owned = """{ "data": [ { "phone_number": "+13055550101" } ] }""";
    private const string OwnedTollFree = """{ "data": [ { "phone_number": "+18335550101" } ] }""";

    private static readonly PhoneNumber _longCode = PhoneNumber.FromE164("+13055550101");
    private static readonly PhoneNumber _tollFree = PhoneNumber.FromE164("+18335550101");

    private readonly RecordingHttpMessageHandler _telnyx = new();
    private DateTime _nowUtc = new(2027, 1, 4, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ANumberOfTheAccount_IsTheSites_AndIsAskedAboutOnceAnHour()
    {
        // Arrange
        _telnyx.AlwaysRespondWith(HttpStatusCode.OK, Owned);
        var register = CreateRegister();

        // Act
        var first = await register.FindAsync(_longCode, TestContext.Current.CancellationToken);
        _nowUtc = _nowUtc.AddMinutes(59);
        var second = await register.FindAsync(_longCode, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(new CallerIdAnswer(CallerIdOwnership.Owned, true), first);
        Assert.Equal(first, second);
        Assert.Equal("/v2/phone_numbers?filter[phone_number]=+13055550101", Uri.UnescapeDataString(Assert.Single(_telnyx.Requests).Path));
    }

    [Fact]
    public async Task ANumberTheAccountDoesNotHave_IsNotTheSites_AndIsAskedAboutAgainAfterAMinute()
    {
        // Arrange
        _telnyx.RespondWith(HttpStatusCode.OK, """{ "data": [] }""").RespondWith(HttpStatusCode.OK, Owned);
        var register = CreateRegister();

        // Act
        var before = await register.FindAsync(_longCode, TestContext.Current.CancellationToken);
        _nowUtc = _nowUtc.AddMinutes(2);
        var bought = await register.FindAsync(_longCode, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((CallerIdOwnership.NotOwned, CallerIdOwnership.Owned), (before.Ownership, bought.Ownership));
    }

    [Theory]
    [InlineData("""{ "assignmentStatus": "ASSIGNED", "campaignId": "C1" }""", """{ "campaignStatus": "MNO_PROVISIONED", "status": "ACTIVE" }""", SenderRegistrationState.Registered)]
    [InlineData("""{ "assignmentStatus": "ASSIGNED", "campaignId": "C1" }""", """{ "campaignStatus": "TELNYX_FAILED" }""", SenderRegistrationState.Rejected)]
    [InlineData("""{ "assignmentStatus": "PENDING_ASSIGNMENT", "campaignId": "C1" }""", null, SenderRegistrationState.Pending)]
    [InlineData("""{ "assignmentStatus": "FAILED_ASSIGNMENT", "campaignId": "C1" }""", null, SenderRegistrationState.Rejected)]
    public async Task ALongCode_IsRegisteredWithItsCampaign(string assignment, string campaign, SenderRegistrationState expected)
    {
        // Arrange
        _telnyx.RespondWith(HttpStatusCode.OK, Owned).RespondWith(HttpStatusCode.OK, assignment);

        if (campaign is not null)
        {
            _telnyx.RespondWith(HttpStatusCode.OK, campaign);
        }

        // Act
        var fact = await AskAsync(CreateRegister(), _longCode);

        // Assert
        Assert.Equal((expected, "C1", false), (fact.State, fact.CampaignId, fact.IsLastKnown));
    }

    [Fact]
    public async Task ALongCodeOnNoCampaign_IsNotRegistered()
    {
        // Arrange
        _telnyx.RespondWith(HttpStatusCode.OK, Owned).RespondWith(HttpStatusCode.NotFound);

        // Act
        var fact = await AskAsync(CreateRegister(), _longCode);

        // Assert
        Assert.Equal(SenderRegistrationState.NotRegistered, fact.State);
    }

    [Theory]
    [InlineData("""{ "records": [] }""", SenderRegistrationState.NotRegistered)]
    [InlineData("""{ "records": [ { "verificationStatus": "Rejected" }, { "verificationStatus": "Verified" } ] }""", SenderRegistrationState.Registered)]
    [InlineData("""{ "records": [ { "verificationStatus": "Rejected" } ] }""", SenderRegistrationState.Rejected)]
    [InlineData("""{ "records": [ { "verificationStatus": "In Progress" } ] }""", SenderRegistrationState.Pending)]
    public async Task ATollFreeNumber_IsVerified(string requests, SenderRegistrationState expected)
    {
        // Arrange
        _telnyx.RespondWith(HttpStatusCode.OK, OwnedTollFree).RespondWith(HttpStatusCode.OK, requests);

        // Act
        var fact = await AskAsync(CreateRegister(), _tollFree);

        // Assert
        Assert.Equal(expected, fact.State);
    }

    [Fact]
    public async Task WhileTelnyxCannotBeAsked_TheLastAnswerIsGiven_WithItsAge()
    {
        // Arrange
        var registeredUtc = _nowUtc;
        _telnyx
            .RespondWith(HttpStatusCode.OK, Owned)
            .RespondWith(HttpStatusCode.OK, """{ "assignmentStatus": "ASSIGNED", "campaignId": "C1" }""")
            .RespondWith(HttpStatusCode.OK, """{ "campaignStatus": "MNO_PROVISIONED" }""")
            .AlwaysRespondWith(HttpStatusCode.BadRequest);
        var register = CreateRegister();
        await AskAsync(register, _longCode);
        _nowUtc = _nowUtc.AddHours(5);

        // Act
        var fact = await AskAsync(register, _longCode);

        // Assert
        Assert.Equal((SenderRegistrationState.Registered, true, registeredUtc), (fact.State, fact.IsLastKnown, fact.AsOfUtc));
    }

    [Fact]
    public async Task WithoutAnyAnswer_ItSaysSo()
    {
        // Arrange
        _telnyx.AlwaysRespondWith(HttpStatusCode.BadRequest);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateRegister().FindAsync(_longCode, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WithoutAnAccount_NothingIsAsked()
    {
        // Arrange
        var register = CreateRegister(apiKey: null);

        // Act
        var answer = await register.FindAsync(_longCode, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(answer);
        Assert.Empty(_telnyx.Requests);
    }

    private static Task<SenderRegistrationFact> AskAsync(ISenderRegistrationProvider provider, PhoneNumber number)
        => provider.FindAsync(number, TestContext.Current.CancellationToken);

    private TelnyxNumberRegister CreateRegister(string apiKey = "test-api-key")
    {
        var options = new TestOptionsMonitor<TelnyxOptions>(new TelnyxOptions { ApiBaseUrl = "https://api.telnyx.com/v2/", ApiKey = apiKey });
        var client = new TelnyxApiClient(
            new HttpClient(_telnyx) { BaseAddress = new Uri("https://api.telnyx.com/v2/") },
            options,
            new TelnyxApiRetryPolicy(TimeSpan.Zero),
            TestOutbound.Allowing.Legs,
            NullLogger<TelnyxApiClient>.Instance);
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => _nowUtc);

        return new TelnyxNumberRegister(
            client,
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            options,
            new DefaultPhoneNumberService(),
            clock.Object);
    }
}
