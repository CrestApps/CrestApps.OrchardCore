using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;

/// <summary>
/// A text sent from an async lambda, which the inventory must report as <see cref="SendFromALambdaAsync"/>.
/// </summary>
internal static class OutboundPathSample
{
    /// <summary>
    /// Sends the messages one after another.
    /// </summary>
    /// <param name="service">The SMS service.</param>
    /// <param name="messages">The messages.</param>
    public static Task SendFromALambdaAsync(ISmsService service, IEnumerable<SmsMessage> messages)
        => Task.WhenAll(messages.Select(async message =>
        {
            await Task.Yield();
            await service.SendAsync(message);
        }));
}
