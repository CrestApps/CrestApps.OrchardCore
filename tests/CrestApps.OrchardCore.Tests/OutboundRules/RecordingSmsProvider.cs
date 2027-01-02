using Microsoft.Extensions.Localization;
using OrchardCore.Infrastructure;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// An SMS provider that keeps what it was asked to send.
/// </summary>
internal sealed class RecordingSmsProvider : ISmsProvider
{
    public List<SmsMessage> Sent { get; } = [];

    public bool Accepts { get; set; } = true;

    public LocalizedString Name { get; } = new("Recording", "Recording");

    public Task<Result> SendAsync(SmsMessage message, CancellationToken cancellationToken = default)
    {
        Sent.Add(message);

        return Task.FromResult(Accepts ? Result.Success() : Result.Failed(new LocalizedString("down", "The provider is down.")));
    }
}
