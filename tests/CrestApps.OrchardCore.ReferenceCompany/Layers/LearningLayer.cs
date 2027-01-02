using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Programs;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.ReferenceCompany.Layers;

/// <summary>
/// Training: six courses, who has to take them by when, how far everyone is, and the certificates people hold. Only people
/// with a login can take a course, so the warehouse has certificates and no courses.
/// </summary>
internal sealed class LearningLayer : ReferenceLayer
{
    public override string Name => ReferenceLayers.Learning;

    public override IReadOnlyList<string> Requires => [ReferenceLayers.Core];

    public override IReadOnlyList<string> Features =>
    [
        SkillsConstants.Features.Skills,
        LearningConstants.Features.Learning,
        LearningConstants.Features.LearnerPages,
        ProgramsConstants.Features.Paths,
        ProgramsConstants.Features.RequiredLearning,
        ProgramsConstants.Features.TeamLearning,
    ];

    public override async Task SeedAsync(ReferenceSeedContext context)
    {
        var tables = context.Tables;

        context.MoveTo(tables["certificates"].Min(row => row.Time("recordedAt").Value).AddDays(-1));

        await context.RunStepsAsync(
            new JsonObject
            {
                ["name"] = SkillsConstants.RecipeStepName,
                ["Certifications"] = ReferenceSeedContext.Array(tables["certifications"].Select(row => new JsonObject
                {
                    ["itemId"] = ReferenceId.For("certification", row.Key),
                    ["name"] = row["name"],
                    ["issuer"] = row["issuer"],
                    ["validityMonths"] = row.Integer("validityMonths"),
                    ["reminderDays"] = new JsonArray(60, 30),
                    ["enabled"] = true,
                })),
            },
            new JsonObject
            {
                ["name"] = "Content",
                ["data"] = ReferenceSeedContext.Array(tables["courses"].SelectMany(CreateCourse)),
            });

        foreach (var (time, step) in GetHistory(tables).OrderBy(entry => entry.Time))
        {
            context.MoveTo(time);
            await context.InTenantAsync(step);
        }

        // What the site does every night, so that what is over says so.
        context.MoveTo(context.Options.Moment.Date.AddHours(6));

        foreach (var task in new[] { "SkillsDailyBackgroundTask", "RequiredLearningBackgroundTask" })
        {
            await context.InTenantAsync(services => services.GetServices<IBackgroundTask>().Single(candidate => candidate.GetType().Name == task).DoWorkAsync(services, CancellationToken.None));
        }

        context.MoveTo(context.Options.Moment);
    }

    public override async Task ReadStateAsync(IServiceProvider services, CompanyState state)
    {
        foreach (var course in await services.ReadContentAsync(LearningConstants.ContentTypes.Course))
        {
            state.Add("courses", course.ContentItemId, new { course.DisplayText, Course = course.Json("CoursePart"), Outline = course.Json("CourseOutlinePart") });
        }

        foreach (var enrollment in await services.ReadDocumentsAsync<Enrollment>(LearningConstants.CollectionName))
        {
            state.Add("enrollments", $"{enrollment.UserId}:{enrollment.CourseId}:{enrollment.Cycle}", new
            {
                enrollment.UserId,
                enrollment.CourseId,
                Status = enrollment.Status.ToString(),
                enrollment.StartedUtc,
                enrollment.DueUtc,
                enrollment.CompletedUtc,
                enrollment.ProgressPercent,
                Sources = enrollment.Grants.Select(grant => grant.Source),
            }, enrollment.ItemId);
        }

        foreach (var requirement in await services.GetRequiredService<IRequiredLearningService>().ListAsync())
        {
            state.Add("learningRequirements", requirement.ItemId, new
            {
                requirement.Name,
                requirement.Enabled,
                requirement.TargetKind,
                requirement.TargetId,
                requirement.UserIds,
                DueRule = requirement.DueRule.ToString(),
                requirement.DueDate,
                requirement.DueDays,
                requirement.ReminderDays,
            });
        }

        foreach (var assignment in await services.ReadDocumentsAsync<RequiredLearningAssignment>(ProgramsConstants.CollectionName))
        {
            state.Add("requiredLearning", $"{assignment.RequirementId}:{assignment.UserId}", new
            {
                assignment.UserId,
                assignment.RequirementId,
                State = assignment.State.ToString(),
                assignment.RequiredUtc,
                assignment.DueUtc,
                assignment.CompletedUtc,
                Exemption = assignment.Exemption?.Reason,
            }, assignment.ItemId);
        }

        foreach (var certificate in await services.ReadDocumentsAsync<CertificationRecord>(SkillsConstants.CollectionName))
        {
            state.Add("certificates", certificate.ItemId, new
            {
                certificate.SubjectKind,
                certificate.SubjectId,
                certificate.CertificationId,
                certificate.Number,
                certificate.IssuedOn,
                certificate.ExpiresOn,
                Status = certificate.Status.ToString(),
                certificate.PreviousRecordId,
                certificate.RenewedByRecordId,
                certificate.RevokedReason,
            });
        }
    }

