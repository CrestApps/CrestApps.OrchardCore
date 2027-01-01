using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.Learning.IntegrationTests.Hosting;

/// <summary>
/// How a test host picks its database, and which databases of earlier runs it drops.
/// </summary>
public sealed class TestDatabaseTests
{
    [Theory]
    [InlineData(null, false, false, TestDatabaseKind.Sqlite)]
    [InlineData(null, true, false, TestDatabaseKind.SqlServer)]
    [InlineData(null, false, true, TestDatabaseKind.PostgreSql)]
    [InlineData(TestDatabaseKind.Sqlite, true, true, TestDatabaseKind.Sqlite)]
    [InlineData(TestDatabaseKind.SqlServer, true, true, TestDatabaseKind.SqlServer)]
    [InlineData(TestDatabaseKind.PostgreSql, true, true, TestDatabaseKind.PostgreSql)]
    public void Choose_FollowsTheHostThenTheVariables(TestDatabaseKind? requested, bool hasSqlServer, bool hasPostgreSql, TestDatabaseKind expected)
        => Assert.Equal(expected, TestDatabase.Choose(requested, hasSqlServer, hasPostgreSql));

    [Theory]
    [InlineData(null, true, true)]
    [InlineData(TestDatabaseKind.SqlServer, false, true)]
    [InlineData(TestDatabaseKind.PostgreSql, true, false)]
    public void Choose_WhenTheAnswerIsNotClear_Throws(TestDatabaseKind? requested, bool hasSqlServer, bool hasPostgreSql)
        => Assert.Throws<InvalidOperationException>(() => TestDatabase.Choose(requested, hasSqlServer, hasPostgreSql));

    [Theory]
    [InlineData("crestapps_tests_20261229_0f", true)]
    [InlineData("crestapps_tests_20261231_0f", false)]
    [InlineData("crestapps_tests_20270101_0f", false)]
    [InlineData("crestapps_tests_notadate_0f", false)]
    [InlineData("crestapps_tests_", false)]
    [InlineData("customers_20200101_0f", false)]
    public void IsLeftover_OnlyForADatabaseOfARunMoreThanADayAgo(string name, bool expected)
        => Assert.Equal(expected, TestServerDatabase.IsLeftover(name, new DateTime(2027, 1, 1)));

    [Fact]
    public void NameFor_IsALeftoverTwoDaysLater()
    {
        // Arrange
        var today = new DateTime(2027, 1, 1);

        // Act
        var name = TestServerDatabase.NameFor(today);

        // Assert
        Assert.False(TestServerDatabase.IsLeftover(name, today));
        Assert.True(TestServerDatabase.IsLeftover(name, today.AddDays(2)));
        Assert.True(name.Length <= 63);
    }
}
