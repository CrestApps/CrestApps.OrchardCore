using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Scheduling;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Taxonomies.Models;

namespace CrestApps.OrchardCore.ReferenceCompany.Layers;

/// <summary>
/// The service desk: three desks with their service levels, sixty tickets with what was said on them, twenty articles, and the
/// technicians with their calendars and visits. Tickets and visits happen in the order they happened, each step at its own time.
/// </summary>
internal sealed class ServiceLayer : ReferenceLayer
{
    private const string ArticleFeature = "CrestApps.OrchardCore.KnowledgeBase";
    private const string ArticleType = "KnowledgeArticle";
    private const string CategoryTermType = "KnowledgeCategory";
    private const string CategoriesName = "Knowledge Base Categories";

    public override string Name => ReferenceLayers.Service;

    public override IReadOnlyList<string> Requires => [ReferenceLayers.Core];

    public override IReadOnlyList<string> Features =>
    [
        BusinessHoursConstants.Features.BusinessHours,
        ServiceLevelsConstants.Features.ServiceLevels,
        TicketsConstants.Features.Tickets,
        CalendarsConstants.Features.Calendars,
        SchedulingConstants.Features.Scheduling,
        ArticleFeature,
    ];

    public override async Task SeedAsync(ReferenceSeedContext context)
    {
        var tables = context.Tables;
        var rules = tables.ReadJson<ServiceRules>("service");

        context.MoveTo(tables["visits"].Min(row => row.Time("bookedAt").Value).AddDays(-1));

        await context.RunStepsAsync([.. CreateSetup(tables, rules)]);

        var taxonomyId = await context.InTenantAsync(services => CreateCategoriesAsync(services, tables));

        await context.RunStepsAsync(new JsonObject
        {
            ["name"] = "Content",
            ["data"] = ReferenceSeedContext.Array(tables["articles"].Select(row => CreateArticle(row, taxonomyId))),
        });

        // A stable sort: what happened at the same minute stays in the order it is listed in.
        foreach (var (time, step) in GetHistory(tables).OrderBy(entry => entry.Time))
        {
            context.MoveTo(time);
            await context.InTenantAsync(step);
        }

        context.MoveTo(context.Options.Moment);
    }

    public override async Task ReadStateAsync(IServiceProvider services, CompanyState state)
    {
        var desks = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync()).ToDictionary(desk => desk.ItemId, StringComparer.Ordinal);
        var statuses = (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync()).ToDictionary(status => status.ItemId, status => status.Name, StringComparer.Ordinal);
        var priorities = (await services.GetRequiredService<ICatalog<TicketPriority>>().GetAllAsync()).ToDictionary(priority => priority.ItemId, priority => priority.Name, StringComparer.Ordinal);
        var levels = services.GetRequiredService<IServiceLevelTracker>();
        var entries = (await services.ReadDocumentsAsync<TimelineEntry>(TimelineConstants.CollectionName)).Where(entry => entry.Subject.Kind == TicketsConstants.RecordKind).ToLookup(entry => entry.Subject.Id, StringComparer.Ordinal);

        foreach (var desk in desks.Values)
        {
            state.Add("ticketDesks", desk.Name, new { Audience = desk.Audience.ToString(), desk.DefaultTeamId, desk.ReopenWindowDays, desk.NotifyRequester }, desk.ItemId);
        }

