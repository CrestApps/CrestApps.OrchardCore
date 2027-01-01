using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Provider.MySql;
using YesSql.Provider.PostgreSql;
using YesSql.Provider.Sqlite;
using YesSql.Provider.SqlServer;

namespace CrestApps.OrchardCore.Tests.Core.YesSql;

/// <summary>
/// The condition on a list parameter is the one each database accepts: PostgreSQL gets the list as one array.
/// </summary>
public sealed class ListParameterSqlTests
{
    public static TheoryData<ISqlDialect, string, string> Dialects => new()
    {
        { new SqliteDialect(), "col IN @ids", "col NOT IN @ids" },
        { new SqlServerDialect(), "col IN @ids", "col NOT IN @ids" },
        { new MySqlDialect(), "col IN @ids", "col NOT IN @ids" },
        { new PostgreSqlDialect(), "col = any(@ids)", "col <> all(@ids)" },
    };

    [Theory]
    [MemberData(nameof(Dialects))]
    public void InListAndNotInList_WriteTheConditionTheDatabaseAccepts(ISqlDialect dialect, string expectedIn, string expectedNotIn)
    {
        // Act
        var inList = dialect.InList("col", "@ids");
        var notInList = dialect.NotInList("col", "@ids");

        // Assert
        Assert.Equal(expectedIn, inList);
        Assert.Equal(expectedNotIn, notInList);
    }
}
