using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.IntegrationTests;

/// <summary>
/// Saving a question, a page or the survey settings in the designer, with the fields the editor showed and nothing
/// changed, keeps every visibility mode and formula the draft had: choices, endings, pages and branches.
/// </summary>
[Collection(SurveysSiteCollection.Name)]
public sealed partial class SurveyDesignerRoundTripTests
{
    private const string ChoiceFormula = "[age] < 10";
    private const string FormulaOnlyChoice = "[age] >= 18";
    private const string PageFormula = "[age] >= 21";
    private const string BranchFormula = "[age] < 16";
    private const string EndingFormula = "[age] > 5";

    private readonly SurveysSiteFixture _fixture;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyDesignerRoundTripTests"/> class.
    /// </summary>
    /// <param name="fixture">The site.</param>
    public SurveyDesignerRoundTripTests(SurveysSiteFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task DesignerSaves_WithTheFieldsTheEditorsShowed_KeepEveryVisibilityModeAndFormula()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        // The survey gets new ids for its items when it is created.
        var (surveyId, created) = await CreateSurveyAsync(cancellationToken);
        var questionId = created.Pages[0].Questions.Single(item => item.Name == "color").Id;
        var firstPageId = created.Pages[0].Id;
        var secondPageId = created.Pages[1].Id;
        using var client = await _fixture.CreateClientAsync("admin");

        // Act: the question editor, the page editor and Save draft each post back the fields they showed.
        var question = await client.GetStringAsync($"Admin/surveys/{surveyId}/draft/questions/{questionId}", cancellationToken);
        var questionSaved = await client.PostAsync($"Admin/surveys/{surveyId}/draft/questions/{questionId}", new FormUrlEncodedContent(ReadForm(question, "survey-question-editor")), cancellationToken);

        var page = await client.GetStringAsync($"Admin/surveys/{surveyId}/draft/pages/{firstPageId}", cancellationToken);
        var pageSaved = await client.PostAsync($"Admin/surveys/{surveyId}/draft/pages/{firstPageId}", new FormUrlEncodedContent(ReadForm(page, "survey-page-editor")), cancellationToken);

        var secondPage = await client.GetStringAsync($"Admin/surveys/{surveyId}/draft/pages/{secondPageId}", cancellationToken);
        var secondPageSaved = await client.PostAsync($"Admin/surveys/{surveyId}/draft/pages/{secondPageId}", new FormUrlEncodedContent(ReadForm(secondPage, "survey-page-editor")), cancellationToken);

        var designer = await client.GetStringAsync($"Admin/surveys/{surveyId}/design", cancellationToken);
        var designSaved = await client.PostAsync($"Admin/surveys/{surveyId}/design", new FormUrlEncodedContent(ReadForm(designer, "survey-settings-form")), cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, questionSaved.StatusCode);
        Assert.Equal(HttpStatusCode.OK, pageSaved.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondPageSaved.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, designSaved.StatusCode);

        var draft = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<ISurveyManager>().FindByIdAsync(surveyId, cancellationToken)).Draft);
        var choices = draft.Pages[0].Questions.Single(item => item.Name == "color").Choices;

        var hiding = choices.Single(choice => choice.Value == "red").Visibility;
        Assert.Equal(VisibilityMode.HideWhen, hiding.Mode);
        Assert.Equal(ChoiceFormula, hiding.Formula);
        Assert.NotNull(hiding.Rule);

        var formulaOnly = choices.Single(choice => choice.Value == "green").Visibility;
        Assert.Equal(VisibilityMode.ShowWhen, formulaOnly.Mode);
        Assert.Equal(FormulaOnlyChoice, formulaOnly.Formula);

        Assert.Equal(VisibilityMode.Always, choices.Single(choice => choice.Value == "blue").Visibility.Mode);

        var branch = Assert.Single(draft.Pages[0].Branches);
        Assert.Equal(BranchFormula, branch.Formula);
        Assert.Equal(VisibilityMode.ShowWhen, draft.Pages[1].Visibility.Mode);
        Assert.Equal(PageFormula, draft.Pages[1].Visibility.Formula);

        var ending = draft.Endings.Single(item => item.Name == "young").Condition;
        Assert.Equal(VisibilityMode.HideWhen, ending.Mode);
        Assert.Equal(EndingFormula, ending.Formula);
    }

    private Task<(string SurveyId, SurveyDefinition Draft)> CreateSurveyAsync(CancellationToken cancellationToken)
        => _fixture.InTenantAsync(async services =>
        {
            var older = new ConditionRule { Conditions = [new Condition { Source = "age", Operator = ConditionOperator.GreaterThan, Values = ["65"] }] };
            var definition = new SurveyDefinition
            {
                Title = "Round trip",
                Pages =
                [
                    new SurveyPage
                    {
                        Id = "p1",
                        Name = "page_1",
                        Title = "Page 1",
                        Questions =
                        [
                            new SurveyQuestion { Id = "age", Name = "age", ControlType = SurveyControlNames.Number, Title = "Age" },
                            new SurveyQuestion
                            {
                                Id = "q1",
                                Name = "color",
                                ControlType = SurveyControlNames.SingleChoice,
                                Title = "Color",
                                Choices =
                                [
                                    new SurveyChoice { Id = "c1", Text = "Red", Value = "red", Visibility = new SurveyVisibility { Mode = VisibilityMode.HideWhen, Rule = older, Formula = ChoiceFormula } },
                                    new SurveyChoice { Id = "c2", Text = "Blue", Value = "blue" },
                                    new SurveyChoice { Id = "c3", Text = "Green", Value = "green", Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Formula = FormulaOnlyChoice } },
                                ],
                            },
                        ],
                        Branches = [new SurveyBranch { Id = "b1", Formula = BranchFormula, TargetKind = BranchTargetKind.Ending, TargetId = "e2" }],
                    },
                    new SurveyPage
                    {
                        Id = "p2",
                        Name = "page_2",
                        Title = "Page 2",
                        Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = older, Formula = PageFormula },
                        Questions = [new SurveyQuestion { Id = "q2", Name = "comment", ControlType = SurveyControlNames.ShortText, Title = "Comment" }],
                    },
                ],
                Endings =
                [
                    new SurveyEnding { Id = "e1", Name = "thanks", Title = "Thanks", Message = "Thank you!", IsDefault = true },
                    new SurveyEnding { Id = "e2", Name = "young", Title = "Young", Message = "Bye!", Condition = new SurveyVisibility { Mode = VisibilityMode.HideWhen, Formula = EndingFormula } },
                ],
            };

            var manager = services.GetRequiredService<ISurveyManager>();
            var survey = await manager.CreateSurveyAsync(new SurveyCreateRequest { Title = "Round trip " + Guid.NewGuid().ToString("N")[..6], Definition = definition }, cancellationToken);

            return (survey.ItemId, (await manager.FindByIdAsync(survey.ItemId, cancellationToken)).Draft);
        });

    /// <summary>
    /// Reads the fields a browser would post for a form: the form with the given id or class, without the row templates
    /// of its lists, with checked boxes only and the selected option of each drop-down.
    /// </summary>
    private static Dictionary<string, string> ReadForm(string html, string marker)
    {
        var start = html.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"The page has no form '{marker}'.");
        start = html.LastIndexOf("<form", start, StringComparison.Ordinal);
        var end = html.IndexOf("</form>", start, StringComparison.Ordinal);
        var form = TemplatePattern().Replace(html[start..end], string.Empty);
        var fields = new List<KeyValuePair<string, string>>();

        foreach (Match tag in FieldPattern().Matches(form))
        {
            var markup = tag.Value;
            var name = Attribute(markup, "name");

            if (name is null)
            {
                continue;
            }

            if (markup.StartsWith("<textarea", StringComparison.OrdinalIgnoreCase))
            {
                fields.Add(new(name, WebUtility.HtmlDecode(tag.Groups["text"].Value).TrimStart('\r', '\n')));

                continue;
            }

            if (markup.StartsWith("<select", StringComparison.OrdinalIgnoreCase))
            {
                var options = OptionPattern().Matches(tag.Groups["options"].Value);
                var selected = options.FirstOrDefault(option => SelectedPattern().IsMatch(option.Groups["attributes"].Value)) ?? options.FirstOrDefault();

                if (selected is not null)
                {
                    fields.Add(new(name, Attribute(selected.Value, "value") ?? WebUtility.HtmlDecode(selected.Groups["text"].Value.Trim())));
                }

                continue;
            }

            var type = Attribute(markup, "type") ?? "text";

            if (type is "submit" or "button" || ((type is "checkbox" or "radio") && !CheckedPattern().IsMatch(markup)))
            {
                continue;
            }

            fields.Add(new(name, Attribute(markup, "value") ?? (type is "checkbox" or "radio" ? "on" : string.Empty)));
        }

        // The first value of a name wins, as the model binder reads a checked box before its hidden "false".
        return fields.GroupBy(field => field.Key).ToDictionary(group => group.Key, group => group.First().Value);
    }

    private static string Attribute(string markup, string name)
    {
        var match = Regex.Match(markup, $"\\s{name}=\"(?<value>[^\"]*)\"", RegexOptions.IgnoreCase);

        return match.Success ? WebUtility.HtmlDecode(match.Groups["value"].Value) : null;
    }

    [GeneratedRegex("<template[\\s\\S]*?</template>", RegexOptions.IgnoreCase)]
    private static partial Regex TemplatePattern();

    [GeneratedRegex("<textarea\\b[^>]*>(?<text>[\\s\\S]*?)</textarea>|<select\\b[^>]*>(?<options>[\\s\\S]*?)</select>|<input\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex FieldPattern();

    [GeneratedRegex("<option(?<attributes>[^>]*)>(?<text>[^<]*)", RegexOptions.IgnoreCase)]
    private static partial Regex OptionPattern();

    [GeneratedRegex("\\sselected(=\"[^\"]*\")?(\\s|>|/|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SelectedPattern();

    [GeneratedRegex("\\schecked(=\"[^\"]*\")?(\\s|>|/|$)", RegexOptions.IgnoreCase)]
    private static partial Regex CheckedPattern();
}
