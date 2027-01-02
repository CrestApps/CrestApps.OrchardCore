using System.Globalization;
using System.Text;
using CrestApps.OrchardCore.MoodleExporter.Database;

namespace CrestApps.OrchardCore.MoodleExporter.Tables;

/// <summary>
/// Writes the queries of a table.
/// </summary>
internal sealed class TableQuery
{
    private readonly ExportedTable _table;
    private readonly MoodleDatabase _database;
    private readonly ExportScope _scope;
    private readonly IReadOnlySet<string> _present;

    /// <summary>
    /// Initializes a new instance of the <see cref="TableQuery"/> class.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="database">The database.</param>
    /// <param name="scope">What is left out.</param>
    public TableQuery(ExportedTable table, MoodleDatabase database, ExportScope scope)
    {
        _table = table;
        _database = database;
        _scope = scope;
        _present = database.GetColumns(table.Source);

        var known = ExportedTable.Split(table.Columns).ToList();
        Missing = [.. known.Where(column => column.IsAlwaysThere && !_present.Contains(column.Name)).Select(column => column.Name)];

        Unknown = table.IsCountedOnly ? [] : [.. _present
            .Except(known.Select(column => column.Name))
            .Except(ExportedTable.Split($"id {table.Skipped} {table.Secrets}").Select(column => column.Name))
            .Order(StringComparer.Ordinal)];

        var columns = known.Select(column => column.Name).Where(_present.Contains).ToList();

        if (scope.HasPasswords && table.Name == ExportedTables.Users)
        {
            columns.Add("password");
        }

        Columns = [.. columns, .. GetExtra().Select(extra => extra.Name)];
    }

    /// <summary>
    /// Gets the columns of the rows, after the id.
    /// </summary>
    public IReadOnlyList<string> Columns { get; }

    /// <summary>
    /// Gets the columns every supported version has and this database lacks.
    /// </summary>
    public IReadOnlyList<string> Missing { get; }

    /// <summary>
    /// Gets the columns of this database that the exporter doesn't know.
    /// </summary>
    public IReadOnlyList<string> Unknown { get; }

    /// <summary>
    /// Writes the query that reads the rows.
    /// </summary>
    /// <param name="moduleId">The course module whose rows to read, for the rows of an activity.</param>
    /// <returns>The query.</returns>
    public string Read(long? moduleId)
    {
        var extra = GetExtra().ToDictionary(column => column.Name, column => column.Expression, StringComparer.Ordinal);
        var sql = new StringBuilder("SELECT ").Append(_table.Id).Append(" AS id");

        foreach (var column in Columns)
        {
            sql.Append(", ").Append(GetExpression(column, extra)).Append(" AS ").Append(_database.Quote(column));
        }

        AppendRows(sql, moduleId);

        return sql.Append(" ORDER BY ").Append(_table.Order).ToString();
    }

    /// <summary>
    /// Writes the query that counts the rows.
    /// </summary>
    /// <returns>The query.</returns>
    public string Count()
    {
        var sql = new StringBuilder("SELECT COUNT(*)");
        AppendRows(sql, moduleId: null);

        return sql.ToString();
    }

    private string GetExpression(string column, Dictionary<string, string> extra)
    {
        if (extra.TryGetValue(column, out var expression))
        {
            return expression;
        }

        var own = "t." + _database.Quote(column);

        return column == _table.Masked
            ? $"CASE WHEN {own} IS NULL OR {own} = '' THEN '' ELSE '*' END"
            : _table.Replaced.FirstOrDefault(replaced => replaced.Name == column).Expression ?? own;
    }

    private IEnumerable<(string Name, string Expression)> GetExtra()
        => _table.Module is null ? _table.Extra
            : _table.IsActivity ? [.. _table.Extra, ("coursemoduleid", "cm.id"), ("contextid", "(SELECT x.id FROM {context} x WHERE x.contextlevel = 70 AND x.instanceid = cm.id)")]
            : [.. _table.Extra, ("coursemoduleid", "cm.id"), ("courseid", "cm.course")];

    private void AppendRows(StringBuilder sql, long? moduleId)
    {
        var conditions = new List<string>();
        var course = _table.Course;

        if (_table.Module is null)
        {
            sql.Append(" FROM {").Append(_table.Source).Append("} t ").Append(_table.Joins);
        }
        else
        {
            sql.Append(" FROM {course_modules} cm JOIN {modules} m ON m.id = cm.module JOIN {").Append(_table.Module).Append("} ")
                .Append(_table.IsActivity ? 't' : 'a').Append(" ON ").Append(_table.IsActivity ? 't' : 'a').Append(".id = cm.instance ").Append(_table.Joins);
            conditions.Add($"m.name = '{_table.Module}'");
            conditions.Add("cm.deletioninprogress = 0");
            course = "cm.course";

            if (moduleId is { } id)
            {
                conditions.Add("cm.id = " + Write(id));
            }
        }

        if (_table.Where is not null)
        {
            conditions.Add($"({_table.Where})");
        }

        if (course is not null)
        {
            var ofCourse = new List<string> { $"{course} <> {Write(_scope.FrontPageId)}" };

            if (_scope.Courses is not null)
            {
                ofCourse.Add($"{course} IN ({Write(_scope.Courses)})");
            }

            if (_scope.WithoutCourses.Count > 0)
            {
                ofCourse.Add($"{course} NOT IN ({Write(_scope.WithoutCourses)})");
            }

            var condition = string.Join(" AND ", ofCourse);
            conditions.Add(_table.IsCourseOptional ? $"({course} IS NULL OR ({condition}))" : condition);
        }

        if (_scope.ActiveSince is { } since && _table.Person is { } person)
        {
            conditions.Add($"({person} IS NULL OR {person} = 0 OR {person} IN (SELECT u.id FROM {{user}} u WHERE GREATEST(u.lastaccess, u.lastlogin, u.currentlogin, u.timecreated) >= {Write(since)}))");
        }

        if (conditions.Count > 0)
        {
            sql.Append(" WHERE ").AppendJoin(" AND ", conditions);
        }
    }

    private static string Write(long number)
        => number.ToString(CultureInfo.InvariantCulture);

    private static string Write(IReadOnlyCollection<long> numbers)
        => numbers.Count == 0 ? "0" : string.Join(", ", numbers.Select(Write));
}
