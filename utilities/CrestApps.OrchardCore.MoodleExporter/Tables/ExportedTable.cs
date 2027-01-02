namespace CrestApps.OrchardCore.MoodleExporter.Tables;

/// <summary>
/// What is exported of one table. In every expression <c>t</c> is the table itself, <c>{name}</c> is a table of this
/// Moodle with its prefix, and, for the rows of an activity, <c>cm</c> is the course module and <c>a</c> the activity.
/// </summary>
/// <param name="name">The name in the package, without the prefix.</param>
internal sealed class ExportedTable(string name)
{
    private static readonly char[] _separators = [' ', '\r', '\n', '\t'];

    /// <summary>
    /// Gets the name in the package, without the prefix.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the table in the database, when its name is another one.
    /// </summary>
    public string Source { get; init; } = name;

    /// <summary>
    /// Gets the columns that are exported. A question mark follows one that not every supported version has.
    /// </summary>
    public string Columns { get; init; } = string.Empty;

    /// <summary>
    /// Gets the columns that are known and stay behind, as nothing needs them.
    /// </summary>
    public string Skipped { get; init; } = string.Empty;

    /// <summary>
    /// Gets the columns that hold a password or a key. They are never exported, except a person's password on request.
    /// </summary>
    public string Secrets { get; init; } = string.Empty;

    /// <summary>
    /// Gets a secret of which only is exported whether there is one.
    /// </summary>
    public string Masked { get; init; }

    /// <summary>
    /// Gets the expression of the id, when it isn't the column <c>id</c>.
    /// </summary>
    public string Id { get; init; } = "t.id";

    /// <summary>
    /// Gets the kind of activity the rows belong to, or <see langword="null"/>.
    /// </summary>
    public string Module { get; init; }

    /// <summary>
    /// Gets the joins. Those of a row inside an activity have the table itself too.
    /// </summary>
    public string Joins { get; init; }

    /// <summary>
    /// Gets the columns of other tables that are added.
    /// </summary>
    public IReadOnlyList<(string Name, string Expression)> Extra { get; init; } = [];

    /// <summary>
    /// Gets the columns that are exported as something else.
    /// </summary>
    public IReadOnlyList<(string Name, string Expression)> Replaced { get; init; } = [];

    /// <summary>
    /// Gets which rows are exported.
    /// </summary>
    public string Where { get; init; }

    /// <summary>
    /// Gets the expression of the course. Activities have their own.
    /// </summary>
    public string Course { get; init; }

    /// <summary>
    /// Gets a value indicating whether a row can belong to no course.
    /// </summary>
    public bool IsCourseOptional { get; init; }

    /// <summary>
    /// Gets the expression of the person whose record it is. Content others replied to, such as a forum post, has none.
    /// </summary>
    public string Person { get; init; }

    /// <summary>
    /// Gets the order. Rows that belong to others come in the order of those.
    /// </summary>
    public string Order { get; init; } = "t.id";

    /// <summary>
    /// Gets a value indicating whether many Moodle sites don't have the table, so its absence is no news.
    /// </summary>
    public bool IsOptional { get; init; }

    /// <summary>
    /// Gets a value indicating whether the rows are counted and stay behind.
    /// </summary>
    public bool IsCountedOnly { get; init; }

    /// <summary>
    /// Gets a value indicating whether the table has the settings of a kind of activity.
    /// </summary>
    public bool IsActivity => Module is not null && Joins is null;

    /// <summary>
    /// Splits a list of columns.
    /// </summary>
    /// <param name="columns">The list.</param>
    /// <returns>Each column, and whether every supported version has it.</returns>
    public static IEnumerable<(string Name, bool IsAlwaysThere)> Split(string columns)
        => columns.Split(_separators, StringSplitOptions.RemoveEmptyEntries).Select(column => (column.TrimEnd('?'), !column.EndsWith('?')));
}
