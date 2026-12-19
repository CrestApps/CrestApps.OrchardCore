using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Services;

/// <summary>
/// An enabled entry point answered by an AI agent puts its profile in front of anyone who calls or writes to the entry
/// point's numbers and channels.
/// </summary>
internal sealed class EntryPointAIProfileReachProvider : IAIProfileReachProvider
{
    private readonly IContactCenterEntryPointManager _entryPointManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="EntryPointAIProfileReachProvider"/> class.
    /// </summary>
    /// <param name="entryPointManager">The entry point manager.</param>
    public EntryPointAIProfileReachProvider(IContactCenterEntryPointManager entryPointManager)
    {
        _entryPointManager = entryPointManager;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(profile?.ItemId))
        {
            return [];
        }

        var entryPoints = await _entryPointManager.GetAllAsync(cancellationToken);

        return entryPoints
            .Where(entryPoint => entryPoint.Enabled &&
                entryPoint.TargetType == EntryPointTargetType.AIAgent &&
                string.Equals(entryPoint.TargetAIProfileId, profile.ItemId, StringComparison.Ordinal))
            .Select(entryPoint => $"the contact center entry point '{entryPoint.Name}' answers callers with it")
            .ToList();
    }
}
