using System.Text.Json;
using A2A;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SampleA2AClientFactory = CrestApps.OrchardCore.Samples.A2AClient.Services.A2AClientFactory;

namespace CrestApps.OrchardCore.Samples.A2AClient.Pages;

/// <summary>
/// Represents the agents model.
/// </summary>
public sealed class AgentsModel : PageModel
{
    private readonly SampleA2AClientFactory _clientFactory;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentsModel"/> class.
    /// </summary>
    /// <param name="clientFactory">The client factory.</param>
    /// <param name="logger">The logger.</param>
    public AgentsModel(
        SampleA2AClientFactory clientFactory,
        ILogger<AgentsModel> logger)
    {
        _clientFactory = clientFactory;
        _logger = logger;
    }

    /// <summary>
    /// Gets or sets the agent cards.
    /// </summary>
    public List<AgentCard> AgentCards { get; private set; } = [];

    /// <summary>
    /// Gets or sets the error message.
    /// </summary>
    public string ErrorMessage { get; private set; }

    /// <summary>
    /// Asynchronously performs the on get operation.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadAgentCardsAsync(cancellationToken);
    }

    /// <summary>
    /// Asynchronously performs the on post refresh operation.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<IActionResult> OnPostRefreshAsync(CancellationToken cancellationToken)
    {
        await LoadAgentCardsAsync(cancellationToken);

        return Page();
    }

    /// <summary>
    /// Asynchronously performs the on post send message operation.
    /// </summary>
    /// <param name="agentUrl">The agent url.</param>
    /// <param name="agentName">The agent name.</param>
    /// <param name="message">The message.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<IActionResult> OnPostSendMessageAsync(string agentUrl, string agentName, string message, bool stream, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return new JsonResult(new { error = "Message is required." });
        }

        try
        {
            var client = _clientFactory.Create(agentUrl);

            var agentMessage = new Message
            {
                Role = Role.User,
                MessageId = Guid.NewGuid().ToString(),
                ContextId = Guid.NewGuid().ToString(),
                Parts = [Part.FromText(message)],
            };

            if (!string.IsNullOrWhiteSpace(agentName))
            {
                agentMessage.Metadata = new Dictionary<string, JsonElement>
                {
                    ["agentName"] = JsonSerializer.SerializeToElement(agentName),
                };
            }

            var sendRequest = new SendMessageRequest
            {
                Message = agentMessage,
            };

            if (stream)
            {
                return new StreamingA2AResult(client, sendRequest, _logger);
            }

            var response = await client.SendMessageAsync(sendRequest, cancellationToken);

            var responseText = ExtractTextFromResponse(response);

            return new JsonResult(new { response = responseText ?? "The agent did not produce a text response." });
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            _logger.LogWarning(ex, "Authentication failed when communicating with the A2A agent.");

            return new JsonResult(new
            {
                error = "Authentication failed (401 Unauthorized). The A2A host requires authentication. Check the agent card's security schemes for details."
            });
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Forbidden)
        {
            _logger.LogWarning(ex, "Access denied when communicating with the A2A agent.");

            return new JsonResult(new
            {
                error = "Access denied (403 Forbidden). You do not have permission to access this agent."
            });
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return new JsonResult(new
            {
                error = "The A2A host returned a 404 Not Found response. Please ensure the A2A Host feature is enabled on the default tenant (Configuration > Features > search for 'A2A Host')."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to communicate with the A2A agent.");

            return new JsonResult(new { error = $"An error occurred while communicating with the agent: {ex.Message}" });
        }
    }

    private static string ExtractTextFromResponse(SendMessageResponse response)
    {
        if (response.Message is not null)
        {
            return ExtractTextFromParts(response.Message.Parts);
        }

        if (response.Task is not null)
        {
            return ExtractTextFromTask(response.Task);
        }

        return null;
    }

    private static string ExtractTextFromParts(IEnumerable<Part> parts)
    {
        var texts = parts
            ?.Select(p => p.Text)
            .Where(text => !string.IsNullOrEmpty(text));

        if (texts?.Any() == true)
        {
            return string.Join(string.Empty, texts);
        }

        return null;
    }

    private static string ExtractTextFromTask(AgentTask task)
    {
        if (task.Artifacts?.Count > 0)
        {
            var artifactTexts = task.Artifacts
                .SelectMany(a => a.Parts ?? [])
                .Select(p => p.Text)
                .Where(text => !string.IsNullOrEmpty(text));

            var combined = string.Join(string.Empty, artifactTexts);

            if (!string.IsNullOrEmpty(combined))
            {
                return combined;
            }
        }

        if (task.Status.Message?.Parts is not null)
        {
            return ExtractTextFromParts(task.Status.Message.Parts);
        }

        return null;
    }

    private static bool IsFinal(TaskState state)
    {
        return state is TaskState.Completed or TaskState.Failed or TaskState.Canceled or TaskState.Rejected or TaskState.AuthRequired;
    }

    private async Task LoadAgentCardsAsync(CancellationToken cancellationToken)
    {
        try
        {
            AgentCards = await _clientFactory.GetAgentCardsAsync(cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            ErrorMessage = "The A2A host returned a 404 Not Found response. Please ensure the A2A host feature is enabled on the default tenant ('Configuration' > 'Features' > search for 'A2A host').";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load agent cards.");
            ErrorMessage = $"An error occurred while loading agent cards: {ex.Message}";
        }
    }

    /// <summary>
    /// Custom <see cref="IActionResult"/> that streams A2A events as text/event-stream
    /// so the browser receives chunks incrementally.
    /// </summary>
    private sealed class StreamingA2AResult : IActionResult
    {
        private readonly A2A.A2AClient _client;
        private readonly SendMessageRequest _sendRequest;
        private readonly ILogger _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="StreamingA2AResult"/> class.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="sendRequest">The send request.</param>
        /// <param name="logger">The logger.</param>
        public StreamingA2AResult(
            A2A.A2AClient client,
            SendMessageRequest sendRequest,
            ILogger logger)
        {
            _client = client;
            _sendRequest = sendRequest;
            _logger = logger;
        }

        /// <summary>
        /// Asynchronously performs the execute result operation.
        /// </summary>
        /// <param name="context">The context.</param>
        public async Task ExecuteResultAsync(ActionContext context)
        {
            var httpResponse = context.HttpContext.Response;
            httpResponse.ContentType = "text/event-stream";
            httpResponse.Headers.CacheControl = "no-cache";
            httpResponse.Headers.Connection = "keep-alive";

            var cancellationToken = context.HttpContext.RequestAborted;

            try
            {
                await foreach (var streamResponse in _client.SendStreamingMessageAsync(_sendRequest, cancellationToken))
                {
                    string chunk = null;

                    if (streamResponse.ArtifactUpdate is not null)
                    {
                        chunk = ExtractTextFromParts(streamResponse.ArtifactUpdate.Artifact?.Parts);
                    }
                    else if (streamResponse.Message is not null)
                    {
                        chunk = ExtractTextFromParts(streamResponse.Message.Parts);
                    }
                    else if (streamResponse.Task is not null)
                    {
                        chunk = ExtractTextFromTask(streamResponse.Task);
                    }
                    else if (streamResponse.StatusUpdate is not null)
                    {
                        var statusUpdate = streamResponse.StatusUpdate;

                        if (IsFinal(statusUpdate.Status.State))
                        {
                            if (statusUpdate.Status.State is TaskState.Failed or TaskState.Canceled or TaskState.Rejected or TaskState.AuthRequired)
                            {
                                var errorText = ExtractTextFromParts(statusUpdate.Status.Message?.Parts) ?? "Agent task failed.";

                                await httpResponse.WriteAsync($"data: [ERROR]{errorText}\n\n", cancellationToken);
                                await httpResponse.Body.FlushAsync(cancellationToken);
                                break;
                            }

                            await httpResponse.WriteAsync("data: [DONE]\n\n", cancellationToken);
                            await httpResponse.Body.FlushAsync(cancellationToken);
                            break;
                        }
                    }

                    if (!string.IsNullOrEmpty(chunk))
                    {
                        var escaped = chunk.Replace("\n", "\ndata: ");
                        await httpResponse.WriteAsync($"data: {escaped}\n\n", cancellationToken);
                        await httpResponse.Body.FlushAsync(cancellationToken);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Client disconnected.
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                _logger.LogWarning(ex, "Authentication failed during streaming.");
                await WriteErrorAsync(httpResponse, "Authentication failed (401 Unauthorized).");
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Forbidden)
            {
                _logger.LogWarning(ex, "Access denied during streaming.");
                await WriteErrorAsync(httpResponse, "Access denied (403 Forbidden).");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during A2A streaming.");
                await WriteErrorAsync(httpResponse, ex.Message);
            }
        }

        private static async Task WriteErrorAsync(HttpResponse httpResponse, string message)
        {
            try
            {
                await httpResponse.WriteAsync($"data: [ERROR]{message}\n\n", CancellationToken.None);
                await httpResponse.Body.FlushAsync(CancellationToken.None);
            }
            catch
            {
                // Response may already be completed.
            }
        }
    }
}
