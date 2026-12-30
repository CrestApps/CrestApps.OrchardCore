using System.Text.Encodings.Web;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.AI.Agent.Forms;

/// <summary>
/// Writes the workflow behind a form, in the shape a recipe uses: it checks the required fields, keeps the message as a
/// content item, sends it by e-mail when asked, and takes the visitor back to the page, or to a page of thanks.
/// </summary>
internal static class FormWorkflowBuilder
{
    /// <summary>
    /// The alias of the activity the form posts to.
    /// </summary>
    public const string StartAlias = "start";

    private const string SorryMessage = "Your message could not be sent. Please try again later.";

    /// <summary>
    /// Builds the workflow.
    /// </summary>
    /// <param name="workflowTypeId">The ID of the workflow.</param>
    /// <param name="name">The name of the form.</param>
    /// <param name="fields">The fields of the form.</param>
    /// <param name="submissionType">The content type of the messages, or <see langword="null"/> to keep none.</param>
    /// <param name="email">The address the messages are sent to, or <see langword="null"/>.</param>
    /// <param name="thankYouMessage">The message shown on the page.</param>
    /// <param name="thankYouPath">The path of the page of thanks, or <see langword="null"/> to go back to the form.</param>
    /// <returns>The workflow type.</returns>
    public static JsonObject Build(
        string workflowTypeId,
        string name,
        IReadOnlyList<FormFieldDefinition> fields,
        string submissionType,
        string email,
        string thankYouMessage,
        string thankYouPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(workflowTypeId);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(fields);

        var activities = new JsonArray();
        var transitions = new JsonArray();

        Add(StartAlias, "HttpRequestEvent", new JsonObject
        {
            ["HttpMethod"] = "POST",
            ["ValidateAntiforgeryToken"] = true,

            // The import writes the address of the event, which never expires, when it finds this property.
            ["TokenLifeSpan"] = 0,
        });

        var last = (Alias: StartAlias, Outcome: "Done");

        foreach (var field in fields.Where(field => field.Required))
        {
            Append($"check{field.Name}", "ValidateFormFieldTask", new JsonObject
            {
                ["FieldName"] = field.Name,
                ["ErrorMessage"] = $"Please fill in '{field.Label}'.",
            });
        }

        Append("validate", "ValidateFormTask", [], "Valid");

        // What visitors typed is given back with the messages, so they only fix what is wrong.
        Add("keep", "BindModelStateTask", []);
        Add("back", "HttpRedirectToFormLocationTask", new JsonObject { ["FormLocationKey"] = string.Empty });
        Connect("validate", "Invalid", "keep");
        Connect("keep", "Done", "back");

        if (submissionType is not null || email is not null)
        {
            Add("sorry", "AddModelValidationErrorTask", new JsonObject { ["Key"] = string.Empty, ["ErrorMessage"] = SorryMessage });
            Connect("sorry", "Done", "keep");
        }

        if (submissionType is not null)
        {
            Append("store", "CreateContentTask", new JsonObject
            {
                ["ContentType"] = submissionType,

                // A draft, because a published item can be read by anyone who may view content.
                ["Publish"] = false,
                ["ContentProperties"] = Expression(GetContentProperties(name, fields, submissionType)),
            });
            Connect("store", "Failed", "sorry");
        }

        if (email is not null)
        {
            Append("email", "EmailTask", new JsonObject
            {
                ["Recipients"] = Expression(email),
                ["Subject"] = Expression($"New message from the form '{name}'"),
                ["BodyFormat"] = 1,
                ["TextBody"] = Expression(string.Join("\n", fields.Select(field => $"{field.Label}: {{{{ Request.Form.{field.Name} }}}}"))),
            });

            // The message is kept, so a mail server that is down is not the visitor's problem.
            Connect("email", "Failed", submissionType is null ? "sorry" : "thank");
        }

        if (thankYouPath is null)
        {
            Append("thank", "NotifyTask", new JsonObject
            {
                ["NotificationType"] = 0,
                ["Message"] = Expression(HtmlEncoder.Default.Encode(thankYouMessage)),
            });
            Connect("thank", "Done", "back");
        }
        else
        {
            Append("thank", "HttpRedirectTask", new JsonObject
            {
                ["Location"] = Expression($"{{{{ \"~{thankYouPath}\" | href }}}}"),
                ["Permanent"] = false,
            });
        }

        return new JsonObject
        {
            ["WorkflowTypeId"] = workflowTypeId,
            ["Name"] = $"Form: {name}",
            ["IsEnabled"] = true,

            // The run holds what the visitor typed, which the content item has already.
            ["DeleteFinishedWorkflows"] = true,
            ["Activities"] = activities,
            ["Transitions"] = transitions,
        };

        void Append(string alias, string activityName, JsonObject properties, string outcome = "Done")
        {
            Add(alias, activityName, properties);
            Connect(last.Alias, last.Outcome, alias);
            last = (alias, outcome);
        }

        void Add(string alias, string activityName, JsonObject properties)
            => activities.Add((JsonNode)new JsonObject
            {
                ["ActivityId"] = GetActivityId(workflowTypeId, alias),
                ["Name"] = activityName,
                ["X"] = 40 + activities.Count % 4 * 300,
                ["Y"] = 40 + activities.Count / 4 * 180,
                ["IsStart"] = alias == StartAlias,
                ["Properties"] = properties,
            });

        void Connect(string source, string outcome, string destination)
            => transitions.Add((JsonNode)new JsonObject
            {
                ["SourceActivityId"] = GetActivityId(workflowTypeId, source),
                ["SourceOutcomeName"] = outcome,
                ["DestinationActivityId"] = GetActivityId(workflowTypeId, destination),
            });
    }

    /// <summary>
    /// Gets the ID of an activity of the workflow.
    /// </summary>
    /// <param name="workflowTypeId">The ID of the workflow.</param>
    /// <param name="alias">The alias of the activity.</param>
    /// <returns>The ID.</returns>
    public static string GetActivityId(string workflowTypeId, string alias)
        => $"{workflowTypeId}-{alias}";

    // The values are encoded for a JSON text by the activity, so what a visitor types can't add a property.
    private static string GetContentProperties(string name, IReadOnlyList<FormFieldDefinition> fields, string submissionType)
    {
        var title = $"{name}: {{{{ Request.Form.{fields[0].Name} }}}}";
        var values = string.Join(", ", fields.Select(field => $"\"{field.Name}\": {{ \"Text\": \"{{{{ Request.Form.{field.Name} }}}}\" }}"));

        return $"{{ \"DisplayText\": \"{title}\", \"TitlePart\": {{ \"Title\": \"{title}\" }}, \"{submissionType}\": {{ {values} }} }}";
    }

    private static JsonObject Expression(string expression)
        => new() { ["Expression"] = expression };
}
