using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Schemas;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.IntegrationTests;

/// <summary>
/// An assistant writes a large survey in one chat turn: a first draft and then more pages, all in the scope of that turn.
/// </summary>
[Collection(SurveysSiteCollection.Name)]
public sealed class SurveyDraftInPartsTests
{
    private readonly SurveysSiteFixture _fixture;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyDraftInPartsTests"/> class.
    /// </summary>
    /// <param name="fixture">The site.</param>
    public SurveyDraftInPartsTests(SurveysSiteFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task DraftAsync_ThenAddPagesTwice_InOneScope_SavesEveryPart()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var title = "Neighborhood coffee study " + Guid.NewGuid().ToString("N")[..6];
        var errors = new List<string>();

        // Act: as one chat turn does it, every call finds the survey again and shares the turn's session.
        var surveyId = await _fixture.InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<ISurveyManager>();
            var assistant = new SurveyDraftAssistant(
                new PartCompleter(),
                ActivatorUtilities.CreateInstance<SurveyDefinitionSchemaBuilder>(services),
                services.GetRequiredService<ISurveyControlRegistry>(),
                manager,
                services.GetRequiredService<ISurveyDefinitionValidator>());

            var draft = await assistant.DraftAsync(title, "The screening page.", null, cancellationToken);
            errors.Add(draft.Error);

            for (var part = 0; part < 2; part++)
            {
                var survey = await manager.FindByIdAsync(draft.Survey.ItemId, cancellationToken);
                errors.Add((await assistant.AddPagesAsync(survey, "The next page.", cancellationToken)).Error);
            }

            return draft.Survey.ItemId;
        });

        // Assert
        Assert.All(errors, Assert.Null);

        var saved = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<ISurveyManager>().FindByIdAsync(surveyId, cancellationToken)).Draft);
        Assert.Equal(["Part 1", "Part 2", "Part 3"], saved.Pages.Select(page => page.Title));
        Assert.Equal(title, saved.Title);
    }

    private sealed class PartCompleter : ISurveysAICompleter
    {
        private int _part;

        public Task<bool> IsAvailableAsync()
            => Task.FromResult(true);

        public Task<string> CompleteAsync(string templateId, IDictionary<string, object> arguments, string input, CancellationToken cancellationToken)
        {
            _part++;

            return Task.FromResult($$"""
                {"Title": "Coffee", "Pages": [{"Id": "p{{_part}}", "Name": "part_{{_part}}", "Title": "Part {{_part}}",
                  "Questions": [{"Id": "q{{_part}}", "Name": "q_part_{{_part}}", "ControlType": "ShortText", "Title": "Question {{_part}}"}]}],
                 "Endings": [{"Id": "e{{_part}}", "Name": "thanks", "Title": "Thank you", "Outcome": "Completed", "IsDefault": true}]}
                """);
        }
    }
}
