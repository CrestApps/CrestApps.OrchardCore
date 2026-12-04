using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.MailingLists.EmailChannel;

/// <summary>
/// Marks an address Cleaned on every mailing list once the Email Messaging Channel suppresses it, so member counts and
/// reports match who can still be mailed, as a provider's "cleaned" report does. A complaint is left alone: it already
/// unsubscribes the address through Consent.
/// </summary>
internal sealed class MailingListSuppressionObserver : IEmailSuppressionObserver
{
    /// <inheritdoc/>
    public Task SuppressedAsync(string address, EmailSuppressionReason reason, CancellationToken cancellationToken = default)
    {
        if (reason == EmailSuppressionReason.Complaint || string.IsNullOrEmpty(address) || ShellScope.Current is null)
        {
            return Task.CompletedTask;
        }

        // After the suppression is committed, in a scope of its own: the member service takes the member's lock and
        // reads it again, and must not join the unit of work that is recording the bounce.
        ShellScope.AddDeferredTask(scope => scope.ServiceProvider
            .GetRequiredService<IMailingListMemberService>()
            .CleanAsync(address, MailingListMemberSources.Bounce, reason.ToString()));

        return Task.CompletedTask;
    }
}
