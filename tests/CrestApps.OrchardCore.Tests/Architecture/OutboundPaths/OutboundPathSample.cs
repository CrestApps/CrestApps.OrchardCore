using CrestApps.OrchardCore.OutboundRules;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;

/// <summary>
/// Texts sent the wrong and the right way, which the tests of outbound paths must tell apart.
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

    /// <summary>
    /// Sends a message with the permit it was given.
    /// </summary>
    /// <param name="provider">The SMS provider.</param>
    /// <param name="message">The message.</param>
    /// <param name="permit">The permit.</param>
    public static async Task SendWithAPermitAsync(ISmsProvider provider, SmsMessage message, OutboundPermit permit)
        => await (await provider.OpenAsync(message, permit)).SendAsync(message);
}
