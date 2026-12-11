using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Banks;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.FileStorage;
using OrchardCore.Media;
using OrchardCore.Security;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// importQuestionBankFile reads a QTI file only from the media library, with Manage question banks and the media
/// permissions the Media Library checks, and imports or only checks it through the bank manager.
/// </summary>
public sealed class ImportQuestionBankFileToolTests : IAsyncLifetime
{
    private readonly HashSet<string> _permissions = new(StringComparer.Ordinal);
    private readonly Mock<IMediaFileStore> _media = new();
    private BanksTestStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = await BanksTestStore.CreateAsync(TestContext.Current.CancellationToken);

        await using var session = _store.Store.CreateSession();
        var manager = BanksTestStore.Manager(session);
        var bank = await manager.NewBankAsync(TestContext.Current.CancellationToken);
        bank.ItemId = "algebra";
        bank.Name = "algebra";
        bank.Title = "Algebra";
        Assert.True((await manager.SaveBankAsync(bank, isNew: true, TestContext.Current.CancellationToken)).Succeeded);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        var file = new Mock<IFileStoreEntry>();
        file.SetupGet(entry => entry.Name).Returns("quiz.zip");
        file.SetupGet(entry => entry.Path).Returns("imports/quiz.zip");
        file.SetupGet(entry => entry.IsDirectory).Returns(false);
        file.SetupGet(entry => entry.Length).Returns(100);
        _media.Setup(store => store.GetFileInfoAsync("imports/quiz.zip")).ReturnsAsync(file.Object);
        _media.Setup(store => store.GetFileStreamAsync("imports/quiz.zip")).ReturnsAsync(() => new MemoryStream([1, 2, 3]));
    }

    public async ValueTask DisposeAsync()
        => await _store.DisposeAsync();

    [Fact]
    public async Task Import_RefusesWithoutManageQuestionBanks()
    {
        _permissions.Add(MediaPermissions.ManageMedia.Name);
        _permissions.Add(MediaPermissions.ManageMediaFolder.Name);
        await using var session = _store.Store.CreateSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new ImportQuestionBankFileTool(), Services(session), """{ "bank": "algebra", "mediaPath": "imports/quiz.zip" }""");

        Assert.Equal("Nothing was imported: the user isn't allowed to manage question banks.", result);
    }

    [Theory]
    [InlineData("../secrets/quiz.zip")]
    [InlineData("C:/quiz.zip")]
    [InlineData("imports/%2e%2e/quiz.zip")]
    public async Task Import_RefusesAPathOutsideTheMediaLibrary_WithoutReadingIt(string path)
    {
        GrantAll();
        await using var session = _store.Store.CreateSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new ImportQuestionBankFileTool(), Services(session), JsonSerializer.Serialize(new { bank = "algebra", mediaPath = path }));

        Assert.StartsWith("Nothing was imported: '", result, StringComparison.Ordinal);
        _media.Verify(store => store.GetFileInfoAsync(It.IsAny<string>()), Times.Never);
        _media.Verify(store => store.GetFileStreamAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Import_RefusesWithoutTheRightToUseTheMediaFile()
    {
        _permissions.Add(SurveysPermissions.ManageQuestionBanks.Name);
        await using var session = _store.Store.CreateSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new ImportQuestionBankFileTool(), Services(session), """{ "bank": "algebra", "mediaPath": "imports/quiz.zip" }""");

        Assert.Equal("Nothing was imported: the user isn't allowed to use the media file 'imports/quiz.zip'.", result);
        _media.Verify(store => store.GetFileStreamAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Import_ChecksWithoutSaving_ThenImportsIntoTheBank()
    {
        // Arrange
        GrantAll();

        // Act
        string check;
        string import;

        await using (var session = _store.Store.CreateSession())
        {
            check = await SurveyResponsesToolHarness.InvokeAsync(new ImportQuestionBankFileTool(), Services(session), """{ "bank": "algebra", "mediaPath": "imports/quiz.zip", "checkOnly": true }""");
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var afterCheck = await CountQuestionsAsync();

        await using (var session = _store.Store.CreateSession())
        {
            import = await SurveyResponsesToolHarness.InvokeAsync(new ImportQuestionBankFileTool(), Services(session), """{ "bank": "algebra", "mediaPath": "imports/quiz.zip" }""");
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        using var checkDocument = JsonDocument.Parse(check);
        Assert.True(checkDocument.RootElement.GetProperty("checkedOnly").GetBoolean());
        Assert.Equal(1, checkDocument.RootElement.GetProperty("added").GetInt32());
        Assert.Equal(0, afterCheck);

        using var importDocument = JsonDocument.Parse(import);
        Assert.Equal(1, importDocument.RootElement.GetProperty("added").GetInt32());
        Assert.Equal(1, await CountQuestionsAsync());
    }

    private void GrantAll()
    {
        _permissions.Add(SurveysPermissions.ManageQuestionBanks.Name);
        _permissions.Add(MediaPermissions.ManageMedia.Name);
        _permissions.Add(MediaPermissions.ManageMediaFolder.Name);
    }

    private async Task<int> CountQuestionsAsync()
    {
        await using var session = _store.Store.CreateSession();

        return await new QuestionBankQueries(session).CountQuestionsAsync("algebra", TestContext.Current.CancellationToken);
    }

    private ServiceProvider Services(ISession session)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "author")], "Test"));
        var authorizationService = new Mock<IAuthorizationService>();
        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement => _permissions.Contains(requirement.Permission.Name))
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        return new ServiceCollection()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } })
            .AddSingleton(authorizationService.Object)
            .AddSingleton(new QuestionBankStore(session))
            .AddSingleton<IQuestionBankManager>(BanksTestStore.Manager(session))
            .AddSingleton(_media.Object)
            .AddSingleton<ISurveyImportFormat>(new FakeQtiFormat())
            .BuildServiceProvider();
    }

    private sealed class FakeQtiFormat : ISurveyImportFormat
    {
        public string Name => ImportQuestionBankFileTool.QtiFormat;

        public string DisplayName => "QTI";

        public IReadOnlyCollection<string> Extensions { get; } = [".zip", ".xml"];

        public Task<SurveyImportResult> ReadAsync(string fileName, Stream content, CancellationToken cancellationToken = default)
            => Task.FromResult(new SurveyImportResult
            {
                Questions =
                [
                    new BankQuestion
                    {
                        SourceIdentifier = "item1",
                        Question = new SurveyQuestion { ControlType = SurveyControlNames.ShortText, Title = "Imported question" },
                    },
                ],
            });
    }
}
