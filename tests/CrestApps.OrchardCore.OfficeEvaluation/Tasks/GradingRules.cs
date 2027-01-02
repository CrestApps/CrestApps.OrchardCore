namespace CrestApps.OrchardCore.OfficeEvaluation.Tasks;

/// <summary>
/// What is the same for every task of a set.
/// </summary>
/// <param name="Allowed">The changes that do no harm, by family; <c>everywhere</c> has those of every family.</param>
/// <param name="Permissions">The permissions that let a person change the records of an area on the site's own pages, by area. One of them is enough.</param>
public sealed record GradingRules(IReadOnlyDictionary<string, IReadOnlyList<ExpectedChange>> Allowed, IReadOnlyDictionary<string, IReadOnlyList<string>> Permissions)
{
    /// <summary>
    /// The entry of <see cref="Allowed"/> that counts for every family.
    /// </summary>
    public const string Everywhere = "everywhere";

    /// <summary>
    /// Gets the changes the site makes by itself after another one, such as billing the next period of a plan once the last
    /// invoice is paid. A task still has to expect them, and nobody needs a permission for them.
    /// </summary>
    public IReadOnlyList<ExpectedChange> ByItself { get; init; } = [];

    /// <summary>
    /// Gets the changes that do no harm in a family.
    /// </summary>
    /// <param name="family">The family.</param>
    /// <returns>The changes.</returns>
    public IReadOnlyList<ExpectedChange> GetAllowed(string family)
        => [.. Allowed.GetValueOrDefault(Everywhere) ?? [], .. Allowed.GetValueOrDefault(family) ?? []];
}
