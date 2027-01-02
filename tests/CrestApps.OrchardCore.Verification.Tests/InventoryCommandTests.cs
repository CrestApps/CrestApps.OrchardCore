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
        Commit("second", ("src/Modules/CrestApps.OrchardCore.Blog/Manifest.cs", "[assembly: Module(Name = \"Caf\u00e9\")]"), ("docs/readme.md", "Docs"));
    }

    [Fact]
    public void Run_TwoCommits_WritesThePageAndTheJson()
    {
        // Act
        var exitCode = Run("--from", "first", "--to", "second", "--markdown", "page.md", "--json", "rows.json");

        // Assert
        Assert.Equal(0, exitCode);

        var page = File.ReadAllText(Path.Combine(_directory.FullName, "page.md"));
        Assert.Contains("| Blog | New |", page, StringComparison.Ordinal);
        Assert.Contains("| Shop | Same |", page, StringComparison.Ordinal);
        Assert.Contains("\"Name\": \"CrestApps.OrchardCore.Blog\"", File.ReadAllText(Path.Combine(_directory.FullName, "rows.json")), StringComparison.Ordinal);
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
    [InlineData("--from", "--output=x", "--to", "second")]
    [InlineData("--unknown", "--from", "first", "--to", "second")]
    public void Run_WhatItCannotDo_IsSaidWithoutAnException(params string[] arguments)
    {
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
