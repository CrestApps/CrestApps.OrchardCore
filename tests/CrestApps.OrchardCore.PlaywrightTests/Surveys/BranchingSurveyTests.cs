using System.Text.Json;
using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Surveys;

/// <summary>
/// A market-research survey with a screen-out and questions that depend on earlier pages: what the respondent sees, and
/// what the author and the analyst see of it afterwards.
/// </summary>
public sealed class BranchingSurveyTests
{
    private const string Title = "Neighborhood coffee study";

    private readonly SiteFixture _site;

    public BranchingSurveyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Respondent_KeepsRefusedAnswers_AndSeesOnlyTheQuestionsTheRulesShow(string viewportName)
    {
        // Arrange
        var survey = await PublishAsync();

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        var form = page.Page.Locator("form[data-survey-form]");

        await StartAsync(page, survey.Token);
        await form.GetByLabel("No", new() { Exact = true }).CheckAsync();
        await NextAsync(page);

        // Act: Other is ticked without saying what, so the page is refused.
        await form.GetByLabel("Riverton", new() { Exact = true }).CheckAsync();
        await form.GetByLabel("Corner Roasters", new() { Exact = true }).CheckAsync();
        await form.GetByLabel("Daily Grind", new() { Exact = true }).CheckAsync();
        await form.GetByLabel("Other", new() { Exact = true }).CheckAsync();
        await NextAsync(page);
        await page.ScreenshotAsync("survey-refused-page");

        // Assert: the message shows and the picks are still there.
        await Assertions.Expect(form.GetByText("Describe your other answer.")).ToBeVisibleAsync();
        await Assertions.Expect(form.GetByLabel("Corner Roasters", new() { Exact = true })).ToBeCheckedAsync();
        await Assertions.Expect(form.GetByLabel("Daily Grind", new() { Exact = true })).ToBeCheckedAsync();
        await Assertions.Expect(form.GetByLabel("Other", new() { Exact = true })).ToBeCheckedAsync();
        await NoFindingsAsync("survey-refused-page", page);

        // Act: the next page has a question that depends on the market and on the question above it.
        await form.Locator("input[name$='.other']").FillAsync("The bakery on Main Street");
        await NextAsync(page);
        await page.ScreenshotAsync("survey-dependent-question");

        // Assert: it stays hidden until the question above it is answered with No.
        var reasons = form.Locator("[data-survey-text]", new() { HasText = "Why have you not tried Blue Door Cafe?" });

        await Assertions.Expect(form.Locator("[data-survey-text]", new() { HasText = "Have you ever tried Blue Door Cafe?" })).ToBeVisibleAsync();
        await Assertions.Expect(reasons).ToBeHiddenAsync();
        await NoFindingsAsync("survey-dependent-question", page);

        await form.GetByLabel("No", new() { Exact = true }).CheckAsync();
        await Assertions.Expect(reasons).ToBeVisibleAsync();

        await form.GetByLabel("Yes", new() { Exact = true }).CheckAsync();
        await Assertions.Expect(reasons).ToBeHiddenAsync();
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Respondent_WithNothingCarriedForward_IsAskedWhy_AndFinishes(string viewportName)
    {
        // Arrange: a question whose choices come from the page before has none when nothing was picked there.
        var survey = await PublishAsync(CarriedDefinition());

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        var form = page.Page.Locator("form[data-survey-form]");

        await StartAsync(page, survey.Token);

        // Act: pick nothing.
        await NextAsync(page);
        await page.ScreenshotAsync("survey-nothing-carried-forward");

        // Assert: the question without choices is hidden, and the one that asks for the reason shows.
        await Assertions.Expect(form.Locator("[data-survey-text]", new() { HasText = "Which did you like?" })).ToBeHiddenAsync();
        await Assertions.Expect(form.Locator("[data-survey-text]", new() { HasText = "Why did you pick none?" })).ToBeVisibleAsync();
        await NoFindingsAsync("survey-nothing-carried-forward", page);

        // Act: answering Yes shows a question that depends on it, but not the one that still has no choices.
        await form.GetByLabel("Yes", new() { Exact = true }).CheckAsync();
        await Assertions.Expect(form.Locator("[data-survey-text]", new() { HasText = "When will you go?" })).ToBeVisibleAsync();
        await Assertions.Expect(form.Locator("[data-survey-text]", new() { HasText = "Where will you go back to?" })).ToBeHiddenAsync();
        await Assertions.Expect(form.Locator("[data-survey-text]", new() { HasText = "Why did you pick none?" })).ToBeVisibleAsync();

        await form.GetByRole(AriaRole.Textbox, new() { Name = "Why did you pick none?" }).FillAsync("I make my own coffee.");
        await NextAsync(page);

        // Assert
        await page.Page.WaitForURLAsync(url => url.EndsWith("/done", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Staff_ReadAnUnscoredSurvey_WithoutMarks_AndCountScreenOutsApart(string viewportName)
    {
        // Arrange: three respondents finish and one is screened out.
        var survey = await PublishAsync();

        for (var index = 0; index < 3; index++)
        {
            await CompleteAsync(survey.Token);
        }

        await ScreenOutAsync(survey.Token);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act and assert: a completed response has no right or wrong answers.
        await page.GotoAsync($"Admin/surveys/responses/{await ResponseIdAsync(survey.Id, SurveyResponseStatus.Completed)}");
        await page.ScreenshotAsync("survey-response");
        await Assertions.Expect(page.Page.GetByText("Incorrect", new() { Exact = true })).ToHaveCountAsync(0);
        await NoFindingsAsync("survey-response", page);

        // The screened-out response says so in words.
        await page.GotoAsync($"Admin/surveys/responses/{await ResponseIdAsync(survey.Id, SurveyResponseStatus.ScreenedOut)}");
        await page.ScreenshotAsync("survey-response-screened-out");
        await Assertions.Expect(page.Page.GetByText("Screened out", new() { Exact = true })).ToBeVisibleAsync();
        await NoFindingsAsync("survey-response-screened-out", page);

        // The list of responses keeps each number on one line, also beside a docked panel (the AI assistant).
        await page.GotoAsync($"Admin/surveys/{survey.Id}/responses");

        if (!page.Viewport.IsMobile)
        {
            await page.Page.EvaluateAsync("document.body.style.paddingRight = '420px'");
        }

        await page.ScreenshotAsync("survey-responses");

        var heights = await page.Page.Locator(".list-item-search-text a[href*='/surveys/responses/']").EvaluateAllAsync<double[]>("numbers => numbers.map(number => number.getBoundingClientRect().height)");

        Assert.NotEmpty(heights);
        Assert.All(heights, height => Assert.True(height < 40, $"A response number is {height} pixels high, so it wraps."));
        await NoFindingsAsync("survey-responses", page);

        // The results count the screen-out on its own and leave it out of the completion rate.
        await page.GotoAsync($"Admin/Reports/view/survey-results?ReportFilter.SurveyId={survey.Id}");
        await page.ScreenshotAsync("survey-results");
        await Assertions.Expect(page.Page.GetByText("Screened out", new() { Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("100.0%", new() { Exact = true }).First).ToBeVisibleAsync();
        await NoFindingsAsync("survey-results", page);

        // The logic overview says how the screen-out ending is reached.
        await page.GotoAsync($"Admin/surveys/{survey.Id}/logic");
        await page.ScreenshotAsync("survey-logic");
        await Assertions.Expect(page.Page.GetByText("ends the survey when always")).ToHaveCountAsync(0);
        await NoFindingsAsync("survey-logic", page);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Author_ReadsTheOutlineBesideAPanel_AndNamesANewSurveyOnce(string viewportName)
    {
        // Arrange
        var survey = await PublishAsync();

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act: a panel docked beside the page (the AI assistant) takes a third of a wide screen.
        await page.GotoAsync($"Admin/surveys/{survey.Id}/design");

        if (!page.Viewport.IsMobile)
        {
            await page.Page.EvaluateAsync("document.body.style.paddingRight = '420px'");
        }

        await page.ScreenshotAsync("survey-designer-outline");

        // Assert: every question's title is still readable.
        var widths = await page.Page.Locator("[data-survey-edit-question]").EvaluateAllAsync<double[]>("titles => titles.map(title => title.getBoundingClientRect().width)");

        Assert.NotEmpty(widths);
        Assert.All(widths, width => Assert.True(width >= 90, $"A question title is only {width} pixels wide."));
        await NoFindingsAsync("survey-designer-outline", page);

        // Act: the title given to a new survey is the title respondents read.
        await page.GotoAsync("Admin/surveys/create");
        await page.Page.Locator("input[name='Title']").FillAsync("Guest feedback " + viewportName);
        await page.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await page.Page.WaitForURLAsync(url => url.Contains("/design", StringComparison.Ordinal));
        await page.ScreenshotAsync("survey-new-title");

        // Assert
        await Assertions.Expect(page.Page.Locator("input[name$='DefinitionTitle']")).ToHaveValueAsync("Guest feedback " + viewportName);
        await NoFindingsAsync("survey-new-title", page);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Assistant_BuildsAPage_WithTheToolsOfTheDesigner(string viewportName)
    {
        // Arrange: a page model that keeps the tools, as a browser's assistant or the site's chat does.
        var survey = await PublishAsync();

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        await page.Page.AddInitScriptAsync("""
            window.pageTools = {};
            Object.defineProperty(document, 'modelContext', { value: { registerTool: async tool => { window.pageTools[tool.name] = tool; } } });
            """);
        await page.GotoAsync($"Admin/surveys/{survey.Id}/design");

        // Act: open the first page and give it a second branch with two conditions.
        var outline = await CallAsync(page, "surveys_read_outline");
        var first = outline.GetProperty("pages")[0];

        await CallAsync(page, "surveys_open_item", new { id = first.GetProperty("id").GetString() });
        await CallAsync(page, "surveys_press_button", new { button = "Add branch" });
        await CallAsync(page, "surveys_press_button", new { button = "Branch 2: Add condition" });

        var opened = await CallAsync(page, "surveys_press_button", new { button = "Branch 2: Add condition" });

        // Assert: every button and field of the two branches has a name of its own.
        var buttons = opened.GetProperty("buttons").EnumerateArray().Select(button => button.GetString()).ToArray();

        Assert.Contains("Branch 1: Remove", buttons);
        Assert.Contains("Branch 2: Condition 2: Remove", buttons);
        Assert.Equal(buttons.Length, buttons.Distinct().Count());
        await Assertions.Expect(page.Page.GetByLabel("Branch 2: Condition 1: Question", new() { Exact = true })).ToHaveCountAsync(1);
        await Assertions.Expect(page.Page.GetByLabel("Branch 2: Go to", new() { Exact = true })).ToHaveCountAsync(1);

        // A question with choices offers no comparison of texts or numbers, which its answers never match.
        await page.Page.GetByLabel("Branch 2: Condition 1: Question", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Index = 1 });

        var comparisons = await page.Page.GetByLabel("Branch 2: Condition 1: Comparison", new() { Exact = true }).Locator("option").EvaluateAllAsync<string[]>("options => options.map(option => option.value)");

        Assert.Contains("Is", comparisons);
        Assert.DoesNotContain("Contains", comparisons);
        await page.ScreenshotAsync("survey-designer-branches");
        await NoFindingsAsync("survey-designer-branches", page);

        // Act: another item opens only once this one is saved, so nothing is lost.
        await Assert.ThrowsAsync<PlaywrightException>(() => CallAsync(page, "surveys_add_page"));
        await CallAsync(page, "surveys_press_button", new { button = "Branch 2: Remove" });
        Assert.True((await CallAsync(page, "surveys_save_item")).GetProperty("saved").GetBoolean());

        var added = (await CallAsync(page, "surveys_add_page")).GetProperty("open").GetProperty("id").GetString();

        await CallAsync(page, "surveys_add_question", new { pageId = added, questionType = "Single choice" });
        await page.Page.Locator("#survey-editor-panel input[name$='.Title'], #survey-editor-panel textarea[name$='.Title']").First.FillAsync("Would you visit again?");

        var saved = await CallAsync(page, "surveys_save_item");

        // Assert
        Assert.True(saved.GetProperty("saved").GetBoolean(), saved.ToString());
        outline = await CallAsync(page, "surveys_read_outline");
        Assert.Contains("Would you visit again?", outline.GetProperty("pages").EnumerateArray().Last().GetProperty("questions")[0].GetProperty("title").GetString(), StringComparison.Ordinal);
    }

    private static Task<JsonElement> CallAsync(SitePage page, string tool, object input = null)
        => page.Page.EvaluateAsync<JsonElement>("async ({ tool, input }) => await window.pageTools[tool].execute(input)", new { tool, input = input ?? new { } });

    private static async Task NoFindingsAsync(string name, SitePage page)
        => PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());

    private static async Task StartAsync(SitePage page, string token)
    {
        await page.GotoAsync($"s/{token}");

        if (await page.Page.Locator("form[data-survey-form]").CountAsync() == 0)
        {
            await page.Page.Locator("form[action$='/start'] button[type='submit']").ClickAsync();
        }

        await page.Page.Locator("form[data-survey-form]").WaitForAsync();
    }

    private static async Task NextAsync(SitePage page)
    {
        // A refused page comes back at the same address, so the mark tells the page that answers from the one that asked.
        await page.Page.EvaluateAsync("window.answeredPage = true");
        await page.Page.Locator("form[data-survey-form] button[value='next'], form[data-survey-form] button[value='finish']").First.ClickAsync();
        await page.Page.WaitForFunctionAsync("window.answeredPage === undefined && document.readyState === 'complete'");
    }

    private async Task CompleteAsync(string token)
    {
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);
        var form = page.Page.Locator("form[data-survey-form]");

        await StartAsync(page, token);
        await form.GetByLabel("No", new() { Exact = true }).CheckAsync();
        await NextAsync(page);
        await form.GetByLabel("Riverton", new() { Exact = true }).CheckAsync();
        await form.GetByLabel("Corner Roasters", new() { Exact = true }).CheckAsync();
        await NextAsync(page);
        await form.GetByLabel("Yes", new() { Exact = true }).CheckAsync();
        await NextAsync(page);
        await page.Page.WaitForURLAsync(url => url.EndsWith("/done", StringComparison.Ordinal));
    }

    private async Task ScreenOutAsync(string token)
    {
        await using var page = await _site.OpenAsync(Viewport.Desktop, signedIn: false);

        await StartAsync(page, token);
        await page.Page.Locator("form[data-survey-form]").GetByLabel("Yes", new() { Exact = true }).CheckAsync();
        await NextAsync(page);
        await page.Page.WaitForURLAsync(url => url.EndsWith("/done", StringComparison.Ordinal));
    }

    private Task<string> ResponseIdAsync(string surveyId, SurveyResponseStatus status)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var (_, items) = await services.GetRequiredService<ISurveyResponseQueries>().ListAsync(new SurveyResponseQuery { SurveyIds = [surveyId], Take = 10 });

            return items.First(response => response.Status == status).ItemId;
        });

    private async Task<(string Id, string Token)> PublishAsync(SurveyDefinition definition = null)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test publishes its survey on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, SurveysConstants.Features.Surveys, "CrestApps.OrchardCore.Reports");

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<ISurveyManager>();
            var survey = await manager.CreateSurveyAsync(new SurveyCreateRequest { Title = Title, Definition = definition ?? Definition() });
            var published = await services.GetRequiredService<ISurveyPublisher>().PublishAsync(survey.ItemId, "First version", "admin");

            Assert.True(published.Succeeded, string.Join(", ", published.Messages.Where(message => message.IsError).Select(message => message.Message)));

            var collector = await services.GetRequiredService<SurveyCollectorStore>().FindDefaultAsync(survey.ItemId);

            return (survey.ItemId, collector.Token);
        });
    }

    private static SurveyDefinition Definition()
        => new()
        {
            Title = Title,
            Pages =
            [
                new SurveyPage
                {
                    Id = "p1",
                    Name = "screening",
                    Title = "Screening",
                    Questions = [Choice("trade", "Does anyone in your household work for a coffee shop or a market research company?", required: true, "Yes", "No")],
                    Branches = [new SurveyBranch { Id = "b1", TargetKind = BranchTargetKind.Ending, TargetId = "screened", Rule = Is("trade", "tradeyes") }],
                },
                new SurveyPage
                {
                    Id = "p2",
                    Name = "visits",
                    Title = "Your visits",
                    Questions =
                    [
                        Choice("market", "Which part of town do you live in?", required: true, "Riverton", "Lakeside"),
                        Cafes(),
                    ],
                },
                new SurveyPage
                {
                    Id = "p3",
                    Name = "bluedoor",
                    Title = "Blue Door Cafe",
                    Questions =
                    [
                        Choice("tried", "Have you ever tried Blue Door Cafe?", required: true, "Yes", "No"),
                        Reasons(),
                        Favorite(),
                    ],
                },
            ],
            Endings =
            [
                new SurveyEnding { Id = "thanks", Name = "thanks", Title = "Thank you", Message = "Thank you for your answers.", IsDefault = true },
                new SurveyEnding { Id = "screened", Name = "screened", Title = "Thank you for your time", Message = "This study needs other households.", Outcome = EndingOutcome.ScreenedOut },
            ],
        };

    private static SurveyDefinition CarriedDefinition()
    {
        var visited = Choice("visited", "Which have you visited?", required: false, "Corner Roasters", "Daily Grind");
        visited.ControlType = SurveyControlNames.MultipleChoice;

        var liked = Choice("liked", "Which did you like?", required: true);
        liked.ChoicesFrom = "visited";
        liked.ChoicesFromMode = ChoicesFromMode.Selected;

        var back = Choice("back", "Where will you go back to?", required: true);
        back.ChoicesFrom = "visited";
        back.ChoicesFromMode = ChoicesFromMode.Selected;
        back.Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = Is("plans", "plansyes") };

        var none = new ConditionRule { Conditions = [new Condition { Source = "liked", Operator = ConditionOperator.IsEmpty }] };

        return new SurveyDefinition
        {
            Title = Title,
            Pages =
            [
                new SurveyPage { Id = "p1", Name = "visits", Title = "Your visits", Questions = [visited] },
                new SurveyPage
                {
                    Id = "p2",
                    Name = "favorites",
                    Title = "Your favorites",
                    Questions =
                    [
                        liked,
                        Text("why", "Why did you pick none?", required: true, new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = none }),
                        Choice("plans", "Will you visit a coffee shop this month?", required: false, "Yes", "No"),
                        Text("when", "When will you go?", required: false, new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = Is("plans", "plansyes") }),
                        back,
                    ],
                },
            ],
            Endings = [new SurveyEnding { Id = "thanks", Name = "thanks", Title = "Thank you", Message = "Thank you for your answers.", IsDefault = true }],
        };
    }

    private static SurveyQuestion Text(string id, string title, bool required, SurveyVisibility visibility)
        => new() { Id = id, Name = id, ControlType = SurveyControlNames.ShortText, Title = title, Required = required, Visibility = visibility };

    private static SurveyQuestion Cafes()
    {
        var question = Choice("cafes", "Which of these have you visited in the past month?", required: true, "Corner Roasters", "Daily Grind", "Steam and Bean", "Other");

        question.ControlType = SurveyControlNames.MultipleChoice;
        question.Choices[^1].IsOther = true;

        return question;
    }

    // The rule reads an earlier page and this one, so only the server can decide it.
    private static SurveyQuestion Reasons()
    {
        var question = Choice("reasons", "Why have you not tried Blue Door Cafe?", required: false, "Too far from home", "Never heard of it");
        var rule = Is("market", "marketriverton");

        rule.Conditions.AddRange(Is("tried", "triedno").Conditions);
        question.ControlType = SurveyControlNames.MultipleChoice;
        question.Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rule };

        return question;
    }

    // The rule reads this page only, so the page decides it itself, as soon as it loads.
    private static SurveyQuestion Favorite()
    {
        var question = Choice("favorite", "What did you like best there?", required: false, "The coffee", "The pastries");

        question.Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = Is("tried", "triedyes") };

        return question;
    }

    private static ConditionRule Is(string questionId, string choiceId)
        => new() { Conditions = [new Condition { Source = questionId, Operator = ConditionOperator.Is, Values = [choiceId] }] };

    private static SurveyQuestion Choice(string id, string title, bool required, params string[] choices)
        => new()
        {
            Id = id,
            Name = id,
            ControlType = SurveyControlNames.SingleChoice,
            Title = title,
            Required = required,
            Choices = [.. choices.Select(text => new SurveyChoice { Id = id + string.Concat(text.Where(char.IsLetter)).ToLowerInvariant(), Text = text })],
        };
}
