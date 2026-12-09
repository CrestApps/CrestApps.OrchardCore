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
using OrchardCore.DisplayManagement;
using OrchardCore.Security;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// listBankQuestions, changeBankQuestions and deleteBankQuestions act as the bank's page does: View question banks to
/// read, Manage question banks to change, through the question bank manager.
/// </summary>
public sealed class SurveyBankToolsTests : IAsyncLifetime
{
    private readonly HashSet<string> _permissions = new(StringComparer.Ordinal);
    private BanksTestStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = await BanksTestStore.CreateAsync(TestContext.Current.CancellationToken);

        await using var session = _store.Store.CreateSession();
        var manager = BanksTestStore.Manager(session);

        foreach (var name in new[] { "algebra", "geometry" })
        {
            var bank = await manager.NewBankAsync(TestContext.Current.CancellationToken);
            bank.ItemId = name;
            bank.Name = name;
            bank.Title = name.ToUpperInvariant();
            Assert.True((await manager.SaveBankAsync(bank, isNew: true, TestContext.Current.CancellationToken)).Succeeded);
        }

        foreach (var (id, retired) in new[] { ("x1", false), ("x2", false), ("x3", true) })
        {
            var question = await manager.NewQuestionAsync("algebra", SurveyControlNames.ShortText, TestContext.Current.CancellationToken);
            question.ItemId = id;
            question.Question.Id = id;
            question.Question.Name = id;
            question.Question.Title = "Question " + id;
            question.Retired = retired;
            var saved = await manager.SaveQuestionAsync(question, isNew: true, TestContext.Current.CancellationToken);
            Assert.True(saved.Succeeded, string.Join(" ", saved.Errors));
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
        => await _store.DisposeAsync();

    [Fact]
    public async Task ListBankQuestions_NeedsViewQuestionBanks_AndListsTheActiveQuestions()
    {
        await using var session = _store.Store.CreateSession();

        var refused = await SurveyResponsesToolHarness.InvokeAsync(new ListBankQuestionsTool(), Services(session), """{ "bank": "algebra" }""");
        _permissions.Add(SurveysPermissions.ViewQuestionBanks.Name);
        var result = await SurveyResponsesToolHarness.InvokeAsync(new ListBankQuestionsTool(), Services(session), """{ "bank": "algebra" }""");
        var retired = await SurveyResponsesToolHarness.InvokeAsync(new ListBankQuestionsTool(), Services(session), """{ "bank": "algebra", "show": "retired" }""");

        Assert.Equal("Nothing was listed: the user isn't allowed to view question banks.", refused);
        using var document = JsonDocument.Parse(result);
        Assert.Equal(["x1", "x2"], document.RootElement.GetProperty("questions").EnumerateArray().Select(item => item.GetProperty("id").GetString()).Order());
        Assert.Contains("\"id\":\"x3\"", retired, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeBankQuestions_NeedsManageQuestionBanks_AndRetiresAndMoves()
    {
        // Arrange
        _permissions.Add(SurveysPermissions.ViewQuestionBanks.Name);

        // Act
        string refused;

        await using (var session = _store.Store.CreateSession())
        {
            refused = await SurveyResponsesToolHarness.InvokeAsync(new ChangeBankQuestionsTool(), Services(session), """{ "action": "retire", "questionIds": ["x1"] }""");
        }

        _permissions.Add(SurveysPermissions.ManageQuestionBanks.Name);

        await using (var session = _store.Store.CreateSession())
        {
            await SurveyResponsesToolHarness.InvokeAsync(new ChangeBankQuestionsTool(), Services(session), """{ "action": "retire", "questionIds": ["x1"] }""");
            await SurveyResponsesToolHarness.InvokeAsync(new ChangeBankQuestionsTool(), Services(session), """{ "action": "move", "questionIds": ["x2"], "targetBank": "geometry" }""");
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal("Nothing was changed: the user isn't allowed to manage question banks.", refused);

        await using var check = _store.Store.CreateSession();
        var questions = new BankQuestionStore(check);
        Assert.True((await questions.FindByIdAsync("x1", TestContext.Current.CancellationToken)).Retired);
        Assert.Equal("geometry", (await questions.FindByIdAsync("x2", TestContext.Current.CancellationToken)).BankId);
    }

    [Fact]
    public async Task DeleteBankQuestions_NeedsManageQuestionBanks_AndDeletes()
    {
        string refused;

        await using (var session = _store.Store.CreateSession())
        {
            refused = await SurveyResponsesToolHarness.InvokeAsync(new DeleteBankQuestionsTool(), Services(session), """{ "questionIds": ["x1"] }""");
        }

        _permissions.Add(SurveysPermissions.ManageQuestionBanks.Name);

        await using (var session = _store.Store.CreateSession())
        {
            var result = await SurveyResponsesToolHarness.InvokeAsync(new DeleteBankQuestionsTool(), Services(session), """{ "questionIds": ["x1"] }""");
            Assert.Contains("\"deleted\":1", result, StringComparison.Ordinal);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal("Nothing was deleted: the user isn't allowed to manage question banks.", refused);

        await using var check = _store.Store.CreateSession();
        Assert.Null(await new BankQuestionStore(check).FindByIdAsync("x1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SaveBankQuestion_NeedsManageQuestionBanks_AndAType_AndSavesTheBankFields()
    {
        string refused;
        string noType;
        string saved;

        await using (var session = _store.Store.CreateSession())
        {
            refused = await SurveyResponsesToolHarness.InvokeAsync(new SaveBankQuestionTool(), Services(session), """{ "questionId": "x1", "tags": ["algebra"] }""");
        }

        _permissions.Add(SurveysPermissions.ManageQuestionBanks.Name);

        await using (var session = _store.Store.CreateSession())
        {
            noType = await SurveyResponsesToolHarness.InvokeAsync(new SaveBankQuestionTool(), Services(session), """{ "bank": "algebra" }""");
            saved = await SurveyResponsesToolHarness.InvokeAsync(new SaveBankQuestionTool(), Services(session), """{ "questionId": "x1", "tags": ["linear", "easy"], "difficulty": 1 }""");
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal("Nothing was saved: the user isn't allowed to manage question banks.", refused);
        Assert.StartsWith("Nothing was saved: give the question's type. The types are:", noType, StringComparison.Ordinal);
        Assert.Contains("\"saved\":true", saved, StringComparison.Ordinal);

        await using var check = _store.Store.CreateSession();
        var question = await new BankQuestionStore(check).FindByIdAsync("x1", TestContext.Current.CancellationToken);
        Assert.Equal(["linear", "easy"], question.Tags);
        Assert.Equal(1, question.Difficulty);
        Assert.Equal(2, question.Revision);
    }

    [Fact]
    public async Task QuestionBankKind_DeletesABankWithItsQuestions_AndRefusesANameAnotherBankUses()
    {
        await using (var session = _store.Store.CreateSession())
        {
            var services = Services(session);
            var bank = await CrestApps.OrchardCore.Surveys.AI.Services.SurveyRecordKinds.NewBankAsync(services, TestContext.Current.CancellationToken);
            bank.Name = "geometry";
            bank.Title = "Again";

            var validation = await CrestApps.OrchardCore.Surveys.AI.Services.SurveyRecordKinds.ValidateBankAsync(services, bank, TestContext.Current.CancellationToken);
            var algebra = await CrestApps.OrchardCore.Surveys.AI.Services.SurveyRecordKinds.FindBankAsync(services, "algebra", TestContext.Current.CancellationToken);
            var deleted = await CrestApps.OrchardCore.Surveys.AI.Services.SurveyRecordKinds.DeleteBankAsync(services, algebra, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            Assert.False(validation.Succeeded);
            Assert.True(deleted);
        }

        await using var check = _store.Store.CreateSession();
        Assert.Null(await new BankQuestionStore(check).FindByIdAsync("x2", TestContext.Current.CancellationToken));
        Assert.Null(await new QuestionBankStore(check).FindByIdAsync("algebra", TestContext.Current.CancellationToken));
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
            .AddSingleton<IQuestionBankQueries>(new QuestionBankQueries(session))
            .AddSingleton<IQuestionBankManager>(BanksTestStore.Manager(session))
            .AddSingleton(new BankQuestionStore(session))
            .AddSingleton<ISurveyControlRegistry>(new BanksControlRegistry())
            .AddSingleton(provider => new BankQuestionEditor(
                provider.GetRequiredService<IQuestionBankManager>(),
                provider.GetRequiredService<ISurveyControlRegistry>(),
                Mock.Of<IDisplayManager<SurveyQuestion>>()))
            .BuildServiceProvider();
    }
}
