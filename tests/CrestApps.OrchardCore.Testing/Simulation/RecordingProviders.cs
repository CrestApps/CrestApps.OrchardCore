using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Email;
using OrchardCore.Infrastructure;
using OrchardCore.Notifications;
using OrchardCore.Sms;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// The email provider of every name, which only records.
/// </summary>
internal sealed class RecordingEmailProvider : IEmailProvider, IEmailProviderResolver
{
    private readonly OutboundRecorder _recorder;

    public RecordingEmailProvider(OutboundRecorder recorder)
    {
        _recorder = recorder;
    }

    public ValueTask<IEmailProvider> GetAsync(string providerName = null)
        => ValueTask.FromResult<IEmailProvider>(this);

    public Task<Result> SendAsync(MailMessage message, CancellationToken cancellationToken = default)
    {
#pragma warning disable CS0618 // A sender that still sets the old body is recorded too.
        var body = message.Body;
        var isHtml = message.IsHtmlBody;
#pragma warning restore CS0618

        _recorder.Add(new RecordedEmail
        {
            To = message.To,
            Cc = message.Cc,
            Bcc = message.Bcc,
            From = message.From,
            Subject = message.Subject,
            HtmlBody = message.HtmlBody ?? (isHtml ? body : null),
            TextBody = message.TextBody ?? (isHtml ? null : body),
            Attachments = [.. message.Attachments.Select(attachment => attachment.Filename)],
        });

        return Task.FromResult(Result.Success());
    }
}

/// <summary>
/// The text message provider of every name, which only records.
/// </summary>
internal sealed class RecordingSmsProviderResolver : ISmsProviderResolver
{
    private readonly OutboundRecorder _recorder;

    public RecordingSmsProviderResolver(OutboundRecorder recorder)
    {
        _recorder = recorder;
    }

    public Task<ISmsProvider> GetAsync(string name = null)
        => Task.FromResult<ISmsProvider>(new RecordingSmsProvider(_recorder, name));

    private sealed class RecordingSmsProvider : ISmsProvider
    {
        private readonly OutboundRecorder _recorder;
        private readonly string _name;

        public RecordingSmsProvider(OutboundRecorder recorder, string name)
        {
            _recorder = recorder;
            _name = name;
        }

        public LocalizedString Name => new("Recorder", "Recorder");

        public Task<Result> SendAsync(SmsMessage message, CancellationToken cancellationToken = default)
        {
            _recorder.Add(new RecordedText(message.To, message.From, message.Body, _name));

            return Task.FromResult(Result.Success());
        }
    }
}

/// <summary>
/// Notes each notification once, whatever ways its user picked to receive them.
/// </summary>
internal sealed class RecordingNotificationEvents : INotificationEvents
{
    private readonly OutboundRecorder _recorder;

    public RecordingNotificationEvents(OutboundRecorder recorder)
    {
        _recorder = recorder;
    }

    public Task CreatedAsync(NotificationContext context, CancellationToken cancellationToken = default)
    {
        var message = context.NotificationMessage;

        _recorder.Add(new RecordedNotification(
            (context.Notify as IUser)?.UserName ?? context.Notify.ToString(),
            message.Subject,
            FirstOf(message.TextBody, message.HtmlBody, message.Summary),
            message.Type,
            message.ReferenceId));

        return Task.CompletedTask;
    }

    public Task CreatingAsync(NotificationContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task SendingAsync(INotificationMethodProvider provider, NotificationContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task SentAsync(INotificationMethodProvider provider, NotificationContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task FailedAsync(INotificationMethodProvider provider, NotificationContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task SendingAsync(NotificationContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task SentAsync(NotificationContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    private static string FirstOf(params string[] values)
        => values.FirstOrDefault(value => !string.IsNullOrEmpty(value));
}

/// <summary>
/// Puts the recorder in place of the connection of every HTTP client, so the client's own handlers still run: a signature a
/// webhook's handler adds is there, and nothing leaves the machine except to an allowed host.
/// </summary>
internal sealed class RecordingHttpFilter : IHttpMessageHandlerBuilderFilter
{
    private readonly OutboundRecorder _recorder;

    public RecordingHttpFilter(OutboundRecorder recorder)
    {
        _recorder = recorder;
    }

    public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next)
        => builder =>
        {
            next(builder);
            StopFollowingRedirects(builder.PrimaryHandler);
            builder.PrimaryHandler = new RecordingHandler(_recorder, builder.Name, builder.PrimaryHandler);
        };

    private static void StopFollowingRedirects(HttpMessageHandler handler)
    {
        while (handler is DelegatingHandler wrapper)
        {
            handler = wrapper.InnerHandler;
        }

        if (handler is SocketsHttpHandler sockets)
        {
            sockets.AllowAutoRedirect = false;
        }
        else if (handler is HttpClientHandler client)
        {
            client.AllowAutoRedirect = false;
        }
    }

    private sealed class RecordingHandler : DelegatingHandler
    {
        private readonly OutboundRecorder _recorder;
        private readonly string _clientName;

        public RecordingHandler(OutboundRecorder recorder, string clientName, HttpMessageHandler connection)
            : base(connection)
        {
            _recorder = recorder;
            _clientName = clientName;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_recorder.IsAllowed(request.RequestUri))
            {
                var key = await GetKeyAsync(request, cancellationToken);
                var started = Stopwatch.GetTimestamp();

                try
                {
                    return Answered(request, key, started, await base.SendAsync(request, cancellationToken));
                }
                catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
                {
                    Add(request, key, started, statusCode: null, exception.Message);

                    throw;
                }
            }

            return Record(request, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_recorder.IsAllowed(request.RequestUri))
            {
                var key = GetKeyAsync(request, cancellationToken).GetAwaiter().GetResult();
                var started = Stopwatch.GetTimestamp();

                try
                {
                    return Answered(request, key, started, base.Send(request, cancellationToken));
                }
                catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
                {
                    Add(request, key, started, statusCode: null, exception.Message);

                    throw;
                }
            }

            if (request.Content is null)
            {
                return Record(request, body: null);
            }

            using var reader = new StreamReader(request.Content.ReadAsStream(cancellationToken));

            return Record(request, reader.ReadToEnd());
        }

        private static async Task<string> GetKeyAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is null)
            {
                return request.RequestUri.ToString();
            }

            await request.Content.LoadIntoBufferAsync(cancellationToken);

            return Convert.ToHexStringLower(SHA256.HashData(await request.Content.ReadAsByteArrayAsync(cancellationToken)));
        }

        private AllowedAnswer Add(HttpRequestMessage request, string key, long started, int? statusCode, string error)
        {
            var answer = new AllowedAnswer(_clientName, request.RequestUri, key, statusCode, error) { StartedAt = started, EndedAt = Stopwatch.GetTimestamp() };
            _recorder.Add(answer);

            return answer;
        }

        private HttpResponseMessage Answered(HttpRequestMessage request, string key, long started, HttpResponseMessage response)
        {
            var answer = Add(request, key, started, (int)response.StatusCode, error: null);

            // An answer that is streamed can still break off.
            response.Content = new WatchedContent(response.Content, model => answer.Model = model, message => Add(request, key, started, statusCode: null, message));

            return response;
        }

        private HttpResponseMessage Record(HttpRequestMessage request, string body)
        {
            var response = _recorder.Add(new RecordedRequest(_clientName, request.Method.Method, request.RequestUri, body));
            response.RequestMessage ??= request;

            return response;
        }
    }
}
