using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.PlaywrightTests.AI;

/// <summary>
/// A made-up AI provider for the AI journeys, so the site runs its real chats, agents and usage metering without a paid
/// model. Its model asks the first agent it is offered once, and then answers by repeating the question. Every request
/// uses the tokens in <see cref="InputTokens"/> and <see cref="OutputTokens"/>.
/// </summary>
internal static class JourneyAIModel
{
    /// <summary>
    /// The name of the provider.
    /// </summary>
    public const string ClientName = "Journey";

    /// <summary>
    /// The input tokens of each request.
    /// </summary>
    public const int InputTokens = 12_000;

    /// <summary>
    /// The output tokens of each request.
    /// </summary>
    public const int OutputTokens = 1_500;

    /// <summary>
    /// Registers the provider.
    /// </summary>
    /// <param name="services">The tenant services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddJourneyAIModel(this IServiceCollection services)
        => services
            .AddScoped<IAIClientProvider, Provider>()
            .AddCoreAICompletionClient<ProviderAICompletionClient<Marker>>(ClientName)
            .AddCoreAIDeploymentProvider(ClientName, provider =>
            {
                provider.DisplayName = new LocalizedString(ClientName, "Journey");
                provider.UseContainedConnection = true;
            });

    private sealed class Marker : IAIClientMarker
    {
        public static string ClientName => JourneyAIModel.ClientName;
    }

    private sealed class Provider : AIClientProviderBase
    {
        public Provider(IServiceProvider serviceProvider)
            : base(serviceProvider)
        {
        }

        protected override string GetProviderName()
            => ClientName;

        protected override IChatClient GetChatClient(AIProviderConnectionEntry connection, string deploymentName)
            => new Model(deploymentName);

        protected override IEmbeddingGenerator<string, Embedding<float>> GetEmbeddingGenerator(AIProviderConnectionEntry connection, string deploymentName)
            => throw new NotSupportedException();

#pragma warning disable MEAI001
        protected override IImageGenerator GetImageGenerator(AIProviderConnectionEntry connection, string deploymentName)
            => throw new NotSupportedException();

        protected override ISpeechToTextClient GetSpeechToTextClient(AIProviderConnectionEntry connection, string deploymentName)
            => throw new NotSupportedException();
#pragma warning restore MEAI001
    }

    private sealed class Model : IChatClient
    {
        private readonly string _name;

        public Model(string name)
        {
            _name = name;
        }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions options = null, CancellationToken cancellationToken = default)
        {
            // An agent is offered under the technical name of its profile.
            var agent = options?.Tools?.OfType<AIFunction>().FirstOrDefault(tool => tool.Name.EndsWith("-agent", StringComparison.Ordinal));
            var asked = messages.Any(message => message.Contents.OfType<FunctionResultContent>().Any());

            AIContent content = agent is null || asked
                ? new TextContent("Answer to: " + Question(messages))
                : new FunctionCallContent("call-1", agent.Name, new Dictionary<string, object> { ["prompt"] = "Look it up." });

            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, [content]))
            {
                ModelId = _name,
                Usage = new UsageDetails
                {
                    InputTokenCount = InputTokens,
                    OutputTokenCount = OutputTokens,
                    TotalTokenCount = InputTokens + OutputTokens,
                },
            });
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var update in (await GetResponseAsync(messages, options, cancellationToken)).ToChatResponseUpdates())
            {
                yield return update;
            }
        }

        // The chat marks where a person's text begins and ends, such as "<|user_input_begin|>".
        private static string Question(IEnumerable<ChatMessage> messages)
            => Regex.Replace(messages.LastOrDefault(message => message.Role == ChatRole.User)?.Text ?? string.Empty, @"<\|\w+\|>", string.Empty).Trim();

        public object GetService(Type serviceType, object serviceKey = null)
            => serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

        public void Dispose()
        {
        }
    }
}
