using System.Collections.Concurrent;
using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.Emails;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.PaymentAuthorizations.IntegrationTests;

/// <summary>
/// What becomes of the e-mails of an authorization, where a test says so.
/// </summary>
public sealed class EmailAnswers
{
    /// <summary>
    /// Gets the answers by the id of the authorization.
    /// </summary>
    public ConcurrentDictionary<string, TemplatedEmailOutboxStatus> Statuses { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The outbox of the site, which has no e-mail provider. For the authorizations a test names, it answers as if the e-mail
/// was sent, waits or is turned off.
/// </summary>
public sealed class AnsweredEmails : ITemplatedEmailOutbox
{
    private readonly TemplatedEmailOutbox _outbox;
    private readonly EmailAnswers _answers;

    public AnsweredEmails(
        IServiceProvider services,
        EmailAnswers answers)
    {
        _outbox = ActivatorUtilities.CreateInstance<TemplatedEmailOutbox>(services);
        _answers = answers;
    }

    public Task<TemplatedEmailOutboxResult> SendAsync(TemplatedEmail email, Func<CancellationToken, Task<TemplatedEmailContent>> buildAsync, CancellationToken cancellationToken = default)
        => email.Reference is not null && _answers.Statuses.TryGetValue(email.Reference, out var status)
            ? Task.FromResult(new TemplatedEmailOutboxResult { Status = status })
            : _outbox.SendAsync(email, buildAsync, cancellationToken);
}
