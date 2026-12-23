using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Banking.AchOrigination.Controllers;
using CrestApps.OrchardCore.Banking.Disbursements.Controllers;
using CrestApps.OrchardCore.Tests.Architecture;
using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.Tests.Banking;

/// <summary>
/// What the Banking pages post: a bank file is downloaded only by a post, because a download is recorded and keeps the
/// file from being sent.
/// </summary>
public sealed class BankingViewsTests
{
    [Theory]
    [InlineData(typeof(AchFilesController))]
    [InlineData(typeof(DisbursementBatchesController))]
    public void ABankFile_IsDownloadedOnlyByAPost(Type controller)
    {
        // Act
        var downloads = controller.GetMethods().Where(method => method.Name == "Download").ToList();

        // Assert
        Assert.NotEmpty(downloads);
        Assert.All(downloads, method => Assert.NotEmpty(method.GetCustomAttributes(typeof(HttpPostAttribute), inherit: true)));
    }

    [Fact]
    public void TheLinksThatDownloadABankFile_PostWithTheAntiforgeryTokenOfThePage()
    {
        // Act
        var links = Views()
            .SelectMany(view => Regex.Matches(view.Text, "<a [^\\n]*asp-action=\"Download\"[^\\n]*").Select(match => (view.Name, match.Value)))
            .ToList();

        // Assert
        Assert.NotEmpty(links);
        Assert.All(links, link => Assert.Matches("data-url-af=\"(RemoveUrl )?UnsafeUrl\"", link.Value));
    }

    private static List<(string Name, string Text)> Views()
    {
        var root = Path.Combine(FindRepositoryRoot(), "src", "Modules", "CrestApps.OrchardCore.Banking", "Views");

        return SourceTreeFiles.Enumerate(root, "*.cshtml", SourceTreeFiles.IsBuildOutputDirectory)
            .Select(path => (Path.GetFileName(path), File.ReadAllText(path)))
            .ToList();
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
