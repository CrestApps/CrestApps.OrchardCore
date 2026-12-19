using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Recipes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Boards.Deployments;

/// <summary>
/// Exports every board.
/// </summary>
public sealed class BoardsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<BoardsDeploymentStep>("Boards");
    private static readonly LocalizationSource _title = LocalizationSource.Create<BoardsDeploymentStep>("Boards");

    /// <inheritdoc/>
    public override string Name => BoardsConstants.RecipeStepName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every board into a deployment plan's recipe. A personal board carries its owner's user name
/// (<see cref="BoardsConstants.OwnerUserNameProperty"/>), which the import turns into the user of the target site, so it
/// stays personal instead of becoming one everybody shares.
/// </summary>
internal sealed class BoardsDeploymentSource : CatalogDeploymentSource<BoardsDeploymentStep, Board>
{
    private readonly UserManager<IUser> _users;
    private readonly Dictionary<string, string> _userNames = new(StringComparer.Ordinal);

    public BoardsDeploymentSource(ICatalogManager<Board> manager, UserManager<IUser> users)
        : base(BoardsRecipeStep.EntriesName, manager)
    {
        _users = users;
    }

    /// <inheritdoc/>
    protected override async Task<IEnumerable<Board>> GetEntriesAsync()
    {
        var boards = (await base.GetEntriesAsync()).ToList();

        foreach (var ownerId in boards.Select(board => board.OwnerId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            if (await _users.FindByIdAsync(ownerId) is { } user)
            {
                _userNames[ownerId] = await _users.GetUserNameAsync(user);
            }
        }

        return boards;
    }

    /// <inheritdoc/>
    protected override JsonObject Export(Board entry)
    {
        var data = base.Export(entry);

        if (!string.IsNullOrEmpty(entry.OwnerId) && _userNames.TryGetValue(entry.OwnerId, out var userName))
        {
            data[BoardsConstants.OwnerUserNameProperty] = userName;
        }

        return data;
    }
}

/// <summary>
/// Shows the boards step in a deployment plan.
/// </summary>
internal sealed class BoardsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, BoardsDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<BoardsDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public BoardsDeploymentStepDisplayDriver(IStringLocalizer<BoardsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(BoardsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("BoardsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("BoardsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(BoardsDeploymentStep step, BuildEditorContext context)
        => View("BoardsDeploymentStep_Fields_Edit", step)
            .Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

/// <summary>
/// Describes the boards deployment step.
/// </summary>
internal sealed class BoardsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(BoardsDeploymentStep);

    protected override string DisplayText => "Boards";

    protected override string Description => "Exports every board: its columns, filter, swimlanes and who it is shared with. A personal board carries its owner's user name.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