        foreach (var ticket in await services.ReadLatestContentAsync(TicketsConstants.DefaultContentType))
        {
            var part = ticket.GetOrCreate<TicketPart>();

            state.Add("tickets", ticket.ContentItemId, new
            {
                ticket.DisplayText,
                Desk = desks.GetValueOrDefault(part.DeskId)?.Name,
                Status = statuses.GetValueOrDefault(part.StatusId),
                Priority = priorities.GetValueOrDefault(part.PriorityId),
                Requester = part.Requester.ToString(),
                RequesterName = part.RequesterContact?.Name,
                RequesterEmail = part.RequesterContact?.Email,
                part.AccountId,
                part.TeamId,
                part.AssigneeId,
                part.EscalationLevel,
                MergedInto = part.MergedIntoId,
                Links = part.Links.Select(link => new { Record = link.Record.ToString(), link.Kind }),
                Entries = entries[ticket.ContentItemId]
                    .Where(entry => entry.Kind != TicketsConstants.EntryKinds.Event)
                    .OrderBy(entry => entry.CreatedUtc)
                    .Select(entry => new { entry.Kind, Visibility = entry.Visibility.ToString(), entry.AuthorName, entry.Body }),
                Targets = (await levels.GetTimersAsync(new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId)))
                    .OrderBy(timer => timer.Metric, StringComparer.Ordinal)
                    .ThenBy(timer => timer.StartedUtc)
                    .Select(timer => new { timer.Metric, State = timer.State.ToString(), timer.DueUtc, timer.EndedUtc }),
            });
        }

        foreach (var article in await services.ReadLatestContentAsync(ArticleType))
        {
            state.Add("articles", article.ContentItemId, new
            {
                article.DisplayText,
                article.Published,
                Body = article.Json("MarkdownBodyPart", "Markdown"),
                Readers = article.Json("RolePickerPart", "RoleNames"),
                Categories = article.Json(ArticleType, "Category", "TermContentItemIds"),
            });
        }

        foreach (var resource in await services.ReadDocumentsAsync<SchedulingResource>(SchedulingConstants.CollectionName))
        {
            state.Add("technicians", resource.ItemId, new { resource.Name, resource.CalendarId, resource.Enabled });
        }

        foreach (var appointment in await services.ReadDocumentsAsync<Appointment>(SchedulingConstants.CollectionName))
        {
            // The id of a visit is made when it is booked, so it is another one on every site.
            state.Add("visits", $"{appointment.ResourceIds.Single()}:{appointment.StartUtc:yyyy-MM-ddTHH:mm}:{appointment.CreatedUtc:yyyy-MM-ddTHH:mm}", new
            {
                appointment.AppointmentTypeId,
                appointment.ResourceIds,
                appointment.StartUtc,
                appointment.EndUtc,
                Status = appointment.Status.ToString(),
                appointment.CustomerName,
                appointment.CustomerEmail,
                appointment.Notes,
                appointment.CancelReason,
            }, appointment.ItemId);
        }
    }

    private static IEnumerable<JsonObject> CreateSetup(ReferenceTables tables, ServiceRules rules)
    {
        var hoursId = ReferenceId.For("business-hours", "service");
        var policyId = ReferenceId.For("service-level-policy", "standard");

        yield return new JsonObject
        {
            ["name"] = BusinessHoursConstants.RecipeStepName,
            ["Schedules"] = new JsonArray(new JsonObject
            {
                ["ItemId"] = hoursId,
                ["Name"] = rules.Hours.Name,
                ["Enabled"] = true,
                ["Hours"] = new JsonObject
                {
                    ["TimeZoneId"] = ReferenceCompanyOptions.TimeZone,
                    ["Windows"] = ReferenceSeedContext.Array(rules.Hours.Weekdays.Select(day => new JsonObject
                    {
                        ["Day"] = (int)day,
                        ["OpenMinute"] = (int)rules.Hours.Open.ToTimeSpan().TotalMinutes,
                        ["CloseMinute"] = (int)rules.Hours.Close.ToTimeSpan().TotalMinutes,
                    })),
                    ["DateExceptions"] = ReferenceSeedContext.Array(rules.Hours.ClosedOn.Select(day => new JsonObject { ["Date"] = Format(day), ["Closed"] = true })),
                },
            }),
        };

        yield return new JsonObject
        {
            ["name"] = ServiceLevelsConstants.RecipeStepName,
            ["Policies"] = new JsonArray(new JsonObject
            {
                ["ItemId"] = policyId,
                ["Name"] = rules.Policy.Name,
                ["Scope"] = TicketsConstants.ServiceLevelScope,
                ["HoursScheduleId"] = hoursId,
                ["WarningPercent"] = rules.Policy.WarningPercent,
                ["Targets"] = ReferenceSeedContext.Array(tables["service-targets"].SelectMany(row => new[] { "FirstResponse", "NextResponse", "Resolution" }.Select(metric => new JsonObject
                {
                    ["Metric"] = metric,
                    ["Priority"] = row["name"],
                    ["Minutes"] = row.Integer($"{char.ToLowerInvariant(metric[0])}{metric.AsSpan(1)}Minutes"),
                }))),
            }),
        };

        yield return new JsonObject
        {
            ["name"] = TicketsConstants.RecipeSteps.Desks,
            ["Desks"] = ReferenceSeedContext.Array(tables["ticket-desks"].Select(row => new JsonObject
            {
                // The desk the feature comes with is found by its name.
                ["ItemId"] = row["name"] == "Support" ? null : ReferenceId.For("ticket-desk", row.Key),
                ["Name"] = row["name"],
                ["Description"] = row["description"],
                ["Audience"] = row["audience"],
                ["DefaultTeamId"] = ReferenceId.For("team", row["team"]),
                ["HoursScheduleId"] = hoursId,
                ["ServiceLevelPolicyId"] = policyId,
                ["ReopenWindowDays"] = rules.ReopenWindowDays,
                ["AutoCloseDays"] = 7,
                ["NotifyRequester"] = true,
                ["NotifyAssignee"] = true,
            })),
        };

        yield return new JsonObject
        {
            ["name"] = CalendarsConstants.RecipeStepName,
            ["Calendars"] = ReferenceSeedContext.Array(tables["technicians"].Select(row => CreateCalendar(tables, row))),
        };

        yield return new JsonObject
        {
            ["name"] = SchedulingConstants.RecipeStepName,
            ["Resources"] = ReferenceSeedContext.Array(tables["technicians"].Select(row => CreateTechnician(tables, rules, row))),
            ["AppointmentTypes"] = ReferenceSeedContext.Array(tables["appointment-types"].Select(CreateAppointmentType)),
        };
    }

    private static JsonObject CreateCalendar(ReferenceTables tables, ReferenceRow row)
        => new()
        {
            ["itemId"] = ReferenceId.For("technician-calendar", row.Key),
            ["type"] = SchedulingConstants.CalendarType,
            ["name"] = GetStaffName(tables, row.Key),
            ["timeZoneId"] = ReferenceCompanyOptions.TimeZone,
            ["source"] = SchedulingConstants.EventSource,
            ["sourceId"] = ReferenceId.For("technician", row.Key),
            ["enabled"] = true,
            ["Events"] = ReferenceSeedContext.Array(tables["technician-blocks"].Where(block => block["technician"] == row.Key).Select(block => new JsonObject
            {
                ["itemId"] = ReferenceId.For("technician-block", block.Key),
                ["eventType"] = "Blocked",
                ["title"] = block["title"],
                ["start"] = FormatLocal(block.Time("start").Value),
                ["end"] = FormatLocal(block.Time("end").Value),
                ["timeZoneId"] = ReferenceCompanyOptions.TimeZone,
                ["status"] = "Confirmed",
                ["transparency"] = "Busy",
                ["editable"] = true,
            })),
        };

    private static JsonObject CreateTechnician(ReferenceTables tables, ServiceRules rules, ReferenceRow row)
        => new()
        {
            ["itemId"] = ReferenceId.For("technician", row.Key),
            ["name"] = GetStaffName(tables, row.Key),
            ["kind"] = "Staff",
            ["calendarId"] = ReferenceId.For("technician-calendar", row.Key),
            ["timeZoneId"] = ReferenceCompanyOptions.TimeZone,
            ["availabilityMode"] = "WorkingHours",
            ["workingHours"] = ReferenceSeedContext.Array(rules.Hours.Weekdays.Select(day => new JsonObject { ["day"] = day.ToString(), ["start"] = row["start"], ["end"] = row["end"] })),
            ["dateOverrides"] = ReferenceSeedContext.Array(rules.Hours.ClosedOn.Select(day => new JsonObject { ["date"] = Format(day), ["closed"] = true })),
            ["enabled"] = true,
        };

    private static JsonObject CreateAppointmentType(ReferenceRow row)
        => new()
        {
            ["itemId"] = ReferenceId.For("appointment-type", row.Key),
            ["name"] = row["name"],
            ["description"] = row["description"],
            ["slug"] = row.Key,
            ["durationMinutes"] = row.Integer("durationMinutes"),
            ["slotIntervalMinutes"] = row.Integer("slotMinutes"),
            ["bufferAfterMinutes"] = row.Integer("bufferAfterMinutes"),
            ["minimumNoticeMinutes"] = row.Integer("noticeMinutes"),
            ["horizonDays"] = row.Integer("horizonDays"),
            ["maxPerDay"] = row.Integer("maxPerDay"),
            ["capacity"] = 1,
            ["resourceIds"] = ReferenceSeedContext.Array(row["technicians"].Split(' ').Select(technician => JsonValue.Create(ReferenceId.For("technician", technician)))),
            ["assignment"] = "AnyAvailable",
            ["enabled"] = true,
        };

    // The taxonomy the feature comes with gets another id on every site, so its terms are added to it where it is.
    private static async Task<string> CreateCategoriesAsync(IServiceProvider services, ReferenceTables tables)
    {
        var manager = services.GetRequiredService<IContentManager>();
        var taxonomy = (await services.ReadContentAsync("Taxonomy")).Single(item => item.DisplayText == CategoriesName);

        taxonomy.Alter<TaxonomyPart>(part =>
        {
            foreach (var category in tables["articles"].Select(row => row["category"]).Distinct(StringComparer.Ordinal))
            {
                part.Terms.Add(new ContentItem
                {
                    ContentItemId = ReferenceId.For("article-category", category),
                    ContentType = CategoryTermType,
                    DisplayText = category,
                });
            }
        });

        await manager.UpdateAsync(taxonomy);

        return taxonomy.ContentItemId;
    }

    private static JsonObject CreateArticle(ReferenceRow row, string taxonomyId)
    {
        // An article with no readers is open to everyone. A draft has none yet.
        var readers = row["readers"] is "Everyone" or "Draft" ? [] : row["readers"].Split(',');
        var article = CoreLayer.CreateContent("article", row.Key, ArticleType, row["title"], new JsonObject
        {
            ["KnowledgeArticlePart"] = new JsonObject { ["Summary"] = row["summary"] },
            ["MarkdownBodyPart"] = new JsonObject { ["Markdown"] = row["body"] },
            ["AutoroutePart"] = new JsonObject { ["Path"] = $"help/{row.Key}" },
            ["RolePickerPart"] = new JsonObject { ["RoleNames"] = ReferenceSeedContext.Array(readers.Select(role => JsonValue.Create(role))) },
            [ArticleType] = new JsonObject
            {
                ["Category"] = new JsonObject
                {
                    ["TaxonomyContentItemId"] = taxonomyId,
                    ["TermContentItemIds"] = new JsonArray(ReferenceId.For("article-category", row["category"])),
                },
            },
        });

        article["Published"] = row["readers"] != "Draft";

        return article;
    }

    private static IEnumerable<(DateTime Time, Func<IServiceProvider, Task> Step)> GetHistory(ReferenceTables tables)
    {
        foreach (var row in tables["tickets"])
        {
            yield return (row.Time("createdAt").Value, services => CreateTicketAsync(services, tables, row));
        }

        foreach (var row in tables["ticket-events"])
        {
            yield return (row.Time("at").Value, services => ApplyAsync(services, tables, row));
        }

        foreach (var row in tables["visits"])
        {
            yield return (row.Time("bookedAt").Value, services => BookAsync(services, tables, row));

            if (row.Time("statusAt") is { } changedAt)
            {
                yield return (changedAt, services => ChangeVisitAsync(services, row));
            }
        }
    }

    private static async Task CreateTicketAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var desk = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync()).Single(desk => desk.Name == tables.Find("ticket-desks", row["desk"])["name"]);
        var priority = (await services.GetRequiredService<ICatalog<TicketPriority>>().GetAllAsync()).Single(priority => priority.Name == tables.Find("service-targets", row["priority"])["name"]);
        var requester = tables.Find(row["requesterKind"], row["requester"]);
        var ticket = await services.GetRequiredService<IContentManager>().NewAsync(TicketsConstants.DefaultContentType);

        ticket.ContentItemId = ReferenceId.For("ticket", row.Key);

        Check(row, (await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Ticket = ticket,
            Subject = row["subject"],
            Body = row["body"],
            DeskId = desk.ItemId,
            PriorityId = priority.ItemId,
            Requester = row["requesterKind"] switch
            {
                "contacts" => new PartyRef(PartyKinds.Contact, ReferenceId.For("contact", requester.Key)),
                "customers" => new PartyRef(PartyKinds.Customer, ReferenceId.For("customer", requester.Key)),
                _ => requester["userName"] is { } userName ? new PartyRef(PartyKinds.User, ReferenceId.For("user", userName)) : default,
            },
            RequesterContact = new() { Name = GetName(requester), Email = requester["email"] },
            AccountId = row["requesterKind"] == "contacts" ? ReferenceId.For("account", requester["account"]) : null,
            AssigneeId = row["assignee"] is { } assignee ? GetUserId(tables, assignee) : null,
            Channel = row["channel"],
        })).Errors);
    }

    private static async Task ApplyAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var tickets = services.GetRequiredService<ITicketService>();
        var ticket = tables.Find("tickets", row["ticket"]);
        var ticketId = ReferenceId.For("ticket", ticket.Key);

        switch (row["kind"])
        {
            case "Reply" or "Note":
                Check(row, (await tickets.ReplyAsync(ticketId, new TicketReply
                {
                    Body = row["text"],
                    IsInternal = row["kind"] == "Note",
                    Author = new PartyRef(PartyKinds.User, GetUserId(tables, row["by"])),
                    AuthorName = GetStaffName(tables, row["by"]),
                    Channel = ticket["channel"],
                    Actor = GetActor(tables, row["by"]),
                })).Errors);
                break;

            case "Customer":
                Check(row, (await tickets.ReplyAsync(ticketId, new TicketReply
                {
                    Body = row["text"],
                    FromRequester = true,
                    AuthorName = GetName(tables.Find(ticket["requesterKind"], row["by"])),
                    Channel = ticket["channel"],
                })).Errors);
                break;

            case "Wait":
                await MoveAsync(TicketStatusCategory.Pending);
                break;

            case "Hold":
                await MoveAsync(TicketStatusCategory.OnHold);
                break;

            case "Solve":
                await MoveAsync(TicketStatusCategory.Solved);
                break;

            case "Close":
                await MoveAsync(TicketStatusCategory.Closed);
                break;

            case var kind when kind.StartsWith("Priority:", StringComparison.Ordinal):
                var name = tables.Find("service-targets", kind["Priority:".Length..])["name"];
                var priority = (await services.GetRequiredService<ICatalog<TicketPriority>>().GetAllAsync()).Single(priority => priority.Name == name);

                Check(row, (await tickets.UpdateAsync(ticketId, new TicketUpdate { PriorityId = priority.ItemId, Reason = row["text"] }, GetActor(tables, row["by"]))).Errors);
                break;

            default:
                throw new InvalidOperationException($"The layer has no event '{row["kind"]}' of a ticket.");
        }

        async Task MoveAsync(TicketStatusCategory category)
        {
            var status = (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync()).Single(status => status.Category == category);

            Check(row, (await tickets.UpdateAsync(ticketId, new TicketUpdate { StatusId = status.ItemId, Reason = row["text"] }, GetActor(tables, row["by"]))).Errors);
        }
    }

    private static async Task BookAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var contact = tables.Find("contacts", row["contact"]);
        var result = await services.GetRequiredService<IAppointmentService>().BookAsync(new AppointmentRequest
        {
            AppointmentTypeId = ReferenceId.For("appointment-type", row["type"]),
            ResourceId = ReferenceId.For("technician", row["technician"]),
            StartUtc = ReferenceSeedContext.ToUtc(row.Time("startsAt").Value),
            CustomerName = GetName(contact),
            CustomerEmail = contact["email"],
            CustomerPhone = contact["phone"],
            Notes = $"{tables.Find("accounts", contact["account"])["name"]}{(row["status"] == "Cancelled" || row["note"] is null ? null : $". {row["note"]}")}",
            TimeZoneId = ReferenceCompanyOptions.TimeZone,
        });

        Check(row, result.Errors);
    }

    private static async Task ChangeVisitAsync(IServiceProvider services, ReferenceRow row)
    {
        var startUtc = ReferenceSeedContext.ToUtc(row.Time("startsAt").Value);
        var technician = ReferenceId.For("technician", row["technician"]);
        var appointments = services.GetRequiredService<IAppointmentService>();
        var found = (await services.ReadDocumentsAsync<Appointment>(SchedulingConstants.CollectionName)).Single(appointment => appointment.StartUtc == startUtc && appointment.ResourceIds.Contains(technician));
        var appointment = await appointments.FindByIdAsync(found.ItemId);

        Check(row, (row["status"] == "Cancelled"
            ? await appointments.CancelAsync(appointment, row["note"])
            : await appointments.CompleteAsync(appointment, noShow: row["status"] == "NoShow")).Errors);
    }

    private static TicketActor GetActor(ReferenceTables tables, string staff)
        => TicketActor.User(GetUserId(tables, staff), GetStaffName(tables, staff));

    private static string GetUserId(ReferenceTables tables, string staff)
        => ReferenceId.For("user", tables.Find("staff", staff)["userName"]);

    private static string GetStaffName(ReferenceTables tables, string staff)
        => GetName(tables.Find("staff", staff));

    private static string GetName(ReferenceRow person)
        => person.Values.GetValueOrDefault("companyName") is { Length: > 0 } company ? company : $"{person["firstName"]} {person["lastName"]}";

    private static string Format(DateOnly day)
        => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string FormatLocal(DateTime time)
        => time.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

    private static void Check(ReferenceRow row, IEnumerable<string> errors)
    {
        if (errors.Any())
        {
            throw new InvalidOperationException($"The row '{row.Key}' could not be written: {string.Join(" ", errors)}");
        }
    }
}