    private static IEnumerable<JsonObject> CreateCourse(ReferenceRow row)
    {
        var courseId = ReferenceId.For("course", row.Key);
        var lessons = row.List("lessons").Select((title, index) => CreateItem(row.Key, courseId, index + 1, LearningConstants.ContentTypes.PageLesson, title, new JsonObject
        {
            ["HtmlBodyPart"] = new JsonObject { ["Html"] = $"<p>{title}.</p>" },
            [LearningConstants.ContentParts.CourseItem] = new JsonObject { ["Kind"] = LearningConstants.CourseItemKinds.Page, ["CompletionMode"] = CompletionModes.MarkedDone },
        })).ToList();

        if (row["statement"] is { } statement)
        {
            lessons.Add(CreateItem(row.Key, courseId, lessons.Count + 1, LearningConstants.ContentTypes.Acknowledgement, "Your word on it", new JsonObject
            {
                [LearningConstants.ContentParts.Acknowledgement] = new JsonObject { ["Statement"] = statement },
                [LearningConstants.ContentParts.CourseItem] = new JsonObject { ["Kind"] = LearningConstants.CourseItemKinds.Acknowledgement, ["CompletionMode"] = CompletionModes.Acknowledged },
            }));
        }

        yield return CoreLayer.CreateContent("course", row.Key, LearningConstants.ContentTypes.Course, row["title"], new JsonObject
        {
            ["TitlePart"] = new JsonObject { ["Title"] = row["title"] },
            ["HtmlBodyPart"] = new JsonObject { ["Html"] = $"<p>{row["summary"]}</p>" },
            [LearningConstants.ContentParts.Course] = new JsonObject { ["Summary"] = row["summary"], ["EstimatedMinutes"] = row.Integer("minutes"), ["EnrollmentMode"] = nameof(EnrollmentMode.Closed) },
            [LearningConstants.ContentParts.CourseOutline] = new JsonObject
            {
                ["Sections"] = new JsonArray(new JsonObject
                {
                    ["Id"] = "lessons",
                    ["Title"] = "Lessons",
                    ["Items"] = ReferenceSeedContext.Array(lessons.Select(lesson => new JsonObject { ["ContentItemId"] = lesson["ContentItemId"].DeepClone(), ["Required"] = true })),
                }),
            },
        });

        foreach (var lesson in lessons)
        {
            yield return lesson;
        }
    }

    private static JsonObject CreateItem(string course, string courseId, int number, string contentType, string title, JsonObject parts)
    {
        parts["TitlePart"] = new JsonObject { ["Title"] = title };
        parts["ContainedPart"] = new JsonObject { ["ListContentItemId"] = courseId, ["ListContentType"] = LearningConstants.ContentTypes.Course, ["Order"] = number };

        return CoreLayer.CreateContent("lesson", $"{course}-{number}", contentType, title, parts);
    }

    private static IEnumerable<(DateTime Time, Func<IServiceProvider, Task> Step)> GetHistory(ReferenceTables tables)
    {
        foreach (var row in tables["certificates"])
        {
            yield return (row.Time("recordedAt").Value, services => RecordCertificateAsync(services, tables, row));

            if (row.Time("checkedAt") is { } checkedAt)
            {
                yield return (checkedAt, services => CheckCertificateAsync(services, row));
            }

            if (row.Time("revokedAt") is { } revokedAt)
            {
                yield return (revokedAt, async services => Check(row, (await services.GetRequiredService<ICertificationRecordService>().RevokeAsync(ReferenceId.For("certificate", row.Key), "hannah.okafor", "No longer works here.")).Errors));
            }
        }

        foreach (var row in tables["learning-requirements"])
        {
            yield return (row.Time("startedAt").Value, services => RequireAsync(services, tables, row));
        }

        foreach (var row in tables["enrollments"])
        {
            yield return (row.Time("enrolledAt").Value, services => EnrollAsync(services, tables, row));
        }

        foreach (var row in tables["learning-progress"])
        {
            yield return (row.Time("at").Value, services => LearnAsync(services, tables, row));
        }

        foreach (var row in tables["learning-exemptions"])
        {
            yield return (row.Time("at").Value, services => ExemptAsync(services, tables, row));
        }
    }

    private static async Task RecordCertificateAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var records = services.GetRequiredService<ICertificationRecordService>();
        var staff = tables.Find("staff", row["staff"]);
        var subject = staff["userName"] is { } userName ? SkillSubject.User(ReferenceId.For("user", userName)) : SkillSubject.Staff(ReferenceId.For("staff", staff.Key));
        var id = ReferenceId.For("certificate", row.Key);

