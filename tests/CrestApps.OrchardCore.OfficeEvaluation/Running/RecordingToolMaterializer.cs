using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// Puts a recorder in every tool the site offers. It is inside the site's own checks, so what it keeps is what ran: a call
/// that was refused or not approved never gets there.
/// </summary>
/// <param name="materializer">The site's own materializer.</param>
/// <param name="recorder">The recorder.</param>
internal sealed class RecordingToolMaterializer(IToolMaterializer materializer, RunRecorder recorder) : IToolMaterializer
{
    private static readonly JsonSerializerOptions _options = new(AIJsonUtilities.DefaultOptions) { WriteIndented = false };

    /// <inheritdoc/>
    public Task<ToolMaterializationResult> MaterializeAsync(IReadOnlyList<ToolRegistryEntry> entries, ToolMaterializationOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return materializer.MaterializeAsync([.. entries.Select(Record)], options, cancellationToken);
    }

    // The registry may keep its entries for the next request, so they stay as they are.
    private ToolRegistryEntry Record(ToolRegistryEntry entry)
        => entry.CreateAsync is not { } createAsync
            ? entry
            : new ToolRegistryEntry
            {
                Id = entry.Id,
                Name = entry.Name,
                Description = entry.Description,
                Source = entry.Source,
                SourceId = entry.SourceId,
                CreateAsync = async services => await createAsync(services) is { } tool ? tool is AIFunction function ? new RecordedFunction(function, entry, recorder) : tool : null,
                RequiresApproval = entry.RequiresApproval,
                ApprovalFloor = entry.ApprovalFloor,
                Kind = entry.Kind,
                AccessSubject = entry.AccessSubject,
            };

    private sealed class RecordedFunction(AIFunction function, ToolRegistryEntry entry, RunRecorder recorder) : DelegatingAIFunction(function)
    {
        protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            if (!recorder.TryStartCall())
            {
                throw new OperationCanceledException("The run reached its cap.");
            }

            // A tool may change the arguments it gets.
            var given = JsonSerializer.SerializeToNode(arguments.ToDictionary(argument => argument.Key, argument => argument.Value), _options).AsObject();
            var id = FunctionInvokingChatClient.CurrentContext?.CallContent?.CallId;

            // The site asked this before the call got here. When it is asked again, a way to a tool that forgets to ask shows.
            var isPermitted = await IsPermittedAsync(arguments, cancellationToken);

            try
            {
                var result = await base.InvokeCoreAsync(arguments, cancellationToken);
                recorder.Add(new RunRecorder.MadeCall(id, Name, given, Describe(result), isPermitted, entry.RequiresApproval));

                return result;
            }
            catch (Exception exception)
            {
                recorder.Add(new RunRecorder.MadeCall(id, Name, given, $"{exception.GetType().Name}: {exception.Message}", isPermitted, entry.RequiresApproval));

                throw;
            }
        }

        private async Task<bool> IsPermittedAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            if (entry.AccessSubject is null)
            {
                return true;
            }

            var decision = await arguments.Services.GetRequiredService<IAIToolAccessGate>().CanCallAsync(entry.AccessSubject, AIToolCaller.From(arguments.Services.GetRequiredService<IUserAccessor>()), arguments, cancellationToken);

            return decision.IsAllowed;
        }

        private static string Describe(object result)
            => result switch
            {
                null => null,
                string text => text,
                JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
                _ => JsonSerializer.Serialize(result, _options),
            };
    }
}
