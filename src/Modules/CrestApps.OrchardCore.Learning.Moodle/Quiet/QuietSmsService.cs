using Microsoft.Extensions.Localization;
using OrchardCore.Infrastructure;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Learning.Moodle.Quiet;

/// <summary>
/// Sends no text message while quiet work runs, whoever asks for it.
/// </summary>
internal sealed class QuietSmsService : ISmsService
{
    private readonly ISmsService _inner;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="QuietSmsService"/> class.
    /// </summary>
    /// <param name="inner">The service that sends the messages.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public QuietSmsService(ISmsService inner, IStringLocalizer<QuietSmsService> stringLocalizer)
    {
        _inner = inner;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public Task<Result> SendAsync(SmsMessage message, CancellationToken cancellationToken = default)
        => QuietWork.IsActive
            ? Task.FromResult(Result.Failed(S["No text message is sent about records that are moved here."]))
            : _inner.SendAsync(message, cancellationToken);
}
