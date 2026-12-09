using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Tests.Surveys.AI;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Surveys.Authoring;

/// <summary>
/// The template form's rules moved from SurveyTemplatesController into SurveyTemplateEditor. A change that keeps the
/// questions (the record tools' template editor) never blanks them; the form's own post without questions does, as before.
/// </summary>
public sealed class SurveyTemplateEditorTests : IAsyncLifetime
{
    private SurveyResponsesToolHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await SurveyResponsesToolHarness.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Fact]
    public async Task ApplyAsync_KeepingTheDefinition_ChangesTheTitle_AndKeepsTheQuestions()
    {
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);
        var editor = services.GetRequiredService<SurveyTemplateEditor>();
        var template = new SurveyTemplate { ItemId = "t1", Name = "weekly", Title = "Weekly", Definition = SurveyResponsesToolHarness.Quiz() };

        var errors = await editor.ApplyAsync(User(services), template, new SurveyTemplateFields { Title = "Weekly Check", Name = "weekly", KeepDefinition = true }, isNew: false, TestContext.Current.CancellationToken);

        Assert.Empty(errors);
        Assert.Equal("Weekly Check", template.Title);
        Assert.Equal(["q1", "essay"], template.Definition.Pages.SelectMany(page => page.Questions).Select(question => question.Id));
    }

    [Fact]
    public async Task ApplyAsync_WithoutQuestions_AndWithoutKeepingThem_BlanksTheDefinition_AsTheFormDoes()
    {
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);
        var editor = services.GetRequiredService<SurveyTemplateEditor>();
        var template = new SurveyTemplate { ItemId = "t1", Name = "weekly", Title = "Weekly", Definition = SurveyResponsesToolHarness.Quiz() };

        var errors = await editor.ApplyAsync(User(services), template, new SurveyTemplateFields { Title = "Weekly", Name = "weekly" }, isNew: false, TestContext.Current.CancellationToken);

        Assert.Empty(errors);
        Assert.Empty(template.Definition.Pages.SelectMany(page => page.Questions ?? []));
    }

    [Fact]
    public async Task ApplyAsync_RefusesTheBlankTemplatesName_AndAMissingTitle()
    {
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);
        var editor = services.GetRequiredService<SurveyTemplateEditor>();
        var template = new SurveyTemplate { ItemId = "t1", Definition = SurveyResponsesToolHarness.Quiz() };

        var errors = await editor.ApplyAsync(User(services), template, new SurveyTemplateFields { Name = CrestApps.OrchardCore.Surveys.SurveyTemplateNames.Blank, KeepDefinition = true }, isNew: false, TestContext.Current.CancellationToken);

        Assert.Equal([nameof(SurveyTemplateFields.Title), nameof(SurveyTemplateFields.Name)], errors.Select(error => error.Field));
        Assert.Null(template.Title);
    }

    private static System.Security.Claims.ClaimsPrincipal User(IServiceProvider services)
        => services.GetRequiredService<IHttpContextAccessor>().HttpContext.User;
}
