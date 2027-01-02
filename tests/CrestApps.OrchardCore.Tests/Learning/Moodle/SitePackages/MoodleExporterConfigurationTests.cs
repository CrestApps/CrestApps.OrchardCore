using CrestApps.OrchardCore.MoodleExporter;
using CrestApps.OrchardCore.MoodleExporter.Configuration;
using CrestApps.OrchardCore.MoodleExporter.Courses;
using CrestApps.OrchardCore.MoodleExporter.Tables;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.SitePackages;

public sealed class MoodleExporterConfigurationTests
{
    [Theory]
    [InlineData("$CFG->passwordpeppers = [1 => '#GV]NLie|x$H9[$rW%94bXZvJHa%z'];", true)]
    [InlineData("$CFG->passwordpeppers[2] = 'another';", true)]
    [InlineData("// $CFG->passwordpeppers = [1 => 'x'];", false)]
    [InlineData("$CFG->dbhost = 'localhost';", false)]
    public void Peppers_AreNoticed_AndNotRead(string php, bool expected)
    {
        var config = MoodleConfig.Read("<?php\n" + php);

        Assert.Equal(expected, config.HasPeppers);
        Assert.Null(config.Get("passwordpeppers"));
    }

    [Fact]
    public void PlainValues_AreReadFromConfig()
    {
        // Arrange
        const string php = """
            <?php  // Moodle configuration file
            unset($CFG);
            $CFG = new stdClass();
            $CFG->dbtype    = 'mariadb';
            # $CFG->dbhost = 'old-host';
            $CFG->dbhost    = "db.internal";   // $CFG->dbhost = 'another';
            /* $CFG->dbname = 'not this';
               $CFG->dbuser = 'nor this'; */
            $CFG->dbname='moodle';
            $CFG->dbpass    = 'it\'s a #secret; with // signs \\ and "quotes"';
            $CFG->prefix    = 'mdl_';
            $CFG->dboptions = array (
              'dbpersist' => 0,
              'dbport' => 3307,
              'dbsocket' => '/run/mysqld.sock',
              'dbcollation' => 'utf8mb4_unicode_ci',
            );
            $CFG->wwwroot = 'https://moodle.test';
            $CFG->admin = 'admin';
            $CFG->directorypermissions = 02777;
            """;

        // Act
        var config = MoodleConfig.Read(php);

        // Assert
        Assert.Equal("mariadb", config.Get("dbtype"));
        Assert.Equal("db.internal", config.Get("dbhost"));
        Assert.Equal("moodle", config.Get("dbname"));
        Assert.Null(config.Get("dbuser"));
        Assert.Equal("""it's a #secret; with // signs \ and "quotes" """.TrimEnd(), config.Get("dbpass"));
        Assert.Equal("3307", config.Get("dbport"));
        Assert.Equal("/run/mysqld.sock", config.Get("dbsocket"));
        Assert.Equal("https://moodle.test", config.Get("wwwroot"));
        Assert.Empty(config.Computed);
    }

    [Theory]
    [InlineData("$CFG->dbhost = getenv('DB_HOST');")]
    [InlineData("$CFG->dbhost = getenv('DB_HOST') ?: 'localhost';")]
    [InlineData("$CFG->dbhost = 'db' . $number;")]
    [InlineData("$CFG->dbhost = \"db$number\";")]
    [InlineData("$CFG->dbhost = 'a' . 'b';")]
    [InlineData("if ($isTest) { $CFG->dbhost = 'test'; } else { $CFG->dbhost = 'live'; }")]
    public void AComputedValue_IsNotGuessed(string php)
    {
        // Act
        var config = MoodleConfig.Read(php);

        // Assert
        Assert.Null(config.Get("dbhost"));
        Assert.Equal(["dbhost"], config.Computed);
    }

    [Theory]
    [InlineData("--nonsense")]
    [InlineData("--output")]
    [InlineData("--output", "--yes")]
    [InlineData("--preview", "--courses", "1,two")]
    [InlineData("--preview", "--active-since", "31/01/2024")]
    [InlineData("--preview", "--volume-size", "2048")]
    [InlineData("--yes")]
    [InlineData("--preview", "--passwords")]
    public void AnOptionThatMakesNoSense_IsExplained(params string[] arguments)
        => Assert.False(string.IsNullOrEmpty(Assert.Throws<ExporterException>(() => ExporterOptions.Parse(arguments)).Message));

    [Fact]
    public void WhatDoesNotChangeThePackage_DoesNotStopATryFromGoingOn()
    {
        // Act
        var first = ExporterOptions.Parse(["--output", "a", "--courses", "1,2"]);
        var second = ExporterOptions.Parse(["--courses", "1,2", "--yes", "--pause", "5", "--output", "a"]);
        var other = ExporterOptions.Parse(["--output", "a", "--courses", "1"]);

        // Assert
        Assert.Equal(first.GetFingerprint(), second.GetFingerprint());
        Assert.NotEqual(first.GetFingerprint(), other.GetFingerprint());
        Assert.Equal([1L, 2L], first.Courses);
    }

    [Fact]
    public void EveryOption_IsInTheHelp()
    {
        // Arrange
        var fields = typeof(ExporterOptions).GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Select(field => field.GetValue(null))
            .OfType<HashSet<string>>()
            .SelectMany(names => names)
            .ToList();

        // Assert
        Assert.True(fields.Count > 20);
        Assert.All(fields, name => Assert.Contains(name, ExporterOptions.Help, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACourseBackup_SaysWhoseItIs()
    {
        // Act
        var backup = await CourseBackupFile.ReadAsync(MoodleLabBackups.PathOf("4.5", "FORK-1"), TestContext.Current.CancellationToken);
        var other = await CourseBackupFile.ReadAsync(MoodleLabBackups.ExpectedPath, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(backup);
        Assert.Equal(32, backup.SiteHash.Length);
        Assert.Equal(DateTimeKind.Utc, backup.MadeUtc.Kind);
        Assert.Null(other);
    }

    [Fact]
    public void ASecret_IsNeverAmongTheColumns()
    {
        // Assert: whoever adds a column that sounds like one has to decide what happens to it.
        string[] words = ["password", "secret", "key", "token", "salt", "pass"];

        Assert.All(ExportedTables.All, table => Assert.DoesNotContain(
            ExportedTable.Split(table.Columns).Select(column => column.Name).Where(column => column != table.Masked),
            column => column is not ("usepassword" or "gradepass") && words.Any(word => column.EndsWith(word, StringComparison.Ordinal))));
        Assert.All(ExportedTables.All, table => Assert.Empty(
            ExportedTable.Split(table.Columns).Intersect(ExportedTable.Split($"{table.Skipped} {table.Secrets}"))));
    }
}
