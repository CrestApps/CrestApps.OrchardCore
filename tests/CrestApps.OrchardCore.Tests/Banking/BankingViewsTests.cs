using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Banking.AchOrigination.Controllers;
using CrestApps.OrchardCore.Banking.Disbursements.Controllers;
using CrestApps.OrchardCore.Tests.Architecture;
using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.Tests.Banking;

/// <summary>
/// What the Banking pages ask and post: the questions of the confirm dialog never run a name as HTML, and a bank file is
/// downloaded only by a post, because a download is recorded and keeps the file from being sent.
/// </summary>
public sealed class BankingViewsTests
{
    // An attribute the admin's confirm dialog writes into the page as HTML, with the arguments of its text.
    private static readonly Regex _dialogText = new("data-(?:message|title)=\"@T\\[\"(?:[^\"\\\\]|\\\\.)*\"(?<arguments>[^\\]]*)\\]\"", RegexOptions.Compiled);

    [Fact]
    public void TheQuestionsOfTheConfirmDialog_EncodeTheNamesTheyShowOnceMore()
    {
        // Act
        var questions = Views()
            .SelectMany(view => _dialogText.Matches(view.Text).Select(match => (view.Name, Arguments: match.Groups["arguments"].Value.Trim(',', ' '))))
            .Where(question => question.Arguments.Length > 0)
            .ToList();

        // Assert: the browser decodes the attribute once, and the dialog then reads the text as HTML.
        Assert.True(questions.Count > 5, "The Banking views have questions with names in them.");
        Assert.All(questions, question => Assert.True(
            question.Arguments.StartsWith("Html.Encode(", StringComparison.Ordinal) && question.Arguments.EndsWith(')'),
            $"{question.Name} shows '{question.Arguments}' without Html.Encode."));
    }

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
