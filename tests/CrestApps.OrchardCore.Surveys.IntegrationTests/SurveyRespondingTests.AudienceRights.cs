using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Audiences;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.IntegrationTests;

/// <summary>
/// A survey's staff may list and invite the members of its audiences (the participation report and the Invite page), so
/// only a person who may read every member list (Manage user audiences) can add an audience to a survey. Otherwise an
/// author could add any audience, such as every administrator, and read its members through their own survey.
/// </summary>
public sealed partial class SurveyRespondingTests
{
    [Fact]
    public async Task AnAuthorWithoutManageUserAudiences_CannotAddAnAudience_ButKeepsOneAlreadyThere()
    {
        // Arrange: an audience of every administrator, and an editor who manages their own survey.
        var audience = "aud-admins-" + Guid.NewGuid().ToString("n")[..6];
        var (surveyId, _) = await OwnSurveyWithInvitationsAsync("aud-editor", "AudEditor");

        await _fixture.InTenantAsync(async services =>
        {
            var errors = await services.GetRequiredService<IUserAudienceService>().SaveDefinitionAsync(new UserAudienceDefinition
            {
                Name = audience,
                DisplayName = "Audience rights administrators",
                Rules = [new UserAudienceRule { Source = RoleUserAudienceRuleSource.SourceName, Values = ["Administrator"] }],
            });

            Assert.Empty(errors);
        });

        var cancellationToken = TestContext.Current.CancellationToken;
        var path = $"Admin/surveys/{surveyId}/access";
        using var editor = await _fixture.CreateClientAsync("aud-editor");
        using var admin = await _fixture.CreateClientAsync("admin");

        // Act: the editor posts the audience anyway; then an administrator adds it; then the editor saves the page as is.
        var editorPage = await editor.GetStringAsync(path, cancellationToken);
        var refused = await editor.PostAsync(path, new FormUrlEncodedContent(WithAudience(AccessForm(editorPage), audience)), cancellationToken);
        var refusedPage = await refused.Content.ReadAsStringAsync(cancellationToken);
        var afterRefusal = await AudiencesOfAsync(surveyId);

        var adminPage = await admin.GetStringAsync(path, cancellationToken);
        var added = await admin.PostAsync(path, new FormUrlEncodedContent(WithAudience(AccessForm(adminPage), audience)), cancellationToken);
        var afterAdmin = await AudiencesOfAsync(surveyId);

        var editorPageAgain = await editor.GetStringAsync(path, cancellationToken);
        var kept = await editor.PostAsync(path, new FormUrlEncodedContent(AccessForm(editorPageAgain)), cancellationToken);
        var afterKeep = await AudiencesOfAsync(surveyId);

        // Assert
        Assert.DoesNotContain($"value=\"{audience}\"", editorPage, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Contains("Only a person who may manage user audiences can add an audience to a survey.", refusedPage, StringComparison.Ordinal);
        Assert.Empty(afterRefusal);

        Assert.Contains($"value=\"{audience}\"", adminPage, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        Assert.Equal(new[] { audience }, afterAdmin);

        Assert.Contains($"value=\"{audience}\"", editorPageAgain, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, kept.StatusCode);
        Assert.Equal(new[] { audience }, afterKeep);
    }

    private Task<List<string>> AudiencesOfAsync(string surveyId)
        => _fixture.InTenantAsync(async services =>
            (await services.GetRequiredService<SurveyStore>().FindByIdAsync(surveyId)).Access?.AudienceIds ?? []);

    // The audience mode set to chosen audiences, and the audience checked, next to the fields the page already posts.
    private static List<KeyValuePair<string, string>> WithAudience(List<KeyValuePair<string, string>> form, string audience)
    {
        var mode = form.First(field => field.Key.EndsWith("Audience", StringComparison.Ordinal)).Key;

        form.RemoveAll(field => field.Key == mode);
        form.Add(new(mode, nameof(Models.SurveyAudienceMode.Audiences)));
        form.Add(new(mode + "Ids", audience));

        return form;
    }

    // The fields a browser posts from the access form: text and hidden inputs, checked boxes, chosen options, text areas.
    private static List<KeyValuePair<string, string>> AccessForm(string page)
    {
        var form = Regex.Match(page, "<form[^>]*action=\"[^\"]*/access\"[^>]*>(.*?)</form>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        Assert.True(form.Success, "The page has the access form.");
        var html = form.Groups[1].Value;
        var fields = new List<KeyValuePair<string, string>>();

        foreach (Match input in Regex.Matches(html, "<input\\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var attributes = Attributes(input.Value);

            if (!attributes.TryGetValue("name", out var name)
                || (attributes.GetValueOrDefault("type") is "checkbox" or "radio" && !attributes.ContainsKey("checked"))
                || attributes.GetValueOrDefault("type") is "submit" or "button" or "file")
            {
                continue;
            }

            fields.Add(new(name, attributes.GetValueOrDefault("value") ?? (attributes.GetValueOrDefault("type") is "checkbox" ? "on" : string.Empty)));
        }

        foreach (Match select in Regex.Matches(html, "<select\\b([^>]*)>(.*?)</select>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            if (!Attributes(select.Groups[1].Value).TryGetValue("name", out var name))
            {
                continue;
            }

            var options = Regex.Matches(select.Groups[2].Value, "<option\\b[^>]*>", RegexOptions.IgnoreCase).Select(option => Attributes(option.Value)).ToList();
            var chosen = options.Where(option => option.ContainsKey("selected")).ToList();

            foreach (var option in chosen.Count > 0 ? chosen : options.Take(1))
            {
                fields.Add(new(name, option.GetValueOrDefault("value") ?? string.Empty));
            }
        }

        foreach (Match area in Regex.Matches(html, "<textarea\\b([^>]*)>(.*?)</textarea>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            if (Attributes(area.Groups[1].Value).TryGetValue("name", out var name))
            {
                fields.Add(new(name, WebUtility.HtmlDecode(area.Groups[2].Value).TrimStart('\r', '\n')));
            }
        }

        return fields;
    }

    private static Dictionary<string, string> Attributes(string tag)
    {
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match attribute in Regex.Matches(tag, "([\\w:-]+)(?:=\"([^\"]*)\")?"))
        {
            attributes.TryAdd(attribute.Groups[1].Value, attribute.Groups[2].Success ? WebUtility.HtmlDecode(attribute.Groups[2].Value) : string.Empty);
        }

        return attributes;
    }
}
