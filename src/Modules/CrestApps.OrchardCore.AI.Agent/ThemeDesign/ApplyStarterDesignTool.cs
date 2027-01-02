using System.Text.Json;
using CrestApps.OrchardCore.AI.Agent.SiteBuilding;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Makes the templates and the stylesheet of a profile from a starter design, in one step a person approves once.
/// </summary>
public sealed class ApplyStarterDesignTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "applyStarterDesign";

    private const string LeftOutArgument = "leftOut";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "design": {
          "type": "string",
          "description": "The name of the design, from listStarterDesigns."
        },
        "newProfile": {
          "type": "string",
          "description": "Adds a profile with this name for the design. Give it for a new site or another look. Leave it out to apply the design to the profile the user works on."
        },
        "values": {
          "type": "object",
          "description": "The colors, fonts, texts and links by the names listStarterDesigns gives, such as {\"accent\": \"#7a1f1f\", \"headingFont\": \"oldstyle\", \"heroText\": \"Roasted on Main Street\", \"heroLink\": \"~/menu\"}. They are plain text: no HTML, CSS or Liquid. Give the texts the user gave, and never invent a fact. The first call for a profile must have address, hours, phone and email: what the user gave, or an empty text for what the user didn't give. The design writes the labels, so give 214 Alder Street and not Address: 214 Alder Street. What you leave out later keeps its value. When the site has prices, priceSign is the currency sign the user wrote with them, such as $ or €; never guess it.",
          "additionalProperties": { "type": "string" }
        },
        "sections": {
          "type": "array",
          "description": "What the home page shows below its top, in this order. Leave it out to get a section for each list the site has.",
          "items": {
            "type": "object",
            "properties": {
              "contentType": { "type": "string", "description": "The type of the items, such as Drink, and not the page that lists them, such as DrinkMenu. listStarterDesigns names the types." },
              "heading": { "type": "string" },
              "text": { "type": "string", "description": "A sentence under the heading." },
              "show": { "type": "string", "enum": ["Newest", "ListOrder", "Upcoming"], "description": "Upcoming shows what has a date that is not over, the next one first." },
              "count": { "type": "integer", "minimum": 1, "maximum": 12 }
            },
            "additionalProperties": false,
            "required": ["contentType"]
          }
        },
        "leftOut": {
          "type": "array",
          "items": { "type": "string" },
          "description": "Leave it out first. The names of contact details that stay empty although the user wrote something that looks like them, such as [\"address\"] when it is the place of an event. A call that needs it says so."
        },
        "existingItems": {
          "type": "string",
          "enum": ["replace", "keep"],
          "description": "What happens to a template or stylesheet of the profile that has the same name and that the design didn't make. Leave it out first: the call then says which there are. What is replaced stays in its history. When you apply the same design again, replace also puts back what was changed by hand."
        },
        "siteTemplates": {
          "type": "string",
          "enum": ["replace", "keep"],
          "description": "What happens to the templates the site has of its own for one content type or menu, such as Content__LandingPage. Leave it out first: the call then says which there are, if any. Use replace when the user asked for a new site or a whole new design, and ask the user otherwise. keep: those pages keep what the templates show besides the content, such as the sections of a home page or a form, in the layout of the design. replace: those pages look as the design intends, and show only the content."
        }
      },
      "additionalProperties": false,
      "required": ["design"]
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Makes a finished design of the whole site in an appearance profile from a starter design, with the site's colors, fonts, texts and content: all templates and the stylesheet in one step, which the user approves once. The user previews it at once; visitors see nothing until the profile is published. Call it after the content exists, so the home page can show it. Call it again to change a color or a text; what someone changed by hand since stays. Use saveShapeTemplate only for what the design lacks.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var profiles = GetProfileManager(services);
        var (request, error) = await StarterDesignArguments.ReadAsync(arguments, profiles);

        if (request is null)
        {
            return error;
        }

        var manager = services.GetRequiredService<IThemeStarterDesignManager>();

        if (!AgentToolArguments.TryReadStrings(arguments, LeftOutArgument, out var leftOut))
        {
            return $"{LeftOutArgument} is a list of names, such as [\"address\"].";
        }

        var design = await manager.FindAsync(request.DesignName, cancellationToken);
        var details = design is null ? null : await StarterDesignDetails.ReadAsync(services, manager, design);
        var isSignOfUser = false;

        if (details is not null)
        {
            var known = request.ProfileId is null ? null : (await profiles.GetAsync(request.ProfileId, cancellationToken))?.StarterDesign?.Settings?.Values;

            // The person wrote this very price with this sign, so there is nothing to ask. Later calls leave it as it is: the
            // person may have wanted none.
            if (known is null && details.Sign is not null && string.IsNullOrWhiteSpace(FindValue(request, StarterDesignDetails.PriceSign)))
            {
                request.Settings.Values[StarterDesignDetails.PriceSign] = details.Sign;
                isSignOfUser = true;
            }

            if (details.FindPrivate(new Dictionary<string, string>(request.Settings.Values)) is [var (name, email), ..])
            {
                return $"Nothing was changed. {name} has {email}, which the user gave only for the messages of a form, and every visitor would see it. Call again with {name} without it: an empty text when it has nothing else, and tell the user that the address was left out. When visitors should have it, the user has to say so.";
            }

            if (await FindMissingAsync(details, manager, request, known, leftOut ?? []) is { } missing)
            {
                return missing;
            }
        }

        var (result, plan) = await manager.ApplyAsync(request, cancellationToken);

        if (!result.Succeeded)
        {
            var report = Report(result, null);

            return plan.SiteTemplates.Count > 0 && plan.KeepsSiteTemplates is null && report is string text
                ? $"{text} Use siteTemplates replace when the user asked for a new site or a whole new design. Otherwise tell the user what those templates show and ask, then call again with siteTemplates keep or replace."
                : report;
        }

        await profiles.SetPreviewAsync(result.Id, cancellationToken);

        var profile = await profiles.GetAsync(result.Id, cancellationToken);
        var empty = plan.Design.Parameters
            .Where(parameter => parameter.Type is not ThemeStarterDesignParameterType.Boolean && string.IsNullOrEmpty(plan.Settings.Values.GetValueOrDefault(parameter.Name)))
            .Select(parameter => parameter.Name)
            .ToArray();

        var review = await SiteWorkReview.ReadAsync(services, cancellationToken);
        List<string> problems = [.. details.FindProblems(plan.Settings.Values)];

        if (review.FindWrongSections(plan.Settings.Sections) is { } sectionProblem)
        {
            problems.Add(sectionProblem);
        }

        return Serialize(new
        {
            result = plan.Changes.Count == 0
                ? $"The profile '{profile.Name}' has the design '{plan.Design.DisplayName}' with these values already."
                : $"The profile '{profile.Name}' has the design '{plan.Design.DisplayName}', and the user sees it while browsing the site. Visitors see it once the profile is published.",
            changed = plan.Changes.Select(change => change.Name),
            toFix = problems.Count == 0 ? null : problems,
            notes = (string[])[
                .. isSignOfUser ? [$"{StarterDesignDetails.PriceSign} is {details.Sign}, as the user wrote the prices."] : Array.Empty<string>(),
                .. details.DescribeUnclear(plan.Settings.Values),
                .. result.Warnings,
            ],
            changedByHand = plan.InTheWay.Count == 0 || request.ReplaceExisting is not null ? null : "To put what was changed by hand back as the design makes it, call again with existingItems replace.",
            plan.Settings.Sections,
            emptyValues = empty.Length == 0 ? null : empty,
            next = "Put right what toFix names. Then call checkSitePages. To change a value, call applyStarterDesign again with only that value. To change more, read a template of the profile with getShapeTemplate and save all of it with your change. Never save the stylesheet site-design: CSS of your own goes in site-design-more.",
            reviewUrl = GetReviewUrl(services, result.Id),
        });
    }

    private static string FindValue(ThemeStarterDesignRequest request, string name)
        => request.Settings.Values.FirstOrDefault(value => string.Equals(value.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    // A design without the address or the hours looks finished, and a model that was told them and left them out doesn't notice.
    // What the person wrote is compared too: an agent says that nobody gave an address when the job it got has none.
    private static async Task<string> FindMissingAsync(StarterDesignDetails details, IThemeStarterDesignManager manager, ThemeStarterDesignRequest request, IReadOnlyDictionary<string, string> known, IReadOnlyCollection<string> leftOut)
    {
        var given = new Dictionary<string, string>(request.Settings.Values, StringComparer.OrdinalIgnoreCase);
        var unanswered = new List<string>();
        var written = new List<string>();

        foreach (var name in details.Contact)
        {
            var isGiven = given.TryGetValue(name, out var value);

            // What the profile has is only taken out on purpose, and what it lacks already is said after the change.
            if (!string.IsNullOrWhiteSpace(value) || (known is not null && (!isGiven || !string.IsNullOrWhiteSpace(known.GetValueOrDefault(name)))))
            {
                continue;
            }

            if (details.FindWritten(name) is { } sentence && !leftOut.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                written.Add($"{name} (\"{sentence}\")");
            }
            else if (!isGiven)
            {
                unanswered.Add(name);
            }
        }

        if (known is null && details.HasPrices && !given.ContainsKey(StarterDesignDetails.PriceSign))
        {
            unanswered.Add(StarterDesignDetails.PriceSign);
        }

        if (unanswered.Count == 0 && written.Count == 0)
        {
            return null;
        }

        var message = "Nothing was changed.";

        if (written.Count > 0)
        {
            message += $" The user wrote these, and values has them empty or not at all: {string.Join(", ", written)}. Give each as the user did. Name one in {LeftOutArgument} only when the user wants it left out, or when the sentence is about something else, such as the place of an event.";
        }

        if (unanswered.Count > 0)
        {
            message += $" values doesn't say {string.Join(", ", unanswered)}. Look for each in what you were told and give it as the user did. Give an empty text only for what the user didn't give.";
        }

        if (unanswered.Contains(StarterDesignDetails.PriceSign))
        {
            message += $" {StarterDesignDetails.PriceSign} is the currency sign the user wrote with the prices, which the site has as numbers only. Never guess it.";
        }

        var errors = (await manager.PlanAsync(request)).Errors;

        return $"{message} {string.Join(" ", errors)}".TrimEnd();
    }
}
