using CrestApps.OrchardCore.OfficeEvaluation.Running;

namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// Everything that has to be the same for the runs of a campaign to be counted together. It is kept with the results, so
/// that a campaign only goes on with what it began with, and two of them can be compared.
/// </summary>
public sealed record CampaignDescription
{
    /// <summary>
    /// Gets the name of the model, with the effort it is asked for.
    /// </summary>
    public required string Model { get; init; }

    /// <summary>
    /// Gets the commit of the product.
    /// </summary>
    public required string Commit { get; init; }

    /// <summary>
    /// Gets the versions of the packages the assistant depends on.
    /// </summary>
    public IReadOnlyDictionary<string, string> Packages { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets the company's date and time.
    /// </summary>
    public DateTime Moment { get; init; }

    /// <summary>
    /// Gets the hash of the company's state at the start of every run.
    /// </summary>
    public string Company { get; init; }

    /// <summary>
    /// Gets how often every task is run.
    /// </summary>
    public required int Runs { get; init; }

    /// <summary>
    /// Gets how much a run may use.
    /// </summary>
    public RunCaps Caps { get; init; } = new();

    /// <summary>
    /// Gets each task by its id.
    /// </summary>
    public required IReadOnlyDictionary<string, CampaignTask> Tasks { get; init; }

    /// <summary>
    /// Gets the hash of the rules that every task is graded with.
    /// </summary>
    public string Rules { get; init; }

    /// <summary>
    /// Gets the hash of the definition of each tool, and of the text of each agent, by its name.
    /// </summary>
    public IReadOnlyDictionary<string, string> Definitions { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets the commit whose tasks the answers were graded with again, when it is not the one of the runs.
    /// </summary>
    public string RegradedWith { get; init; }
}
