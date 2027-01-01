using Microsoft.Extensions.Localization;
using OrchardCore.Email;
using OrchardCore.Infrastructure;

namespace CrestApps.OrchardCore.Learning.Moodle.Quiet;

/// <summary>
/// Sends no email while quiet work runs, whoever asks for it.
/// </summary>
internal sealed class QuietEmailService : IEmailService
{
    private readonly IEmailService _inner;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="QuietEmailService"/> class.
    /// </summary>
    /// <param name="inner">The service that sends the emails.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public QuietEmailService(IEmailService inner, IStringLocalizer<QuietEmailService> stringLocalizer)
    {
        _inner = inner;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public Task<Result> SendAsync(MailMessage message, string providerName = null, CancellationToken cancellationToken = default)
        => QuietWork.IsActive
            ? Task.FromResult(Result.Failed(S["No email is sent about records that are moved here."]))
            : _inner.SendAsync(message, providerName, cancellationToken);
}
