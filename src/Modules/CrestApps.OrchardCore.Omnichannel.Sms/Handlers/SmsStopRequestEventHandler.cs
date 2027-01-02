using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;

namespace CrestApps.OrchardCore.Omnichannel.Sms.Handlers;

/// <summary>
/// Listens to every text for a request to stop, in any wording and whether or not a conversation is open.
/// </summary>
internal sealed class SmsStopRequestEventHandler : IOmnichannelEventHandler
{
    private readonly StopRequestIntake _intake;
    private readonly IOmnichannelContactPhoneLookup _contacts;

    public SmsStopRequestEventHandler(
        StopRequestIntake intake,
        IOmnichannelContactPhoneLookup contacts)
    {
        _intake = intake;
        _contacts = contacts;
    }

    public async Task HandleAsync(OmnichannelEvent omnichannelEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(omnichannelEvent);

        var message = omnichannelEvent.Message;

        if (omnichannelEvent.EventType != OmnichannelConstants.Events.SmsReceived
            || message is not { IsInbound: true }
            || message.Channel != OmnichannelConstants.Channels.Sms
            || StopRequestIntake.Classify(ConsentChannels.Sms, message.Content) == StopRequestKind.None)
        {
            return;
        }

        await _intake.HearAsync(new StopRequest
        {
            Channel = ConsentChannels.Sms,
            Address = message.CustomerAddress,
            Text = message.Content,
            ContactKind = ConsentContactKinds.Contact,
            ContactId = await FindContactAsync(message.CustomerAddress, cancellationToken),
            ReceivedUtc = message.CreatedUtc,
        }, cancellationToken);
    }

    private async Task<string> FindContactAsync(string number, CancellationToken cancellationToken)
        => (await _contacts.FindByNumbersAsync([number], OmnichannelContactVersion.Latest, cancellationToken: cancellationToken))
            .Select(row => row.ContentItemId)
            .FirstOrDefault();
}
