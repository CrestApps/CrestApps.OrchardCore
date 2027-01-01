using YesSql;
using YesSql.Provider;

namespace CrestApps.OrchardCore.YesSql.Core.Services;

/// <summary>
/// Writes the condition that compares a column with a list passed to Dapper as one parameter.
/// </summary>
/// <remarks>
/// On most databases Dapper replaces the parameter of <c>IN @ids</c> with one parameter per value. On PostgreSQL it sends
/// the list as one array instead, so the database reads <c>IN $1</c> and refuses the statement (42601), which also makes
/// it refuse every later statement of the same transaction. There the condition has to be <c>= any(@ids)</c>.
/// </remarks>
public static class ListParameterSql
{
    /// <summary>
    /// Returns the condition that a column holds one of the values in a list parameter.
    /// </summary>
    /// <param name="dialect">The dialect of the database.</param>
    /// <param name="column">The column, quoted for the dialect.</param>
    /// <param name="parameterName">The name of the parameter, with its <c>@</c>, such as <c>@ids</c>.</param>
    /// <returns>The condition.</returns>
    public static string InList(this ISqlDialect dialect, string column, string parameterName)
    {
        Validate(dialect, column, parameterName);

        return column + (dialect is IArrayParameterDialect arrays
            ? arrays.InArrayOperator(parameterName)
            : dialect.InOperator(parameterName));
    }

    /// <summary>
    /// Returns the condition that a column holds none of the values in a list parameter.
    /// </summary>
    /// <param name="dialect">The dialect of the database.</param>
    /// <param name="column">The column, quoted for the dialect.</param>
    /// <param name="parameterName">The name of the parameter, with its <c>@</c>, such as <c>@ids</c>.</param>
    /// <returns>The condition.</returns>
    public static string NotInList(this ISqlDialect dialect, string column, string parameterName)
    {
        Validate(dialect, column, parameterName);

        return column + (dialect is IArrayParameterDialect arrays
            ? arrays.NotInArrayOperator(parameterName)
            : dialect.NotInOperator(parameterName));
    }

    private static void Validate(ISqlDialect dialect, string column, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(dialect);
        ArgumentException.ThrowIfNullOrEmpty(column);
        ArgumentException.ThrowIfNullOrEmpty(parameterName);
    }
}
