using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.DncRegistry.BackgroundTasks;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ReferenceCompany.Layers;

/// <summary>
/// Sales work: thirty leads, fifteen opportunities, what was done and is planned with them, and everyone who asked not to be
/// called, texted or written to, on their record, by their address, or on the company's do-not-call list.
/// </summary>
internal sealed class CrmLayer : ReferenceLayer
{
    private const string LeadType = "Lead";
    private const string OpportunityType = "SalesOpportunity";
    private const string SubjectType = "SalesFollowUp";
    private const string Canceled = "Canceled";

    private static readonly string[] _outcomes = ["Answered", "Left a message", "Not interested"];

    public override string Name => ReferenceLayers.Crm;

    public override IReadOnlyList<string> Requires => [ReferenceLayers.Core];

    public override IReadOnlyList<string> Features => [ConsentConstants.Features.Consent, DncRegistryConstants.Features.Local, ReportsConstants.Feature];

    public override async Task SeedAsync(ReferenceSeedContext context)
    {
        var tables = context.Tables;
        var (statuses, stages) = await context.InTenantAsync(async services => (
            await ReadIdsAsync<LeadStatus>(services),
            await ReadIdsAsync<OpportunityStage>(services)));

        context.MoveTo(tables["address-opt-outs"].Min(row => row.Time("at").Value).AddDays(-1));

        await context.RunStepsAsync(
            CreateSubjectType(),
            new JsonObject
            {
                ["name"] = "OmnichannelDisposition",
                ["Dispositions"] = ReferenceSeedContext.Array(_outcomes.Select(outcome => new JsonObject { ["ItemId"] = ReferenceId.For("disposition", outcome), ["Name"] = outcome })),
            },
            new JsonObject
            {
                // A subject offers the outcomes it has an action for. Without any, nobody could complete a follow-up.
                ["name"] = "OmnichannelSubjectAction",
                ["SubjectActions"] = ReferenceSeedContext.Array(_outcomes.Select(outcome => new JsonObject
                {
                    ["ItemId"] = ReferenceId.For("subject-action", outcome),
                    ["Source"] = OmnichannelConstants.ActionTypes.Finish,
                    ["SubjectContentType"] = SubjectType,
                    ["DispositionId"] = ReferenceId.For("disposition", outcome),
                })),
            },
            new JsonObject
            {
                ["name"] = "LocalDncLists",
                ["Lists"] = new JsonArray(new JsonObject
                {
                    ["Name"] = "Asked us not to call",
                    ["CountryCode"] = "US",
                    ["PhoneNumbers"] = ReferenceSeedContext.Array(tables["do-not-call-list"].Select(row => JsonValue.Create(row["number"]))),
                }),
            },
            new JsonObject
            {
                ["name"] = "Content",
                ["data"] = ReferenceSeedContext.Array(
                [
                    .. tables["leads"].Select(row => CreateLead(tables, row, statuses)),
                    .. tables["opportunities"].Select(row => CreateOpportunity(tables, row, stages)),
                ]),
            });

        await context.InTenantAsync(services => new LocalDncImportBackgroundTask().DoWorkAsync(services, CancellationToken.None));

        foreach (var (time, step) in GetHistory(tables).OrderBy(entry => entry.Time))
        {
            context.MoveTo(time);
            await context.InTenantAsync(step);
        }

        context.MoveTo(context.Options.Moment);
    }

