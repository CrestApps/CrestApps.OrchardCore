using System.Text;
using CrestApps.OrchardCore.Verification.Inventory;

namespace CrestApps.OrchardCore.Verification.Tests;

/// <summary>
/// Runs the command on a small repository of its own.
/// </summary>
public sealed class InventoryCommandTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("inventory");
    private readonly StringWriter _output = new();

    public InventoryCommandTests()
    {
        Git("init", "--quiet");
        Commit("first", ("src/Modules/CrestApps.OrchardCore.Shop/Manifest.cs", "\uFEFF[assembly: Module(Name = \"Shop\")]\r\n"));
        Commit("changed", ("src/Modules/CrestApps.OrchardCore.Shop/Order.cs", "public class Order;"), ("src/Modules/CrestApps.OrchardCore.Tags/Manifest.cs", "[assembly: Module(Name = \"Tags\")]"));
        Commit("second", ("src/Modules/CrestApps.OrchardCore.Blog/Manifest.cs", "[assembly: Module(Name = \"Caf\u00e9\")]"), ("docs/readme.md", "Docs"));
    }

    [Fact]
    public void Run_TwoCommits_WritesThePageAndTheJson()
    {
        // Act
        var exitCode = Run("--from", "first", "--to", "second", "--markdown", "page.md", "--json", "rows.json", "--title", "What is new");

        // Assert
        Assert.Equal(0, exitCode);

        var page = File.ReadAllText(Path.Combine(_directory.FullName, "page.md"));
        Assert.StartsWith("# What is new\n", page, StringComparison.Ordinal);
        Assert.Contains("| Blog | New |", page, StringComparison.Ordinal);
        Assert.Contains("| Shop | Changed | 1 | 0 | 0 | 0 | 0 | 1 (+1, -0) |", page, StringComparison.Ordinal);
        Assert.Contains("Generated from the source of `first` (`", page, StringComparison.Ordinal);
        Assert.Contains("\"Name\": \"CrestApps.OrchardCore.Blog\"", File.ReadAllText(Path.Combine(_directory.FullName, "rows.json")), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_OnlyChanged_LeavesOutWhatIsTheSame()
    {
        // Act
        Run("--from", "changed", "--to", "second");
        var all = _output.ToString();
        _output.GetStringBuilder().Clear();
        Run("--from", "changed", "--to", "second", "--only-changed");

        // Assert
        Assert.Contains("| Shop | Same |", all, StringComparison.Ordinal);
        Assert.DoesNotContain("| Shop |", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("| Blog | New |", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_AFileThatMovedToAnotherModule_ChangesBothModules()
    {
        // Arrange
        File.Move(Path.Combine(_directory.FullName, "src/Modules/CrestApps.OrchardCore.Shop/Order.cs"), Path.Combine(_directory.FullName, "src/Modules/CrestApps.OrchardCore.Tags/Order.cs"));
        Commit("moved");

        // Act
        Run("--from", "second", "--to", "moved");

        // Assert
        Assert.Contains("| Shop | Changed |", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("| Tags | Changed |", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Git_StopsBeforeItReadItsInput_ShowsItsOwnMessage()
    {
        // Arrange
        var repository = new GitRepository(_directory.FullName);
        var input = Enumerable.Repeat(new string('x', 100), 100_000);

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => repository.Run(input, ["cat-file", "--nope"]));

        // Assert
        Assert.Contains("nope", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_FromASubfolder_ReadsTheSameFiles()
    {
        // Arrange
        Run("--from", "first", "--to", "second");
        var expected = _output.ToString();
        _output.GetStringBuilder().Clear();

        // Act
        var exitCode = InventoryCommand.Run(["--from", "first", "--to", "second"], Path.Combine(_directory.FullName, "docs"), _output);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("| Blog | New |", expected, StringComparison.Ordinal);
        Assert.Equal(expected, _output.ToString());
    }

    [Fact]
    public void Run_Check_FailsOnlyWhenARowIsMissing()
    {
        // Arrange
        Run("--from", "first", "--to", "first", "--markdown", "page.md");

        // Act
        var same = Run("--to", "first", "--check", "page.md");
        var newer = Run("--to", "second", "--check", "page.md");

        // Assert
        Assert.Equal(0, same);
        Assert.Equal(1, newer);
        Assert.Contains("No row for the module CrestApps.OrchardCore.Blog.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_AStepNumberNoSiteCanReach_IsSaidWithoutAnException()
    {
        // Arrange
        Commit("odd", ("src/Modules/CrestApps.OrchardCore.Shop/OddMigrations.cs", "class OddMigrations : DataMigration { int UpdateFrom99999999999() => 1; }"));

        // Act
        var exitCode = Run("--from", "first", "--to", "odd");

        // Assert
        Assert.Equal(2, exitCode);
    }

    [Fact]
    public void Run_ACommitWithoutModules_Fails()
    {
        // Arrange
        File.WriteAllText(Path.Combine(_directory.FullName, "page.md"), "nothing");
        Directory.Delete(Path.Combine(_directory.FullName, "src"), true);
        Commit("empty");

        // Act
        var exitCode = Run("--to", "empty", "--check", "page.md");

        // Assert
        Assert.Equal(2, exitCode);
        Assert.Contains("'empty' has no module", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--from", "nosuch", "--to", "second")]
    [InlineData("--to", "second", "--check", "nofile.md")]
    [InlineData("--to", "second")]
    [InlineData("--from", "first")]
    [InlineData("--from", "first", "--to", "second", "--title", "--other")]
    [InlineData("--from", "first", "--to", "first", "--check", "page.md")]
    [InlineData("--to", "first", "--check", "page.md", "--only-changed")]
    [InlineData("--unknown", "--from", "first", "--to", "second")]
    public void Run_WhatItCannotDo_IsSaidWithoutAnException(params string[] arguments)
    {
        // Arrange
        Run("--from", "first", "--to", "first", "--markdown", "page.md");
        _output.GetStringBuilder().Clear();

        // Act
        var exitCode = Run(arguments);

        // Assert
        Assert.Equal(2, exitCode);
        Assert.NotEmpty(_output.ToString());
    }

    public void Dispose()
    {
        _output.Dispose();

        // Git marks its objects read-only, and Windows doesn't delete such a file.
        foreach (var file in _directory.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }

        _directory.Delete(true);
    }

    private int Run(params string[] arguments)
    {
        return InventoryCommand.Run(arguments, _directory.FullName, _output);
    }

    private void Commit(
        string tag,
        params (string Path, string Text)[] files)
    {
        foreach (var (path, text) in files)
        {
            var file = new FileInfo(Path.Combine(_directory.FullName, path));
            file.Directory.Create();
            File.WriteAllText(file.FullName, text, new UTF8Encoding(false));
        }

        Git("add", "--all");
        Git("-c", "user.name=Test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "--message", tag);
        Git("-c", "tag.gpgsign=false", "tag", tag);
    }

    private void Git(params string[] arguments)
    {
        // GitRepository asks git for the root of the checkout, which "init" is about to make.
        if (arguments[0] == "init")
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", arguments) { WorkingDirectory = _directory.FullName });
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);

            return;
        }

        new GitRepository(_directory.FullName).Run(arguments);
    }
}
