using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.OutboundRules;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The dialer describes each call to the outbound rules, and follows their answer.
/// </summary>
public sealed class DialerEligibilityServiceTests
{
    private const string Number = "+14255551212";

    [Fact]
    public async Task ActivityWithoutANumber_HasNoDestination()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await harness.EvaluateAsync(Profile(), Activity(number: null));

        // Assert
        Assert.False(result.IsEligible);
        Assert.Equal(DialerSuppressionReason.NoDestination, result.Reason);
        Assert.Empty(harness.Outbound.Records);
    }

    // An activity copies its contact's number when it is created and nothing refreshed it, so a record loaded before its
    // contact had a number told the agent "The activity has no destination to dial" on a contact that plainly has one.
    [Fact]
    public async Task ActivityWithoutANumber_WhoseContactHasOneNow_IsDialedAtIt()
    {
        // Arrange
        var harness = new Harness();
        harness.SetContact(new ContactMethodSet([new ContactPhoneNumber { PhoneNumber = Number, Type = ContactPhoneTypes.Cell }], []));
        var activity = Activity(number: null, contactId: "contact1");

        // Act
        var result = await harness.EvaluateAsync(Profile(), activity);

        // Assert
        Assert.True(result.IsEligible);
        Assert.Equal(Number, activity.PreferredDestination);
    }

    [Fact]
    public async Task ActivityAndContactWithoutANumber_HaveNoDestination()
    {
        // Arrange
        var harness = new Harness();
        harness.SetContact(ContactMethodSet.Empty);

        // Act
        var result = await harness.EvaluateAsync(Profile(), Activity(number: null, contactId: "contact1"));

        // Assert
        Assert.Equal(DialerSuppressionReason.NoDestination, result.Reason);
    }

    // A number that can't be read can't be compared with a do-not-call list, which would then answer "not listed".
    [Fact]
    public async Task NumberThatCannotBeRead_IsNotDialed()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await harness.EvaluateAsync(Profile(), Activity("not a number"));

        // Assert
        Assert.Equal(DialerSuppressionReason.NoDestination, result.Reason);
        Assert.Empty(harness.Outbound.Records);
    }

    [Fact]
    public async Task NumberInNationalForm_ReachesTheRulesInFull()
    {
        // Arrange
        var harness = new Harness();
        var profile = Profile();
        profile.DefaultRegionCode = "US";

        // Act
        var result = await harness.EvaluateAsync(profile, Activity("(425) 555-1212"));

        // Assert
        Assert.True(result.IsEligible);
        Assert.Equal(Number, harness.Request.Destination.Value);
    }

    [Theory]
    [InlineData(3, 3, 1, false, false)] // The third attempt was made already, so the next one is a fourth.
    [InlineData(1, 1, 0, true, true)] // The attempt that is about to be dialed was counted already.
    [InlineData(1, 2, 0, true, false)] // Counting it beforehand doesn't lift the limit.
    public async Task CampaignsAttempts_AreLimited(int maximum, int attempts, int dialCount, bool isCounted, bool isAllowed)
    {
        // Arrange
        var harness = new Harness();
        var activity = Activity();
        activity.Attempts = attempts;

        // Act
        var result = await harness.EvaluateAsync(Profile(maximum), activity, isCounted, dialCount);

        // Assert
        Assert.Equal(isAllowed, result.IsEligible);
        Assert.Equal(isAllowed ? DialerSuppressionReason.None : DialerSuppressionReason.MaxAttemptsReached, result.Reason);
        Assert.Null(result.NotBeforeUtc);
    }

    [Fact]
    public async Task CampaignsPause_HoldsTheNextAttemptBack()
    {
        // Arrange
        var harness = new Harness();
        harness.InteractionManager
            .Setup(manager => manager.FindByActivityIdAsync("act1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Interaction { ItemId = "int1", EndedUtc = TestOutbound.NowUtc.AddMinutes(-30) });

        // Act
        var result = await harness.EvaluateAsync(Profile(retryDelayMinutes: 60), Activity());

        // Assert
        Assert.Equal(DialerSuppressionReason.RetryCoolDown, result.Reason);
        Assert.Equal(TestOutbound.NowUtc.AddMinutes(30), result.NotBeforeUtc);
    }

    [Fact]
    public async Task NumberOutOfService_IsNotDialedAgain()
    {
        // Arrange
        var harness = new Harness();
        harness.NotInServiceNumbers
            .Setup(service => service.IsNotInServiceAsync(Number, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var result = await harness.EvaluateAsync(Profile(), Activity());

        // Assert
        Assert.Equal(DialerSuppressionReason.NumberNotInService, result.Reason);
        Assert.Null(result.NotBeforeUtc);
    }

    [Fact]
    public async Task ProfilesOwnAbandonmentLimit_HoldsPacedCallsBack()
    {
        // Arrange
        var harness = new Harness();
        harness.Abandonment
            .Setup(service => service.EvaluateAsync(It.IsAny<DialerProfile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(DialerAbandonmentEvaluation.Suppressed(true, 5, 100, "Above the limit."));

        // Act
        var paced = await harness.EvaluateAsync(Profile(mode: DialerMode.Power), Activity());
        var preview = await harness.EvaluateAsync(Profile(mode: DialerMode.Preview), Activity());

        // Assert
        Assert.Equal(DialerSuppressionReason.AbandonmentRateExceeded, paced.Reason);
        Assert.NotNull(paced.NotBeforeUtc);
        Assert.True(preview.IsEligible);
    }

    [Fact]
    public async Task CallingHoursOfTheProfile_AreTheSitesOwnHours_AtThePersonsPlace()
    {
        // Arrange
        var harness = new Harness();
        var profile = Profile();
        profile.EnforceCallingWindow = true;
        profile.CallingCalendarId = "default-hours";
        profile.RegionalCallingCalendarIds["GB"] = "british-hours";

        // Act
        await harness.EvaluateAsync(profile, Activity());
        var american = harness.Request;
        await harness.EvaluateAsync(profile, Activity("+442083661177"));
        var british = harness.Request;
        profile.EnforceCallingWindow = false;
        await harness.EvaluateAsync(profile, Activity());

        // Assert
        Assert.Equal("default-hours", american.HoursScheduleId);
        Assert.True(american.HoursScheduleAtPersonsPlace);
        Assert.Equal("british-hours", british.HoursScheduleId);
        Assert.Null(harness.Request.HoursScheduleId);
    }

    [Theory]
    [InlineData(DialerMode.Preview, ContactCenterOutboundSources.PreviewDial)]
    [InlineData(DialerMode.Manual, ContactCenterOutboundSources.PreviewDial)]
    [InlineData(DialerMode.Power, ContactCenterOutboundSources.PacedDial)]
    [InlineData(DialerMode.Predictive, ContactCenterOutboundSources.PacedDial)]
    public async Task ModeOfTheProfile_SaysWhoDials(DialerMode mode, string source)
    {
        // Arrange
        var harness = new Harness();

        // Act
        await harness.EvaluateAsync(Profile(mode: mode), Activity());

        // Assert
        Assert.Equal(source, harness.Request.SourceKey);
    }

    [Fact]
    public async Task PurposeOfTheCampaign_IsClaimedByWhoSetIt()
    {
        // Arrange
        var harness = new Harness();
        harness.Campaigns
            .Setup(catalog => catalog.FindByIdAsync("campaign1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OmnichannelCampaign { ItemId = "campaign1", ContactPurpose = ConsentPurposes.Informational, ContactPurposeSetBy = "admin" });
        var activity = Activity();
        activity.CampaignId = "campaign1";

        // Act
        await harness.EvaluateAsync(Profile(), activity);

        // Assert
        Assert.Equal(ConsentPurposes.Informational, harness.Request.Purpose);
        Assert.Equal("admin", harness.Request.PurposeClaimedBy);
        Assert.Equal("campaign1", harness.Request.CampaignId);
    }

    [Fact]
    public async Task Callback_BringsTheRequestItAnswers_AndNotTheCampaignsPurpose()
    {
        // Arrange
        var harness = new Harness();
        harness.Campaigns
            .Setup(catalog => catalog.FindByIdAsync("campaign1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OmnichannelCampaign { ItemId = "campaign1", ContactPurpose = ConsentPurposes.Transactional });
        var activity = Activity();
        activity.CampaignId = "campaign1";
        activity.Put(new RequestedCallback
        {
            CallbackRequestId = "callback1",
            Number = Number,
            RequestedUtc = TestOutbound.NowUtc.AddHours(-2),
            AskedIn = "call1",
        });

        // Act
        await harness.EvaluateAsync(QueueCallbackDialerProfile.Create(), activity);

        // Assert
        Assert.Equal(ContactCenterOutboundSources.Callback, harness.Request.SourceKey);
        Assert.Equal(ConsentPurposes.RequestedCallback, harness.Request.Purpose);
        Assert.Null(harness.Request.PurposeClaimedBy);
        Assert.Equal(Number, harness.Request.CallbackRequest.Number.Value);
        Assert.Equal(TestOutbound.NowUtc.AddHours(-2), harness.Request.CallbackRequest.RequestedUtc);
        Assert.Equal("callback1", harness.Request.CallbackRequest.RecordId);
    }

    [Fact]
    public async Task SecondCheckBeforeTheDial_IsTheSameAttempt_AndTheNextCallAnother()
    {
        // Arrange
        var harness = new Harness();
        var activity = Activity();

        // Act
        await harness.EvaluateAsync(Profile(), activity);
        await harness.EvaluateAsync(Profile(), activity, isCounted: true, dialCount: 1);
        var first = harness.Outbound.Records.Count;
        await harness.EvaluateAsync(Profile(), activity, dialCount: 1);

        // Assert
        Assert.Equal(1, first);
        Assert.Equal(2, harness.Outbound.Records.Count);
    }

    [Fact]
    public async Task Preview_LeavesNoDecisionBehind()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await harness.EvaluateAsync(Profile(), Activity(), isPreview: true);

        // Assert
        Assert.True(result.IsEligible);
        Assert.Empty(harness.Outbound.Records);
    }

    // Every answer of the rules tells the agent something, and every reason the dialer knows is still given.
    [Fact]
    public void EveryReasonOfTheRules_HasOneOfTheDialer()
    {
        // Arrange
        string[] unreadable =
        [
            OutboundReasonCodes.Passed,
            OutboundReasonCodes.NotApplicable,
            OutboundReasonCodes.GateUnavailable,
            OutboundReasonCodes.EvidenceUnavailable,
            OutboundReasonCodes.SourceNotRegistered,
            OutboundReasonCodes.SourceNotPermitted,
            OutboundReasonCodes.RegistryCopyTooOld,
            OutboundReasonCodes.RegistryNotCovered,
            OutboundReasonCodes.RegistryNotSetUp,
            OutboundReasonCodes.SenderNotRegistered,
            OutboundReasonCodes.AttemptAlreadyUsed,
            OutboundReasonCodes.AttemptNotFound,
        ];
        var codes = typeof(OutboundReasonCodes).GetFields().Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()).ToArray();

        // Act
        var reasons = codes.ToDictionary(code => code, DialerSuppressionReasons.FromCode);

        // Assert
        Assert.Equal(
            unreadable.Order(StringComparer.Ordinal),
            reasons.Where(pair => pair.Value == DialerSuppressionReason.ComplianceScreeningUnavailable).Select(pair => pair.Key).Order(StringComparer.Ordinal));
        Assert.Equal(
            Enum.GetValues<DialerSuppressionReason>().Where(reason => reason != DialerSuppressionReason.None).Order(),
            reasons.Values.Distinct().Order());
    }

    private static OmnichannelActivity Activity(string number = Number, string contactId = null)
        => new()
        {
            ItemId = "act1",
            PreferredDestination = number,
            ContactContentItemId = contactId,
        };

    private static DialerProfile Profile(int maximum = 3, int retryDelayMinutes = 0, DialerMode mode = DialerMode.Preview)
        => new()
        {
            ItemId = "profile1",
            Name = "Test",
            MaxAttempts = maximum,
            RetryDelayMinutes = retryDelayMinutes,
            Mode = mode,
        };

    private sealed class Harness
    {
        private readonly Mock<IDialerProfileManager> _profiles = new();
        private readonly Mock<IOmnichannelActivityManager> _activities = new();
        private readonly Mock<IContentManager> _contentManager = new();
        private readonly Mock<IContactMethodsAccessor> _contactMethods = new();
        private readonly RecordingRule _recorder = new();

        public Harness()
        {
            Abandonment
                .Setup(service => service.EvaluateAsync(It.IsAny<DialerProfile>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(DialerAbandonmentEvaluation.Permitted(true, 0, 0, "Not enforced."));

            var profiles = new DialerProfileReader(_profiles.Object);

            Outbound = new TestOutbound(
                [_recorder, new CampaignAttemptsRule(), new AbandonmentRule()],
                [
                    new CampaignAttemptsFactSource(profiles, _activities.Object, InteractionManager.Object, NotInServiceNumbers.Object),
                    new AbandonmentFactSource(profiles, Abandonment.Object, Mock.Of<IDialerCampaignAnswerReader>()),
                ]);
        }

        public TestOutbound Outbound { get; }

        public Mock<IInteractionManager> InteractionManager { get; } = new();

        public Mock<INotInServiceNumberService> NotInServiceNumbers { get; } = new();

        public Mock<IDialerAbandonmentPolicyService> Abandonment { get; } = new();

        public Mock<ICatalog<OmnichannelCampaign>> Campaigns { get; } = new();

        /// <summary>
        /// The call as it was last described to the rules.
        /// </summary>
        public OutboundContactRequest Request => _recorder.Request;

        public void SetContact(ContactMethodSet methods)
        {
            var contact = new ContentItem { ContentItemId = "contact1", ContentType = "Lead" };
            _contentManager.Setup(manager => manager.GetAsync("contact1", It.IsAny<VersionOptions>())).ReturnsAsync(contact);
            _contactMethods.Setup(accessor => accessor.Get(contact)).Returns(methods);
        }

        public async Task<DialerEligibilityResult> EvaluateAsync(
            DialerProfile profile,
            OmnichannelActivity activity,
            bool isCounted = false,
            int dialCount = 0,
            bool isPreview = false)
        {
            _profiles.Setup(manager => manager.FindByIdAsync(profile.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(profile);
            _activities.Setup(manager => manager.FindByIdAsync(activity.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(activity);

            var workStates = new FakeContactCenterWorkStateService();
            workStates.SeedFrom(activity);

            if (dialCount > 0)
            {
                await workStates.MutateAsync(activity.ItemId, workState => workState.DialCount = dialCount);
            }

            var service = new DefaultDialerEligibilityService(
                _contentManager.Object,
                new DefaultPhoneNumberService(),
                _contactMethods.Object,
                new DialerContactRequests(workStates, new ActivityOutboundRequests(Campaigns.Object), new DefaultPhoneNumberService()),
                Outbound.Gate,
                Outbound.Describer,
                NullLogger<DefaultDialerEligibilityService>.Instance);

            return await service.EvaluateAsync(new DialerEligibilityContext
            {
                Profile = profile,
                Activity = activity,
                AttemptAlreadyCounted = isCounted,
                IsPreview = isPreview,
            }, TestContext.Current.CancellationToken);
        }
    }

    private sealed class RecordingRule : IOutboundRule
    {
        public OutboundContactRequest Request { get; private set; }

        public string Name => "recording";

        public string Family => OutboundRuleFamilies.Destination;

        public IReadOnlyCollection<string> FactKeys => [];

        public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
        {
            Request = context.Request;

            return [this.Pass()];
        }
    }
}
