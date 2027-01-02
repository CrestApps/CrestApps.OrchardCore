using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Flows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.ContentManagement.Utilities;
using OrchardCore.ContentTypes;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.Forms;

/// <summary>
/// Adds a form that works to a page: the form widgets of Orchard Core, and the workflow their post starts. A form written
/// as HTML is removed when the page is shown, and a form widget without a workflow does nothing.
/// </summary>
public sealed partial class AddFormToContentItemTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "addFormToContentItem";

    /// <summary>
    /// The widgets a form is made of.
    /// </summary>
    internal static readonly string[] WidgetTypes = ["Form", "Input", "TextArea", "Select", "Button", "ValidationSummary"];

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The ID of the page that gets the form. Its content type needs a Flow part (FlowPart)."
        },
        "part": {
          "type": "string",
          "description": "The name of the Flow part, when the page has more than one."
        },
        "name": {
          "type": "string",
          "description": "The name of the form, for example Contact. It names the workflow and the content type that keeps the messages."
        },
        "fields": {
          "type": "array",
          "description": "The fields, in order.",
          "items": {
            "type": "object",
            "properties": {
              "label": {
                "type": "string",
                "description": "The label visitors read, for example Your email."
              },
              "name": {
                "type": "string",
                "description": "The name of the value, letters and digits only, for example Email. Made from the label when left out."
              },
              "type": {
                "type": "string",
                "enum": ["text", "email", "tel", "url", "number", "date", "time", "textarea", "select", "checkbox"],
                "description": "The kind of field. text when left out."
              },
              "required": {
                "type": "boolean",
                "description": "Whether the form is refused without it."
              },
              "placeholder": {
                "type": "string",
                "description": "An example shown while the field is empty."
              },
              "options": {
                "type": "array",
                "items": { "type": "string" },
                "description": "The choices of a select."
              }
            },
            "required": ["label"]
          }
        },
        "submitText": {
          "type": "string",
          "description": "The text of the button. Send when left out."
        },
        "thankYouMessage": {
          "type": "string",
          "description": "What visitors read on the page after they send the form."
        },
        "thankYouPath": {
          "type": "string",
          "description": "The path of a page to go to after the form is sent, such as /thank-you, instead of showing thankYouMessage on the same page."
        },
        "emailTo": {
          "type": "string",
          "description": "An e-mail address that gets each message, only when the user gave one. The site must be set up to send e-mail."
        },
        "storeMessages": {
          "type": "boolean",
          "description": "Whether each message is kept as a content item, which people find in the admin's content list. True when left out. Turn it off only with emailTo."
        },
        "isDraft": {
          "type": "boolean",
          "description": "Whether the page is saved as a draft (default) or published at once."
        }
      },
      "required": [
        "contentItemId",
        "name",
        "fields"
      ],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds a form that works, such as a contact or booking form, to a page with a Flow part. It makes the form widgets and a workflow that is live at once: it checks the required fields, keeps each message as a draft content item that visitors cannot see, e-mails it when asked, and thanks the visitor. Use it for every form: a <form> written as HTML is removed when the page is shown. The form can be tried on the draft's preview.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!arguments.TryGetFirstString("contentItemId", out var contentItemId) || !arguments.TryGetFirstString("name", out var name))
        {
            return "The contentItemId and name arguments are required.";
        }

        name = name.Trim();

        if (!AgentToolArguments.TryReadJsonArray(arguments, "fields", out var items))
        {
            return "Nothing was saved: fields must be a list of objects.";
        }

        if (FormFieldDefinition.TryRead(items, out var fields) is { } fieldError)
        {
            return $"Nothing was saved: {fieldError}";
        }

        arguments.TryGetFirstString("emailTo", out var emailTo);
        arguments.TryGetFirstString("thankYouPath", out var thankYouPath);
        emailTo = string.IsNullOrWhiteSpace(emailTo) ? null : emailTo.Trim();
        thankYouPath = string.IsNullOrWhiteSpace(thankYouPath) ? null : thankYouPath.Trim();

        var thankYouMessage = arguments.GetFirstValueOrDefault("thankYouMessage", "Thank you. Your message was sent.");
        var submitText = arguments.GetFirstValueOrDefault("submitText", "Send");
        var stores = arguments.GetFirstValueOrDefault("storeMessages", true);
        var isDraft = arguments.GetFirstValueOrDefault("isDraft", true);

        if (FindTextProblem(name, fields, emailTo, thankYouMessage, thankYouPath, stores) is { } textProblem)
        {
            return textProblem;
        }

        var activityLibrary = services.GetRequiredService<IActivityLibrary>();

        if (emailTo is not null && activityLibrary.GetActivityByName("EmailTask") is null)
        {
            return $"Nothing was saved: the site can't send e-mail while the feature '{OrchardCoreFeatureIds.Email}' is off. Enable it, or leave emailTo out: the messages are kept in the admin.";
        }

        var contentItem = await services.GetRequiredService<IContentManager>().GetAsync(contentItemId, VersionOptions.Latest);

        if (contentItem is null)
        {
            return $"No content item with the ID '{contentItemId}' was found.";
        }

        if (FindForm(contentItem, name) is { } existingFormId)
        {
            return $"Nothing was saved: '{contentItem.DisplayText}' has a form named '{name}' already. Change its fields with saveNestedContentItem, or remove it with removeNestedContentItem and the ID '{existingFormId}' first.";
        }

        var contentDefinitionManager = services.GetRequiredService<IContentDefinitionManager>();
        var pageDefinition = await contentDefinitionManager.GetTypeDefinitionAsync(contentItem.ContentType);

        if (pageDefinition?.Parts.Any(part => part.PartDefinition.Name == "FlowPart") != true)
        {
            return $"Nothing was saved: the content type '{contentItem.ContentType}' has no Flow part to put the form in. Attach FlowPart to it with saveContentTypePart, and call again.";
        }

        string submissionType = null;
        var isNewType = false;

        if (stores)
        {
            (submissionType, isNewType) = await ChooseSubmissionTypeAsync(contentDefinitionManager, name, fields);

            if (isNewType && await SaveSubmissionTypeAsync(services, submissionType, name, fields, cancellationToken) is { } typeError)
            {
                await UndoAsync(null);

                return $"Nothing was saved: the content type that keeps the messages could not be made. {typeError}";
            }
        }

        // Imported as a recipe imports a workflow, which also writes the address the form posts to.
        var workflowTypeId = IdGenerator.GenerateId();
        var workflow = FormWorkflowBuilder.Build(workflowTypeId, name, fields, submissionType, emailTo, thankYouMessage, thankYouPath);
        var errors = await RecipeStepRunner.RunAsync(services, "WorkflowType", new JsonObject
        {
            ["name"] = "WorkflowType",
            ["data"] = new JsonArray(workflow),
        });

        await services.GetRequiredService<YSession>().FlushAsync(cancellationToken);

        var workflowTypeStore = services.GetRequiredService<IWorkflowTypeStore>();
        var workflowType = await workflowTypeStore.GetAsync(workflowTypeId);
        var startId = FormWorkflowBuilder.GetActivityId(workflowTypeId, FormWorkflowBuilder.StartAlias);
        var action = workflowType?.Activities.FirstOrDefault(activity => activity.ActivityId == startId)?.Properties["Url"]?.ToString();

        if (errors.Count > 0 || string.IsNullOrEmpty(action))
        {
            await UndoAsync(workflowType);

            var reason = errors.Count > 0
                ? string.Join(" ", errors)
                : workflowType is null
                    ? "The site did not keep the workflow."
                    : $"The site gave no address for the form to post to. The feature '{OrchardCoreFeatureIds.WorkflowsHttp}' has the page that receives it: make sure that it is on.";

            return $"Nothing was added to the page: the workflow of the form could not be made. {reason}";
        }

        var saved = await AddWidgetsAsync(arguments, contentItem, BuildForm(name, fields, submitText, action, workflowTypeId), isDraft, cancellationToken);

        if (saved?.StartsWith('{') != true)
        {
            await UndoAsync(workflowType);

            return saved;
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            contentItemId = contentItem.ContentItemId,
            formContentItemId = JsonNode.Parse(saved)["nestedContentItemId"]?.ToString(),
            fields = fields.Select(field => new { field.Name, field.Type, field.Required }),
            workflowTypeId,
            workflowUrl = AgentToolLinks.GetAdminPath(services, "OrchardCore.Workflows", "WorkflowType", "Edit", new Microsoft.AspNetCore.Routing.RouteValueDictionary { ["id"] = workflowType.Id }),
            messagesContentType = submissionType,
            emailTo,
            previewPath = isDraft ? ContentItemPreviewLink.GetPath(contentItem.ContentItemId) : null,
            published = !isDraft,
            notes = GetNotes(submissionType, emailTo),
        });

        // Without the form nothing starts the workflow or fills the content type, so neither stays.
        async Task UndoAsync(WorkflowType savedWorkflowType)
        {
            if (savedWorkflowType is not null)
            {
                await services.GetRequiredService<IWorkflowTypeStore>().DeleteAsync(savedWorkflowType);
            }

            if (isNewType && await contentDefinitionManager.LoadTypeDefinitionAsync(submissionType) is not null)
            {
                await services.GetRequiredService<IContentDefinitionService>().RemoveTypeAsync(submissionType, true);
            }

            await AgentToolSession.CommitAsync(services, cancellationToken);
        }
    }

    private static string FindTextProblem(string name, List<FormFieldDefinition> fields, string emailTo, string thankYouMessage, string thankYouPath, bool stores)
    {
        // These texts go into the workflow's Liquid, which must stay as this tool wrote it.
        if (new[] { name, emailTo, thankYouMessage }.Concat(fields.Select(field => field.Label)).Any(HoldsLiquid))
        {
            return "Nothing was saved: the name, the labels, emailTo and thankYouMessage are plain text and can't hold {{ or {%.";
        }

        if (name.Any(character => character is '"' or '\\' || char.IsControl(character)))
        {
            return "Nothing was saved: the name of the form can't hold quotes or backslashes.";
        }

        if (thankYouPath is not null && !PathPattern().IsMatch(thankYouPath))
        {
            return "Nothing was saved: thankYouPath must be the path of a page on this site, such as /thank-you.";
        }

        if (emailTo is not null && !EmailPattern().IsMatch(emailTo))
        {
            return "Nothing was saved: emailTo must be one e-mail address.";
        }

        if (!stores && emailTo is null)
        {
            return "Nothing was saved: the messages would go nowhere. Keep storeMessages on, or give emailTo.";
        }

        return null;
    }

    private static IEnumerable<string> GetNotes(string submissionType, string emailTo)
        => new[]
        {
            submissionType is null ? null : $"Each message is kept as a draft of the content type '{submissionType}', in the admin's content list. Visitors can't see them.",
            emailTo is null ? null : "The e-mail is only sent when the site's e-mail settings work. sendTestEmail checks them.",
            "Nothing stops spam yet. Tell the user that they can add a reCAPTCHA to the form with the feature OrchardCore.ReCaptcha and keys of their own.",
        }.Where(note => note is not null);

    private static async Task<string> AddWidgetsAsync(AIFunctionArguments arguments, ContentItem contentItem, JsonObject form, bool isDraft, CancellationToken cancellationToken)
    {
        var call = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["contentItemId"] = contentItem.ContentItemId,
            ["contentItem"] = form,
            ["isDraft"] = isDraft,
        })
        {
            Services = arguments.Services,
        };

        if (arguments.TryGetFirstString("part", out var part))
        {
            call["part"] = part;
        }

        return (await new SaveNestedContentItemTool().InvokeAsync(call, cancellationToken))?.ToString();
    }

    // An existing content type is only used when it keeps these very messages already, such as after the form was removed and
    // added again. It is never changed: one that has the name by chance is somebody's content.
    private static async Task<(string Name, bool IsNew)> ChooseSubmissionTypeAsync(IContentDefinitionManager contentDefinitionManager, string name, List<FormFieldDefinition> fields)
    {
        var typeName = $"{name.ToSafeName()}Message";

        // A name such as "2026 survey" has no letter to start with.
        if (!char.IsAsciiLetter(typeName[0]))
        {
            typeName = "Form" + typeName;
        }

        for (var number = 1; ; number++)
        {
            var candidate = number == 1 ? typeName : $"{typeName}{number}";
            var definition = await contentDefinitionManager.LoadTypeDefinitionAsync(candidate);

            if (definition is null)
            {
                if (await contentDefinitionManager.LoadPartDefinitionAsync(candidate) is null)
                {
                    return (candidate, true);
                }
            }
            else if (KeepsMessages(definition, fields))
            {
                return (definition.Name, false);
            }
        }
    }

    private static bool KeepsMessages(ContentTypeDefinition definition, List<FormFieldDefinition> fields)
    {
        var ownFields = definition.Parts.FirstOrDefault(part => part.Name == definition.Name)?.PartDefinition.Fields.ToArray() ?? [];

        return !definition.GetSettings<ContentTypeSettings>().Creatable &&
            definition.Parts.All(part => part.Name == definition.Name || part.Name == "TitlePart") &&
            ownFields.Length == fields.Count &&
            fields.All(field => ownFields.Any(own => own.Name == field.Name && own.FieldDefinition.Name == "TextField"));
    }

    private static async Task<string> SaveSubmissionTypeAsync(IServiceProvider services, string typeName, string name, List<FormFieldDefinition> fields, CancellationToken cancellationToken)
    {
        var result = (await new SaveContentTypeTool().InvokeAsync(
            new AIFunctionArguments(new Dictionary<string, object>
            {
                ["name"] = typeName,
                ["displayName"] = $"{name} message",

                // Only the form makes them.
                ["creatable"] = false,
                ["parts"] = new JsonArray("TitlePart"),
                ["fields"] = new JsonArray([.. fields.Select(field => (JsonNode)new JsonObject
                {
                    ["name"] = field.Name,
                    ["displayName"] = field.Label,
                    ["fieldType"] = "TextField",
                    ["editor"] = field.Type == "textarea" ? "TextArea" : null,
                })]),
            })
            {
                Services = services,
            },
            cancellationToken))?.ToString();

        return result?.StartsWith('{') != true
            ? result
            : JsonNode.Parse(result)["problems"] is JsonArray problems ? string.Join(" ", problems.Select(problem => problem.ToString())) : null;
    }

    private static JsonObject BuildForm(string name, List<FormFieldDefinition> fields, string submitText, string action, string workflowTypeId)
    {
        var prefix = name.ToSafeName();
        var widgets = new JsonArray(new JsonObject
        {
            ["ContentType"] = "ValidationSummary",

            // Each field shows its own message.
            ["ValidationSummaryPart"] = new JsonObject { ["ModelOnly"] = true },
        });

        foreach (var field in fields)
        {
            var widget = new JsonObject
            {
                ["ContentType"] = field.Type switch { "textarea" => "TextArea", "select" => "Select", _ => "Input" },
                ["FormInputElementPart"] = new JsonObject { [nameof(FormFieldDefinition.Name)] = field.Name },
                ["FormElementPart"] = new JsonObject { ["Id"] = $"{prefix}-{field.Name}" },
                ["FormElementLabelPart"] = new JsonObject { ["Option"] = 1, ["Label"] = field.Required ? $"{field.Label} *" : field.Label },
                ["FormElementValidationPart"] = new JsonObject { ["Option"] = 1 },
            };

            switch (field.Type)
            {
                case "textarea":
                    widget["TextAreaPart"] = new JsonObject { ["Placeholder"] = field.Placeholder, ["Rows"] = 5 };

                    break;
                case "select":
                    widget["SelectPart"] = new JsonObject
                    {
                        ["Options"] = new JsonArray([.. field.Options.Select(option => (JsonNode)new JsonObject { ["Text"] = option, ["Value"] = option })]),
                        ["Editor"] = 0,
                    };

                    break;
                default:
                    widget["InputPart"] = new JsonObject
                    {
                        ["Type"] = field.Type,
                        ["Placeholder"] = field.Placeholder,
                        ["DefaultValue"] = field.Type == "checkbox" ? "Yes" : null,
                    };

                    break;
            }

            widgets.Add((JsonNode)widget);
        }

        widgets.Add((JsonNode)new JsonObject
        {
            ["ContentType"] = "Button",
            ["FormInputElementPart"] = new JsonObject { [nameof(FormFieldDefinition.Name)] = string.Empty },
            ["FormElementPart"] = new JsonObject { ["Id"] = $"{prefix}-submit" },
            ["ButtonPart"] = new JsonObject { ["Text"] = submitText, ["Type"] = "submit" },
        });

        return new JsonObject
        {
            ["ContentType"] = "Form",
            ["DisplayText"] = name,
            ["TitlePart"] = new JsonObject { ["Title"] = name },
            ["FormElementPart"] = new JsonObject { ["Id"] = $"form-{prefix}" },
            ["FormPart"] = new JsonObject
            {
                ["Action"] = action,
                ["Method"] = "POST",
                ["WorkflowTypeId"] = workflowTypeId,
                ["EncType"] = "application/x-www-form-urlencoded",
                ["EnableAntiForgeryToken"] = true,
                ["SaveFormLocation"] = true,
            },
            ["FlowPart"] = new JsonObject { ["Widgets"] = widgets },
        };
    }

    private static string FindForm(ContentItem contentItem, string name)
        => ContentItemEditAuthorization.GetNestedItems((JsonObject)contentItem.Content)
            .Where(item => ContentItemEditAuthorization.GetString(item, nameof(ContentItem.ContentType)) == "Form" &&
                string.Equals(ContentItemEditAuthorization.GetString(item, nameof(ContentItem.DisplayText)), name, StringComparison.OrdinalIgnoreCase))
            .Select(item => ContentItemEditAuthorization.GetString(item, nameof(ContentItem.ContentItemId)))
            .FirstOrDefault();

    private static bool HoldsLiquid(string text)
        => text?.Contains("{{", StringComparison.Ordinal) == true || text?.Contains("{%", StringComparison.Ordinal) == true;

    [GeneratedRegex(@"^/(?!/)[A-Za-z0-9\-._~/]*$")]
    private static partial Regex PathPattern();

    [GeneratedRegex(@"^[^@\s,;<>""]+@[^@\s,;<>""]+$")]
    private static partial Regex EmailPattern();
}