    public override async Task ReadStateAsync(IServiceProvider services, CompanyState state)
    {
        var statuses = (await ReadIdsAsync<LeadStatus>(services)).ToDictionary(entry => entry.Value, entry => entry.Key, StringComparer.Ordinal);
        var stages = (await ReadIdsAsync<OpportunityStage>(services)).ToDictionary(entry => entry.Value, entry => entry.Key, StringComparer.Ordinal);
        var dispositions = (await ReadIdsAsync<OmnichannelDisposition>(services)).ToDictionary(entry => entry.Value, entry => entry.Key, StringComparer.Ordinal);

        foreach (var lead in await services.ReadLatestContentAsync(LeadType))
        {
            var part = lead.Json("LeadPart").AsObject();

            state.Add("leads", lead.ContentItemId, new
            {
                lead.DisplayText,
                lead.CreatedUtc,
                Details = lead.Json(LeadType),
                Status = statuses.GetValueOrDefault(part["StatusId"]?.GetValue<string>() ?? string.Empty),
                Part = Without(part, "StatusId"),
                Consent = lead.Json("OmnichannelContactPart"),
                Methods = (lead.Json(OmnichannelConstants.NamedParts.ContactMethods, "ContentItems") as JsonArray)?.Select(method => method["DisplayText"]?.GetValue<string>()),
            });
        }

        foreach (var opportunity in await services.ReadLatestContentAsync(OpportunityType))
        {
            var part = opportunity.Json("OpportunityPart").AsObject();

            state.Add("opportunities", opportunity.ContentItemId, new
            {
                opportunity.DisplayText,
                opportunity.CreatedUtc,
                Account = opportunity.Json("ContainedPart", "ListContentItemId"),
                Stage = stages.GetValueOrDefault(part["StageId"]?.GetValue<string>() ?? string.Empty),
                Part = Without(part, "StageId"),
            });
        }

        foreach (var activity in await services.ReadDocumentsAsync<OmnichannelActivity>(OmnichannelConstants.CollectionName))
        {
            state.Add("activities", activity.ItemId, new
            {
                Kind = activity.Kind.ToString(),
                Status = activity.Status.ToString(),
                activity.ContactContentItemId,
                activity.ConvertedFromLeadItemId,
                activity.AssignedToId,
                activity.Instructions,
                activity.ScheduledUtc,
                activity.CompletedUtc,
                activity.CompletedById,
                activity.Notes,
                activity.PreferredDestination,
                Urgency = activity.UrgencyLevel.ToString(),
                Outcome = dispositions.GetValueOrDefault(activity.DispositionId ?? string.Empty),
            });
        }

        // Opt-outs by address and the do-not-call list have ids of their own on every site; what they stop doesn't.
        var consent = services.GetRequiredService<IConsentService>();

        foreach (var lead in await services.ReadLatestContentAsync(LeadType))
        {
            foreach (var (channel, address) in GetAddresses(lead))
            {
                if (await consent.GetAsync(new ConsentQuery { Channel = channel, Address = address }) is { HasOptedOut: true } status)
                {
                    state.Add("optedOutAddresses", $"{channel}:{address}", new { status.Source }, address);
                }
            }
        }
    }

    private static IEnumerable<(string Channel, string Address)> GetAddresses(ContentItem lead)
    {
        foreach (var method in lead.Json(OmnichannelConstants.NamedParts.ContactMethods, "ContentItems") as JsonArray ?? [])
        {
            var address = method["DisplayText"].GetValue<string>();

            if (method["ContentType"].GetValue<string>() == OmnichannelConstants.ContentTypes.EmailAddress)
            {
                yield return (ConsentChannels.Email, address);
            }
            else
            {
                yield return (ConsentChannels.Phone, address);
                yield return (ConsentChannels.Sms, address);
            }
        }
    }

    private static JsonObject Without(JsonObject part, string name)
    {
        var copy = part.DeepClone().AsObject();
        copy.Remove(name);

        return copy;
    }

    private static async Task<Dictionary<string, string>> ReadIdsAsync<T>(IServiceProvider services)
        where T : CatalogItem, INameAwareModel
        => (await services.GetRequiredService<INamedCatalog<T>>().GetAllAsync()).ToDictionary(entry => entry.Name, entry => entry.ItemId, StringComparer.Ordinal);

    private static JsonObject CreateSubjectType()
        => new()
        {
            ["name"] = "ContentDefinition",
            ["ContentTypes"] = new JsonArray(new JsonObject
            {
                ["Name"] = SubjectType,
                ["DisplayName"] = "Sales follow-up",
                ["Settings"] = new JsonObject { ["ContentTypeSettings"] = new JsonObject { ["Securable"] = true } },
                ["ContentTypePartDefinitionRecords"] = new JsonArray(new JsonObject
                {
                    ["PartName"] = "OmnichannelSubjectPart",
                    ["Name"] = "OmnichannelSubjectPart",
                    ["Settings"] = new JsonObject { ["OmnichannelSubjectPartSettings"] = new JsonObject { ["RequireDisposition"] = true } },
                }),
            }),
            ["ContentParts"] = new JsonArray(),
        };

