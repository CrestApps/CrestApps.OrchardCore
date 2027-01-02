using System.Collections.Concurrent;
using System.Net;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Keeps what a test site would have sent outside instead of sending it: emails, text messages, notifications and HTTP
/// requests to other servers. Give it to a host with <see cref="OrchardTestHostOptions.Outbound"/>.
/// </summary>
/// <remarks>
/// An email address that sends through an SMTP server of its own can't send: that transport is taken out. What opens a
/// connection of its own, past the site's HTTP clients, is not caught, so a test doesn't use it. That is at least: testing the mail server of an email address, connecting,
/// disconnecting or setting up the domain of a Stripe account, and the web sockets of a custom voice model and of an Asterisk
/// telephone system, and the clients of Elasticsearch, Azure and other services that bring their own.
/// </remarks>
public sealed class OutboundRecorder
{
    private readonly ConcurrentQueue<RecordedEmail> _emails = new();
    private readonly ConcurrentQueue<RecordedText> _texts = new();
    private readonly ConcurrentQueue<RecordedNotification> _notifications = new();
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();
    private readonly ConcurrentQueue<AllowedAnswer> _answers = new();

    /// <summary>
    /// Gets the emails caught so far, oldest first.
    /// </summary>
    public IReadOnlyList<RecordedEmail> Emails => [.. _emails];

    /// <summary>
    /// Gets the text messages caught so far, oldest first.
    /// </summary>
    public IReadOnlyList<RecordedText> Texts => [.. _texts];

    /// <summary>
    /// Gets the notifications sent so far, oldest first. The site still keeps them for the user, so its notification
    /// center works; nothing is sent by email, text or push.
    /// </summary>
    public IReadOnlyList<RecordedNotification> Notifications => [.. _notifications];

    /// <summary>
    /// Gets the HTTP requests caught so far, oldest first. Requests to <see cref="AllowedHosts"/> are not among them.
    /// </summary>
    public IReadOnlyList<RecordedRequest> Requests => [.. _requests];

    /// <summary>
    /// Gets how the servers of <see cref="AllowedHosts"/> answered, in order.
    /// </summary>
    public IReadOnlyList<AllowedAnswer> Answers => [.. _answers];

    /// <summary>
    /// Gets the hosts a request may really reach, such as the address of a model: a host name, or a host name and a port. A
    /// redirect from one of them is handed back to the caller, never followed, since it may lead anywhere.
    /// </summary>
    public ISet<string> AllowedHosts { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets what a caught HTTP request is answered with, or <see langword="null"/> for an empty 200.
    /// </summary>
    public Func<RecordedRequest, HttpResponseMessage> Respond { get; set; }

    /// <summary>
    /// Forgets everything caught so far.
    /// </summary>
    public void Clear()
    {
        _emails.Clear();
        _texts.Clear();
        _notifications.Clear();
        _requests.Clear();
        _answers.Clear();
    }

    /// <summary>
    /// Runs an operation and forgets what was caught meanwhile. What was caught before stays.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>A task.</returns>
    public async Task IgnoreAsync(Func<Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var (emails, texts, notifications, requests) = (Emails, Texts, Notifications, Requests);

        try
        {
            await operation();
        }
        finally
        {
            Restore(_emails, emails);
            Restore(_texts, texts);
            Restore(_notifications, notifications);
            Restore(_requests, requests);
        }

        static void Restore<T>(ConcurrentQueue<T> queue, IReadOnlyList<T> entries)
        {
            queue.Clear();

            foreach (var entry in entries)
            {
                queue.Enqueue(entry);
            }
        }
    }

    /// <summary>
    /// Whether a request to an address may really be sent.
    /// </summary>
    /// <param name="url">The address.</param>
    /// <returns><see langword="true"/> when its host is among <see cref="AllowedHosts"/>.</returns>
    public bool IsAllowed(Uri url)
        => url is not null && (AllowedHosts.Contains(url.Host) || AllowedHosts.Contains($"{url.Host}:{url.Port}"));

    internal void Add(AllowedAnswer answer) => _answers.Enqueue(answer);

    internal void Add(RecordedEmail email) => _emails.Enqueue(email);

    internal void Add(RecordedText text) => _texts.Enqueue(text);

    internal void Add(RecordedNotification notification) => _notifications.Enqueue(notification);

    internal HttpResponseMessage Add(RecordedRequest request)
    {
        _requests.Enqueue(request);

        return Respond?.Invoke(request) ?? new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(string.Empty),
        };
    }
}
