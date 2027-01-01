using OrchardCore.Notifications;

namespace CrestApps.OrchardCore.Learning.Moodle.Quiet;

/// <summary>
/// Notifies nobody while quiet work runs, whoever asks for it.
/// </summary>
internal sealed class QuietNotificationService : INotificationService
{
    private readonly INotificationService _inner;

    /// <summary>
    /// Initializes a new instance of the <see cref="QuietNotificationService"/> class.
    /// </summary>
    /// <param name="inner">The service that notifies people.</param>
    public QuietNotificationService(INotificationService inner)
    {
        _inner = inner;
    }

    /// <inheritdoc />
    public Task<NotificationSendResult> SendAsync(object notify, INotificationMessage message, CancellationToken cancellationToken = default)
        => QuietWork.IsActive
            ? Task.FromResult(new NotificationSendResult())
            : _inner.SendAsync(notify, message, cancellationToken);
}