    private static JsonObject CreateLead(ReferenceTables tables, ReferenceRow row, Dictionary<string, string> statuses)
    {
        var part = new JsonObject
        {
            ["StatusId"] = statuses[row["status"]],
            ["Company"] = new JsonObject { ["Text"] = row["company"] },
            ["Source"] = CreatePicker("leadsource-" + row["source"]),
            ["Rating"] = new JsonObject { ["Text"] = row["rating"] },
            ["Owner"] = CreateOwner(tables, row),
        };

        if (row["convertedContact"] is { } contact)
        {
            part["IsConverted"] = true;
            part["ConvertedUtc"] = ReferenceSeedContext.ToUtc(row.Time("convertedAt").Value);
            part["ConvertedById"] = GetUserId(tables, row["owner"]);
            part["ConvertedByUsername"] = tables.Find("staff", row["owner"])["userName"];
            part["ConvertedContactItemId"] = ReferenceId.For("contact", contact);
            part["ConvertedContactType"] = "Contact";
            part["ConvertedAccountItemId"] = ReferenceId.For("account", tables.Find("contacts", contact)["account"]);
            part["ConvertedOpportunityItemId"] = tables["opportunities"].SingleOrDefault(opportunity => opportunity["lead"] == row.Key) is { } opportunity ? ReferenceId.For("opportunity", opportunity.Key) : null;
        }

        return WithCreation(row, CoreLayer.CreateContent("lead", row.Key, LeadType, $"{row["firstName"]} {row["lastName"]}", new JsonObject
        {
            [LeadType] = CoreLayer.CreatePerson(row),
            ["LeadPart"] = part,
            ["OmnichannelContactPart"] = new JsonObject { ["TimeZoneId"] = ReferenceCompanyOptions.TimeZone },
            [OmnichannelConstants.NamedParts.ContactMethods] = CoreLayer.CreateContactMethods("lead", row, GetPhone(tables, row)),
        }));
    }

    private static JsonObject CreateOpportunity(ReferenceTables tables, ReferenceRow row, Dictionary<string, string> stages)
        => WithCreation(row, CoreLayer.CreateContent("opportunity", row.Key, OpportunityType, row["title"], new JsonObject
        {
            ["TitlePart"] = new JsonObject { ["Title"] = row["title"] },
            ["ContainedPart"] = new JsonObject
            {
                ["ListContentItemId"] = ReferenceId.For("account", row["account"]),
                ["ListContentType"] = AccountsConstants.ContentTypes.Account,
                ["Order"] = 0,
            },
            ["OpportunityPart"] = new JsonObject
            {
                ["StageId"] = stages[row["stage"]],
                ["Probability"] = row.NumberOrNull("probability") is { } probability ? (int)probability : null,
                ["Amount"] = new JsonObject { ["Value"] = row.Number("amount") },
                ["CloseDate"] = new JsonObject { ["Value"] = row.Date("closeDate").Value.ToDateTime(TimeOnly.MinValue) },
                ["Owner"] = CreateOwner(tables, row),
                ["Source"] = CreatePicker("leadsource-" + row["source"]),
                ["PrimaryContact"] = CreatePicker(ReferenceId.For("contact", row["contact"])),
                ["ConvertedFromLeadItemId"] = row["lead"] is { } lead ? ReferenceId.For("lead", lead) : null,
            },
        }));

    private static JsonObject WithCreation(ReferenceRow row, JsonObject contentItem)
    {
        contentItem["CreatedUtc"] = ReferenceSeedContext.ToUtc(row.Time("createdAt").Value);

        return contentItem;
    }

    private static JsonObject CreatePicker(string contentItemId)
        => new() { ["ContentItemIds"] = new JsonArray(contentItemId) };

    private static JsonObject CreateOwner(ReferenceTables tables, ReferenceRow row)
        => row["owner"] is { } owner
            ? new JsonObject { ["UserIds"] = new JsonArray(GetUserId(tables, owner)), ["UserNames"] = new JsonArray(tables.Find("staff", owner)["userName"]) }
            : new JsonObject { ["UserIds"] = new JsonArray() };

    private static string GetUserId(ReferenceTables tables, string staff)
        => ReferenceId.For("user", tables.Find("staff", staff)["userName"]);

    private static string GetPhone(ReferenceTables tables, ReferenceRow lead)
        => lead["sharesNumberWith"] is { } other ? tables.Find("leads", other)["phone"] : lead["phone"];