        Check(row, (await records.SaveAsync(new CertificationRecord
        {
            ItemId = id,
            SubjectKind = subject.Kind,
            SubjectId = subject.Id,
            SubjectName = $"{staff["firstName"]} {staff["lastName"]}",
            CertificationId = ReferenceId.For("certification", row["certification"]),
            Number = row["number"],
            IssuedOn = row.Date("issuedOn"),
            ExpiresOn = row.Date("expiresOn"),
            PreviousRecordId = row["renews"] is { } previous ? ReferenceId.For("certificate", previous) : null,
            Status = CertificationStatus.Pending,
        }, "hannah.okafor")).Errors);
    }

    private static async Task CheckCertificateAsync(IServiceProvider services, ReferenceRow row)
    {
        var records = services.GetRequiredService<ICertificationRecordService>();
        var id = ReferenceId.For("certificate", row.Key);

        Check(row, (await records.VerifyAsync(id, "hannah.okafor")).Errors);

        if (row["renews"] is { } renewed)
        {
            var older = await records.FindByIdAsync(ReferenceId.For("certificate", renewed));
            older.RenewedByRecordId = id;
            Check(row, (await records.SaveAsync(older, "hannah.okafor")).Errors);
        }
    }

    private static async Task RequireAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var requirements = services.GetRequiredService<IRequiredLearningService>();
        var requirement = new LearningRequirement
        {
            ItemId = ReferenceId.For("learning-requirement", row.Key),
            Name = row["name"],
            TargetKind = row["course"] is null ? ProgramsConstants.TargetKinds.CertificationHeld : ProgramsConstants.TargetKinds.Course,
            TargetId = row["course"] is { } course ? ReferenceId.For("course", course) : ReferenceId.For("certification", row["certification"]),
            UserIds = [.. row.List("people").Select(person => GetUserId(tables, person))],
            DueRule = Enum.Parse<RequiredLearningDueRule>(row["dueRule"]),
            DueDate = row.Date("dueDate"),
            DueDays = row["dueDays"] is null ? 0 : row.Integer("dueDays"),
            ReminderDays = [.. row.List("reminderDays").Select(int.Parse)],
        };

        Check(row, await requirements.SaveAsync(requirement));
        await requirements.RunAsync(requirement.ItemId, "hannah.okafor");
    }

    private static async Task EnrollAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var result = await services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest
        {
            UserId = GetUserId(tables, row["person"]),
            CourseId = ReferenceId.For("course", row["course"]),
            Source = LearningConstants.EnrollmentSources.Manual,
            DueUtc = ReferenceSeedContext.ToUtc(row.Date("dueDate").Value.ToDateTime(new TimeOnly(23, 59, 59))),
            Actor = tables.Find("staff", row["by"])["userName"],
        });

        Check(row, result.Succeeded ? [] : [result.ErrorCode]);
    }

    private static async Task LearnAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var userId = GetUserId(tables, row["person"]);
        var courseId = ReferenceId.For("course", row["course"]);
        var course = tables.Find("courses", row["course"]);
        var lessons = course.List("lessons").Count;
        var items = lessons + (course["statement"] is null ? 0 : 1);
        var done = row["lessons"] == "all" ? items : row.Integer("lessons");

        for (var number = 1; number <= done; number++)
        {
            var enrollment = await services.GetRequiredService<IEnrollmentStore>().FindOpenAsync(userId, courseId, null);
            var itemId = ReferenceId.For("lesson", $"{row["course"]}-{number}");
            var progress = services.GetRequiredService<ILearnerProgressService>();
            var update = number > lessons ? await progress.AcknowledgeAsync(enrollment, itemId) : await progress.MarkDoneAsync(enrollment, itemId);

            Check(row, update.RefusedReason is null ? [] : [update.RefusedReason]);

            if (number == items && !update.CourseCompleted)
            {
                throw new InvalidOperationException($"The row '{row.Key}' did not complete the course.");
            }
        }
    }

    private static async Task ExemptAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var requirements = services.GetRequiredService<IRequiredLearningService>();
        var requirementId = ReferenceId.For("learning-requirement", row["requirement"]);
        var assignment = (await requirements.ListForUsersAsync([GetUserId(tables, row["person"])])).Single(candidate => candidate.RequirementId == requirementId);

        var exempted = await requirements.ExemptAsync(assignment.ItemId, new RequiredLearningExemption { Reason = row["reason"], GrantedBy = tables.Find("staff", row["by"])["userName"] });

        Check(row, exempted is null ? ["There is nothing left to do that the person could be let off."] : []);
    }

    private static string GetUserId(ReferenceTables tables, string staff)
        => ReferenceId.For("user", tables.Find("staff", staff)["userName"]);

    private static void Check(ReferenceRow row, IEnumerable<object> errors)
    {
        var messages = errors.Select(error => error?.ToString()).ToList();

        if (messages.Count > 0)
        {
            throw new InvalidOperationException($"The row '{row.Key}' was refused: {string.Join(' ', messages)}");
        }
    }
}
