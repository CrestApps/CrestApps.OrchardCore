using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Sms.Services;
using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Core.Rules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.OutboundRules;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Sms;

/// <summary>
/// The sender of AI texts over the real gate, with the real rules for stops and hours. Nothing in front of the gate
/// asks those questions, so a test that faked the answer would prove nothing.
/// </summary>
internal static class TestAutomatedTexts
{
    /// <summary>
    /// Creates the sender.
    /// </summary>
    /// <param name="router">Where the texts go.</param>
    /// <param name="nowUtc">The time.</param>
    /// <param name="optOuts">Who said stop.</param>
    /// <param name="contacts">The contacts, for what they prefer and where they are.</param>
    /// <param name="campaigns">The campaigns.</param>
    /// <param name="schedules">The business hours an activity can name.</param>
    public static AutomatedTextSender Over(
        ISmsProviderRouter router,
        DateTime nowUtc,
        IContactOptOutResolver optOuts,
        IContentManager contacts,
        ICatalog<OmnichannelCampaign> campaigns = null,
        IHoursScheduleSource schedules = null)
    {
        var phoneNumbers = new DefaultPhoneNumberService();
        var siteService = Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(new SiteSettings { SiteName = "Acme" }));

        var outbound = new TestOutbound(
            [new OptOutRule(), new CallingHoursRule()],
            [
                new OptOutFactSource(ConsentDoubles.Over(optOuts, contacts), Mock.Of<IStopRequestService>()),
                new OwnHoursFactSource(schedules is null ? [] : [schedules], new OutboundRulesSettingsReader(siteService)),
                new LocationFactSource([new ContactTimeZoneEvidenceSource(contacts, phoneNumbers)], new DefaultPhoneNumberPlaceService(phoneNumbers), phoneNumbers),
            ],
            nowUtc: nowUtc);

        return new AutomatedTextSender(
            outbound.Texts,
            new ActivityOutboundRequests(campaigns ?? Mock.Of<ICatalog<OmnichannelCampaign>>()),
            outbound.Gate,
            router);
    }
}