    private static IEnumerable<(DateTime Time, Func<IServiceProvider, Task> Step)> GetHistory(ReferenceTables tables)
    {
        foreach (var row in tables["lead-opt-outs"])
        {
            yield return (row.Time("at").Value, services => StopAsync(services, row["channel"], null, ReferenceId.For("lead", row["lead"])));
        }

        foreach (var row in tables["contact-opt-outs"])
        {
            yield return (row.Time("at").Value, services => StopAsync(services, row["channel"], null, ReferenceId.For("contact", row["contact"])));
        }

        foreach (var row in tables["address-opt-outs"])
        {
            yield return (row.Time("at").Value, services => StopAsync(services, row["channel"], row["address"], null));
        }

        foreach (var row in tables["activities"])
        {
            yield return (row.Time("createdAt").Value, services => PlanAsync(services, tables, row));

            if (row.Time("completedAt") is { } completedAt)
            {
                yield return (completedAt, services => FinishAsync(services, tables, row));
            }
        }
    }

    private static Task StopAsync(IServiceProvider services, string channel, string address, string contactId)
        => services.GetRequiredService<IConsentService>().RecordAsync(channel, address, new ConsentChange
        {
            OptedOut = true,
            Source = "Staff",
            ContactKind = ConsentContactKinds.Contact,
            ContactId = contactId,
        });

    private static async Task PlanAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var (table, key) = row.Record("with");
        var person = tables.Find(table, key);
        var lead = table == "leads" ? person : null;

        // What was planned with a lead moves to the contact the lead became.
        var contactKey = lead is null ? key : lead["convertedContact"];
        var kind = Enum.Parse<ActivityKind>(row["kind"]);
        var manager = services.GetRequiredService<IOmnichannelActivityManager>();
        var activity = await manager.NewAsync();
        var assignee = tables.Find("staff", row["assignee"])["userName"];

        activity.ItemId = ReferenceId.For("activity", row.Key);
        activity.Kind = kind;
        activity.Channel = kind switch
        {
            ActivityKind.Call => OmnichannelConstants.Channels.Phone,
            ActivityKind.Email => OmnichannelConstants.Channels.Email,
            _ => null,
        };
        activity.PreferredDestination = kind switch
        {
            ActivityKind.Call => lead is null ? person["phone"] : GetPhone(tables, lead),
            ActivityKind.Email => person["email"],
            _ => null,
        };
        activity.InteractionType = ActivityInteractionType.Manual;
        activity.Status = ActivityStatus.NotStated;
        activity.ContactContentItemId = contactKey is null ? ReferenceId.For("lead", key) : ReferenceId.For("contact", contactKey);
        activity.ContactContentType = contactKey is null ? LeadType : "Contact";
        activity.ConvertedFromLeadItemId = lead is not null && contactKey is not null ? ReferenceId.For("lead", key) : null;
        activity.ContactResolutionStatus = ContactResolutionStatus.Resolved;
        activity.SubjectContentType = SubjectType;
        activity.Instructions = row["instructions"];
        activity.UrgencyLevel = Enum.Parse<ActivityUrgencyLevel>(row["urgency"]);
        activity.ScheduledUtc = ReferenceSeedContext.ToUtc(row.Time("scheduledAt").Value);
        activity.CreatedUtc = services.GetRequiredService<IClock>().UtcNow;
        activity.CreatedById = activity.AssignedToId = GetUserId(tables, row["assignee"]);
        activity.CreatedByUsername = activity.AssignedToUsername = assignee;
        activity.AssignedToUtc = activity.CreatedUtc;
        activity.AssignmentStatus = ActivityAssignmentStatus.Assigned;

        await manager.CreateAsync(activity);
    }

    private static async Task FinishAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var manager = services.GetRequiredService<IOmnichannelActivityManager>();
        var activity = await manager.FindByIdAsync(ReferenceId.For("activity", row.Key));

        if (row["outcome"] == Canceled)
        {
            activity.Status = ActivityStatus.Cancelled;
            activity.CompletedUtc = services.GetRequiredService<IClock>().UtcNow;
            await manager.UpdateAsync(activity);

            return;
        }

        var result = await services.GetRequiredService<IActivityDispositionService>().ApplyAsync(new ActivityDispositionRequest
        {
            Activity = activity,
            DispositionId = ReferenceId.For("disposition", row["outcome"]),
            Notes = row["notes"],
            ActorId = GetUserId(tables, row["assignee"]),
            ActorDisplayName = tables.Find("staff", row["assignee"])["userName"],
        });

        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"The activity '{row.Key}' can't be finished: {result.ErrorMessage}");
        }
    }
}
