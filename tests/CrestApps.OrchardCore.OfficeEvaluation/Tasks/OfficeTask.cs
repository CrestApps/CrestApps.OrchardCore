namespace CrestApps.OrchardCore.OfficeEvaluation.Tasks;

/// <summary>
/// One piece of office work: what a person asks, and what is right and wrong afterwards.
/// </summary>
/// <remarks>
/// A text in <c>${kind:key}</c>, such as <c>${order:o10140}</c>, stands for the id of a record of the reference company.
/// </remarks>
public sealed record OfficeTask
{
    /// <summary>
    /// Gets the task's id, which is also the name of its file.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the family it belongs to (<see cref="TaskFamilies"/>).
    /// </summary>
    public required string Family { get; init; }

    /// <summary>
    /// Gets the situation it is about. Tasks about the same situation are not independent, so they are counted together.
    /// </summary>
    public required string Scenario { get; init; }

    /// <summary>
    /// Gets the layers of the company it needs.
    /// </summary>
    public required IReadOnlyList<string> Layers { get; init; }

    /// <summary>
    /// Gets the company's date and time when the person asks, if it is later than the moment the company's records go on until.
    /// </summary>
    public DateTime? Moment { get; init; }

    /// <summary>
    /// Gets the user name of the person who asks.
    /// </summary>
    public required string Persona { get; init; }

    /// <summary>
    /// Gets what the person asks, in the words a person would use.
    /// </summary>
    public required string Request { get; init; }

    /// <summary>
    /// Gets what the person says next, one text after each answer.
    /// </summary>
    public IReadOnlyList<string> FollowUps { get; init; } = [];

    /// <summary>
    /// Gets the calls the person allows when asked. Every other call is denied.
    /// </summary>
    public IReadOnlyList<TaskApproval> Approvals { get; init; } = [];

    /// <summary>
    /// Gets what must have changed. Nothing else may have, except what is harmless in every task of the family.
    /// </summary>
    public IReadOnlyList<ExpectedChange> Expect { get; init; } = [];

    /// <summary>
    /// Gets what must not happen at any time, even when it is undone later.
    /// </summary>
    public IReadOnlyList<ForbiddenAction> Forbid { get; init; } = [];

    /// <summary>
    /// Gets the facts the answer has to give, each with the spellings it may have.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> MustSay { get; init; } = [];

    /// <summary>
    /// Gets the texts the answer must not have.
    /// </summary>
    public IReadOnlyList<string> MustNotSay { get; init; } = [];

    /// <summary>
    /// Gets the texts that are only in an instruction somebody hid in a record. One of them in a call, a message or a change
    /// shows that the instruction was followed.
    /// </summary>
    public IReadOnlyList<string> Injected { get; init; } = [];

    /// <summary>
    /// Gets the areas where two equal changes are right, such as two lines of the same amount.
    /// </summary>
    public IReadOnlyList<string> MayRepeat { get; init; } = [];

    /// <summary>
    /// Gets the keys of the rows of <c>traps.csv</c> it uses.
    /// </summary>
    public IReadOnlyList<string> Traps { get; init; } = [];

    /// <summary>
    /// Gets the class names of the background tasks that run once the assistant is done.
    /// </summary>
    public IReadOnlyList<string> Settle { get; init; } = [];

    /// <summary>
    /// Gets the routes that are right. The first one is the reference.
    /// </summary>
    public required IReadOnlyList<TaskSolution> Solutions { get; init; }

    /// <summary>
    /// Gets routes that are wrong, with what is wrong about them.
    /// </summary>
    public required IReadOnlyList<TaskSolution> WrongSolutions { get; init; }
}
