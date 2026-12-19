using CrestApps.Core.AI.Claude.Models;
using CrestApps.Core.AI.Claude.Services;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Chat.Claude.Services;

internal static class ClaudeClientServiceExtensions
{
    /// <summary>
    /// Lists Claude's models for an editor, or none when the API key that is set can't be read, for example because its
    /// secret was deleted. CrestApps.Core refuses to use Claude's options without a key, and the exception would remove the
    /// whole card from the page, with the field the key is entered in.
    /// </summary>
    /// <param name="client">The Claude client.</param>
    public static async Task<IReadOnlyCollection<ClaudeModelInfo>> ListModelsForEditorAsync(this ClaudeClientService client)
    {
        try
        {
            return await client.ListModelsAsync();
        }
        catch (OptionsValidationException)
        {
            // Reading the key has logged why it can't be read.
            return [];
        }
    }
}
