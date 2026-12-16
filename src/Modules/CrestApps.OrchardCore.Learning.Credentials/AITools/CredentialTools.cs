using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Credentials.Core.OpenBadges;
using CrestApps.OrchardCore.Learning.Credentials.Core.Services;
using CrestApps.OrchardCore.Learning.Credentials.Models;
using CrestApps.OrchardCore.Learning.Credentials.Services;
using CrestApps.OrchardCore.Learning.Credentials.ViewModels;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Learning.Credentials.AITools;

/// <summary>
/// The base of the digital credential AI tools: it finds a credential definition by its id or title and an enrollment by
/// its id or number, and describes an award without its signed credential or token.
/// </summary>
internal abstract class CredentialToolBase : LearningToolBase
{
    /// <summary>
    /// Finds a published credential definition by its id or its exact title.
    /// </summary>
    protected static async Task<CredentialDefinition> FindDefinitionAsync(IServiceProvider services, string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var definitions = await services.GetRequiredService<ICredentialDefinitionCatalog>().ListAsync(cancellationToken);
        var byTitle = definitions.Where(definition => string.Equals(definition.Title, text, StringComparison.OrdinalIgnoreCase)).ToArray();

        return definitions.FirstOrDefault(definition => definition.DefinitionId == text) ?? (byTitle.Length == 1 ? byTitle[0] : null);
    }

    /// <summary>
    /// Finds an enrollment by its id or its number.
    /// </summary>
    protected static async Task<Enrollment> FindEnrollmentAsync(IServiceProvider services, string idOrNumber, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idOrNumber))
        {
            return null;
        }

        var store = services.GetRequiredService<IEnrollmentStore>();

        if (await store.FindByIdAsync(idOrNumber, cancellationToken) is { } enrollment)
        {
            return enrollment;
        }

        var (_, items) = await store.PageAsync(new EnrollmentQuery { Number = idOrNumber }, 1, 1, cancellationToken);

        return items.Count > 0 ? items[0] : null;
    }

    /// <summary>
    /// Describes an award: never its signed credential or its token.
    /// </summary>
    protected static async Task<object> DescribeAsync(IServiceProvider services, CredentialAward award, bool full, CancellationToken cancellationToken)
    {
        var recipients = services.GetRequiredService<CredentialRecipientResolver>();
        var issuer = await services.GetRequiredService<CredentialIssuerContext>().GetAsync();

        return new
        {
            id = award.ItemId,
            credential = award.Achievement?.Name,
            definitionId = award.DefinitionId,
            recipient = await recipients.GetDisplayNameAsync(award.RecipientUserId),
            status = award.GetStatus(services.GetRequiredService<IClock>().UtcNow).ToString(),
            rule = award.RuleKind,
            issued = await LocalAsync(services, award.IssuedUtc),
            expires = await LocalAsync(services, award.ExpiresUtc),
            revoked = await LocalAsync(services, award.RevokedUtc),
            awardedBy = full ? await recipients.GetDisplayNameAsync(award.AwardedBy) : null,
            awardReason = full ? award.AwardReason : null,
            revokedBy = full ? await recipients.GetDisplayNameAsync(award.RevokedBy) : null,
            revokedReason = full ? award.RevokedReason : null,
            showsName = award.ShowName,
            verifyLink = issuer is null || string.IsNullOrEmpty(award.PublicId) ? null : CredentialUrls.Verify(issuer.BaseUrl, award.PublicId),
        };
    }
}

/// <summary>
/// Lists credential awards as the Credential awards page does, with
/// <see cref="LearningCredentialsPermissions.ViewCredentialAwards"/>.
/// </summary>
internal sealed class ListCredentialAwardsTool : CredentialToolBase
{
    public const string TheName = "listCredentialAwards";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists digital credential awards, newest first, filtered by the recipient's user name, the credential, the status (active, expired, revoked) and the days of issue.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "person": { "type": "string", "description": "Optional. The recipient's user name." },
            "credential": { "type": "string", "description": "Optional. The credential definition's id or title." },
            "status": { "type": "string", "enum": ["active", "expired", "revoked"], "description": "Optional. One status." },
            "from": { "type": "string", "description": "Optional. Issued on or after this day, yyyy-MM-dd in the user's time zone." },
            "to": { "type": "string", "description": "Optional. Issued on or before this day, yyyy-MM-dd in the user's time zone." },
            "page": { "type": "integer", "description": "Optional. The page, from 1." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningCredentialsPermissions.ViewCredentialAwards;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var definitionText = Read(arguments, "credential");
        var definition = definitionText is null ? null : await FindDefinitionAsync(services, definitionText, cancellationToken);

        if (definitionText is not null && definition is null)
        {
            return $"Nothing was listed: no single published credential is '{definitionText}'.";
        }

        var (filter, nothingMatches) = await services.GetRequiredService<CredentialAwardsAdmin>().CreateFilterAsync(new CredentialAwardListOptions
        {
            Search = Read(arguments, "person"),
            Definition = definition?.DefinitionId,
            Status = Read(arguments, "status")?.ToLowerInvariant(),
            From = Read(arguments, "from"),
            To = Read(arguments, "to"),
        });

        const int pageSize = 20;
        var page = Math.Max(1, ReadInt(arguments, "page") ?? 1);

        if (nothingMatches)
        {
            return "No award matches: no user has this user name.";
        }

        var (count, items) = await services.GetRequiredService<CredentialAwardStore>().PageForAdminAsync(filter, services.GetRequiredService<IClock>().UtcNow, (page - 1) * pageSize, pageSize, cancellationToken);
        var awards = new List<object>();

        foreach (var award in items)
        {
            awards.Add(await DescribeAsync(services, award, full: false, cancellationToken));
        }

        return Json(new
        {
            total = count,
            page,
            truncated = page * pageSize < count,
            timeZone = await TimeZoneAsync(services),
            awards,
        });
    }
}

/// <summary>
/// Reads one credential award as its page does, with <see cref="LearningCredentialsPermissions.ViewCredentialAwards"/>:
/// the recipient, the achievement, the rule that gave it, the dates, the status, whether its signature checks and the
/// verification link. Never the signed credential or its token.
/// </summary>
internal sealed class GetCredentialAwardTool : CredentialToolBase
{
    public const string TheName = "getCredentialAward";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Reads one credential award: recipient, credential, the rule that gave it, who awarded it and why, issue day, expiry, status, revocation, whether its signature checks, and the public verification link.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "awardId": { "type": "string", "description": "The award's id (listCredentialAwards returns it)." }
          },
          "required": ["awardId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningCredentialsPermissions.ViewCredentialAwards;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var award = await services.GetRequiredService<ICredentialAwardService>().FindByIdAsync(Read(arguments, "awardId"), cancellationToken);

        if (award is null)
        {
            return "Nothing was found: no credential award has this id.";
        }

        var verification = await services.GetRequiredService<CredentialVerifier>().VerifyAsync(award, cancellationToken);

        return Json(new
        {
            award = await DescribeAsync(services, award, full: true, cancellationToken),
            description = award.Achievement?.Description,
            criteria = award.Achievement?.Criteria,
            achievementType = award.Achievement?.AchievementType,
            verification = verification.Outcome.ToString(),
            signatureValid = verification.SignatureValid,
            timeZone = await TimeZoneAsync(services),
        });
    }
}

/// <summary>
/// Awards a credential by hand, as the Award credential page does with
/// <see cref="LearningCredentialsPermissions.AwardCredentials"/>: signed, verifiable in public, the learner notified.
/// </summary>
internal sealed class AwardCredentialTool : CredentialToolBase
{
    public const string TheName = "awardCredential";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Awards a digital credential by hand to a person, with a reason. The credential is signed, can be verified in public, and the person is notified. A person who already holds a valid award of it gets no second one.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "credential": { "type": "string", "description": "The credential definition's id or title." },
            "person": { "type": "string", "description": "The recipient's user name, e-mail or user id." },
            "reason": { "type": "string", "description": "Why it is awarded; kept with the award." }
          },
          "required": ["credential", "person", "reason"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningCredentialsPermissions.AwardCredentials;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var definition = await FindDefinitionAsync(services, Read(arguments, "credential"), cancellationToken);

        if (definition is null)
        {
            return "Nothing was awarded: no single published credential has this id or title.";
        }

        var person = await FindPersonAsync(services, Read(arguments, "person"), cancellationToken);

        if (person is null)
        {
            return "Nothing was awarded: no single person has this user name, e-mail or id.";
        }

        var result = await services.GetRequiredService<ICredentialAwardService>().AwardAsync(new CredentialAwardRequest
        {
            DefinitionId = definition.DefinitionId,
            UserId = person.UserId,
            RuleKind = CredentialsConstants.RuleKinds.Manual,
            Actor = UserIdOf(user),
            Reason = Read(arguments, "reason"),
        }, cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was awarded: " + services.GetRequiredService<CredentialAwardsAdmin>().Refusal(result.ErrorCode).Value;
        }

        return Json(new
        {
            message = result.Created
                ? "The credential was awarded."
                : "The person already holds a valid award of this credential, so no second one was made.",
            award = await DescribeAsync(services, result.Award, full: false, cancellationToken),
        });
    }
}

/// <summary>
/// Revokes a credential award with a reason, as the award's Revoke page does with
/// <see cref="LearningCredentialsPermissions.AwardCredentials"/>; or, given a completed enrollment under review, the
/// credential its completion earned, as the review card's action does with
/// <see cref="LearningPermissions.ManageEnrollments"/> on the enrollment.
/// </summary>
internal sealed class RevokeCredentialAwardTool : CredentialToolBase
{
    public const string TheName = "revokeCredentialAward";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Revokes a digital credential award with a reason: the public status list and verification page show it at once and the learner is notified. Given an enrollmentId of a completed enrollment under review, it revokes the credential that enrollment's completion earned (the review's action), which needs only to manage the enrollment.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "awardId": { "type": "string", "description": "The award's id. Optional with enrollmentId when the enrollment earned one credential." },
            "enrollmentId": { "type": "string", "description": "Optional. The id or number of a completed enrollment under review, to revoke the credential its completion earned." },
            "reason": { "type": "string", "description": "Why it is revoked. Without an enrollmentId it is required; with one, the reason names the review." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var admin = services.GetRequiredService<CredentialAwardsAdmin>();
        var awards = services.GetRequiredService<ICredentialAwardService>();
        var awardId = Read(arguments, "awardId");

        if (Read(arguments, "enrollmentId") is { } enrollmentId)
        {
            var enrollment = await FindEnrollmentAsync(services, enrollmentId, cancellationToken);

            if (enrollment is null || !await IsAllowedAsync(services, user, LearningPermissions.ManageEnrollments, enrollment))
            {
                return "Nothing was revoked: no enrollment the user may manage has this id or number.";
            }

            if (!enrollment.NeedsReview)
            {
                return "Nothing was revoked: the enrollment is not under review.";
            }

            if (awardId is null)
            {
                var earned = await services.GetRequiredService<CredentialSourceRevoker>().ListActiveAsync(CredentialsConstants.RuleKinds.CourseCompleted, enrollment.ItemId, cancellationToken);

                if (earned.Count != 1)
                {
                    return earned.Count == 0
                        ? "Nothing was revoked: no active credential was earned by this enrollment."
                        : Json(new
                        {
                            message = "Nothing was revoked: this enrollment earned more than one credential. Call again with the awardId of one.",
                            awards = earned.Select(award => new { id = award.ItemId, credential = award.Achievement?.Name }),
                        });
                }

                awardId = earned[0].ItemId;
            }

            var reviewed = await admin.FindReviewAwardAsync(user, enrollment, awardId, cancellationToken);

            if (reviewed is null)
            {
                return "Nothing was revoked: this award was not earned by this enrollment's completion.";
            }

            var fromReview = await admin.RevokeFromReviewAsync(enrollment, reviewed, UserIdOf(user), cancellationToken);

            return fromReview.Succeeded
                ? Json(new
                {
                    message = "The credential is revoked. Clear the review with clearEnrollmentReview when you have recorded your decision.",
                    award = await DescribeAsync(services, fromReview.Award ?? reviewed, full: false, cancellationToken),
                })
                : "Nothing was revoked: " + admin.Refusal(fromReview.ErrorCode).Value;
        }

        if (!await IsAllowedAsync(services, user, LearningCredentialsPermissions.AwardCredentials))
        {
            return Denied(LearningCredentialsPermissions.AwardCredentials);
        }

        if (awardId is null || await awards.FindByIdAsync(awardId, cancellationToken) is not { } found)
        {
            return "Nothing was revoked: no credential award has this id.";
        }

        var reason = Read(arguments, "reason");

        if (reason is null)
        {
            return "Nothing was revoked: " + admin.Refusal(CredentialAwardErrors.ReasonRequired).Value;
        }

        var result = await awards.RevokeAsync(found.ItemId, UserIdOf(user), reason, cancellationToken);

        return result.Succeeded
            ? Json(new
            {
                message = "The credential was revoked. Its verification page and the status list show it now.",
                award = await DescribeAsync(services, result.Award ?? found, full: false, cancellationToken),
            })
            : "Nothing was revoked: " + admin.Refusal(result.ErrorCode).Value;
    }
}

/// <summary>
/// Verifies a credential from its public code, as the public verification page does: anyone may, signed in or not, and
/// it shows no more than that page (the recipient's name only when they chose to show it).
/// </summary>
internal sealed class VerifyCredentialTool : CredentialToolBase
{
    public const string TheName = "verifyCredential";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Verifies a digital credential from the code in its public verification link (or the link itself): whether it is valid, expired or revoked and whether its signature checks, what it states, who issued it, when, and the recipient's name only when they chose to show it. Works for visitors too.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "code": { "type": "string", "description": "The public code of the credential, or its verification link." }
          },
          "required": ["code"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override bool AllowsAnonymous => true;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var code = Read(arguments, "code");

        // A pasted link carries the code as its last segment.
        if (code is not null && code.Contains('/', StringComparison.Ordinal))
        {
            code = code.TrimEnd('/').Split('/')[^1].Split('?', '#')[0];
        }

        var (model, found) = await services.GetRequiredService<CredentialVerificationPage>().BuildAsync(code, cancellationToken);

        if (!found)
        {
            return "Nothing was found: no credential has this code. Check the code or the link.";
        }

        return Json(new
        {
            outcome = model.Outcome.ToString(),
            signatureValid = model.SignatureValid,
            erased = model.Erased,
            credential = model.AchievementName,
            description = model.AchievementDescription,
            criteria = model.Criteria,
            achievementType = model.AchievementType,
            issuer = model.IssuerName,
            recipient = model.RecipientName,
            issued = await LocalAsync(services, model.IssuedUtc),
            validUntil = await LocalAsync(services, model.ValidUntilUtc),
            revoked = await LocalAsync(services, model.RevokedUtc),
            timeZone = await TimeZoneAsync(services),
        });
    }
}

/// <summary>
/// Creates or changes a credential definition (the content item that states what a credential certifies and the rules
/// that award it) through the rules of its editor, with <see cref="LearningCredentialsPermissions.ManageCredentialDefinitions"/>,
/// and publishes it. Signing keys are never touched.
/// </summary>
internal sealed class SaveCredentialDefinitionTool : CredentialToolBase
{
    public const string TheName = "saveCredentialDefinition";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Creates or changes a digital credential definition and publishes it, unless it has other unpublished changes, when the change stays in its draft: the title, description, criteria, achievement type, tags, validity in months, the Skills skill or certification it stands for, the rules that award it (a course completed, a learning path completed, a certification issued, a quiz passed) and alignments to outside frameworks. Values left out keep what the definition has; a list given replaces that list.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "definitionId": { "type": "string", "description": "Optional. The definition to change; leave out to create one." },
            "title": { "type": "string", "description": "The credential's name. Required to create one." },
            "description": { "type": "string", "description": "What the credential states." },
            "criteria": { "type": "string", "description": "What a person did to earn it." },
            "achievementType": { "type": "string", "enum": ["Badge", "Certificate", "CertificateOfCompletion", "Certification", "Course", "Competency", "LearningProgram", "MicroCredential", "Award", "Achievement", "License", "Membership"] },
            "tags": { "type": "array", "items": { "type": "string" }, "description": "Optional. At most 20 tags." },
            "validityMonths": { "type": "integer", "description": "Optional. How many months an award stays valid, 1 to 1200; 0 means it does not expire." },
            "skillId": { "type": "string", "description": "Optional. The Skills skill it stands for." },
            "certificationId": { "type": "string", "description": "Optional. The Skills certification it stands for." },
            "rules": {
              "type": "array",
              "description": "Optional. What awards it automatically; replaces the rules.",
              "items": {
                "type": "object",
                "properties": {
                  "kind": { "type": "string", "description": "CourseCompleted, LearningPathCompleted, CertificationIssued or QuizPassed." },
                  "target": { "type": "string", "description": "The course, path, certification or quiz, by id or exact title." }
                },
                "required": ["kind", "target"],
                "additionalProperties": false
              }
            },
            "alignments": {
              "type": "array",
              "description": "Optional. Outside frameworks it aligns to; replaces them.",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "url": { "type": "string", "description": "An http or https address." },
                  "framework": { "type": "string" },
                  "code": { "type": "string" },
                  "type": { "type": "string" }
                },
                "required": ["name", "url"],
                "additionalProperties": false
              }
            }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningCredentialsPermissions.ManageCredentialDefinitions;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var editor = services.GetRequiredService<CredentialDefinitionEditor>();
        var id = Read(arguments, "definitionId");
        var title = Read(arguments, "title");
        ContentItem latest = null;

        if (id is null)
        {
            if (title is null)
            {
                return "Nothing was saved: a new credential needs a title.";
            }
        }
        else
        {
            latest = await contentManager.GetAsync(id, VersionOptions.Latest);

            if (latest is null || latest.ContentType != CredentialsConstants.ContentTypes.CredentialDefinition)
            {
                return $"Nothing was saved: no credential definition has the id '{id}'.";
            }
        }

        var model = CredentialDefinitionEditor.ToModel(latest is not null && latest.TryGet<CredentialDefinitionPart>(out var stored) ? stored : null);
        var problems = new List<string>();

        model.Description = Read(arguments, "description") ?? model.Description;
        model.Criteria = Read(arguments, "criteria") ?? model.Criteria;
        model.AchievementType = Read(arguments, "achievementType") ?? model.AchievementType;
        model.SkillId = Read(arguments, "skillId") ?? model.SkillId;
        model.CertificationId = Read(arguments, "certificationId") ?? model.CertificationId;

        if (ReadList(arguments, "tags") is { } tags)
        {
            model.Tags = string.Join(", ", tags);
        }

        if (ReadInt(arguments, "validityMonths") is { } months)
        {
            model.ValidityMonths = months == 0 ? null : months;
        }

        if (ReadObjects(arguments, "rules") is { } rules)
        {
            model.Rules = [];

            foreach (var rule in rules)
            {
                var kind = Text(rule, "kind");
                var target = Text(rule, "target");
                var ruleKind = editor.RuleKinds.FirstOrDefault(candidate => string.Equals(candidate.Kind, kind, StringComparison.OrdinalIgnoreCase));

                if (ruleKind is null)
                {
                    problems.Add($"'{kind}' is not a rule the site offers: use {string.Join(", ", editor.RuleKinds.Select(candidate => candidate.Kind))}.");

                    continue;
                }

                var targets = await ruleKind.ListTargetsAsync(cancellationToken);
                var byTitle = targets.Where(candidate => string.Equals(candidate.Title, target, StringComparison.OrdinalIgnoreCase)).ToArray();
                var found = targets.FirstOrDefault(candidate => candidate.Id == target) ?? (byTitle.Length == 1 ? byTitle[0] : null);

                if (found is null)
                {
                    problems.Add($"No single target of the rule {ruleKind.Kind} is '{target}'.");

                    continue;
                }

                model.Rules.Add(new CredentialRuleRow { Value = $"{ruleKind.Kind}|{found.Id}" });
            }
        }

        if (ReadObjects(arguments, "alignments") is { } alignments)
        {
            model.Alignments = alignments.Select(alignment => new CredentialAlignmentRow
            {
                TargetName = Text(alignment, "name"),
                TargetUrl = Text(alignment, "url"),
                TargetFramework = Text(alignment, "framework"),
                TargetCode = Text(alignment, "code"),
                TargetType = Text(alignment, "type"),
            }).ToList();
        }

        if (problems.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", problems);
        }

        // The editor's rules are checked on a copy first, so a refused change leaves no draft behind.
        var errors = editor.Apply(new CredentialDefinitionPart(), model);

        if (errors.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", errors.Select(error => error.Message.Value));
        }

        ContentItem item;
        bool published;

        if (id is null)
        {
            item = await contentManager.NewAsync(CredentialsConstants.ContentTypes.CredentialDefinition);
            ApplyTo(item);

            var validation = await contentManager.ValidateAsync(item);

            if (!validation.Succeeded)
            {
                return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
            }

            if (!await contentManager.CreateAsync(item, VersionOptions.Draft))
            {
                return "Nothing was saved: the credential definition could not be created.";
            }

            published = await contentManager.PublishAsync(item);
        }
        else
        {
            var result = await services.GetRequiredService<CourseContentSaver>().SaveAsync(user, latest, saveAsDraft: false, draft =>
            {
                ApplyTo(draft);

                return Task.FromResult<IReadOnlyList<string>>([]);
            });

            if (!result.Succeeded)
            {
                return "Nothing was saved: " + string.Join(" ", result.Errors);
            }

            item = result.Item;
            published = result.Published;
        }

        var part = item.GetOrCreate<CredentialDefinitionPart>();

        return Json(new
        {
            message = (id is null ? "The credential definition is created" : "The credential definition is saved")
                + (published
                    ? " and published."
                    : " in a draft: it has other unpublished changes or was never published, or the user may not publish it. Publish it when the draft is ready."),
            published,
            definitionId = item.ContentItemId,
            title = item.DisplayText,
            achievementType = part.AchievementType,
            validityMonths = part.ValidityMonths,
            rules = part.Rules.Select(rule => new { kind = rule.Kind, target = rule.TargetId }),
        });

        void ApplyTo(ContentItem definition)
        {
            var edited = definition.GetOrCreate<CredentialDefinitionPart>();

            editor.Apply(edited, model);
            definition.Apply(edited);

            if (title is not null)
            {
                definition.DisplayText = title;
                definition.Alter<TitlePart>(titlePart => titlePart.Title = title);
            }
        }
    }
}

/// <summary>
/// Lists the signed-in learner's own digital credentials, as My credentials does, with
/// <see cref="LearningPermissions.AccessLearning"/>.
/// </summary>
internal sealed class ListMyCredentialsTool : CredentialToolBase
{
    public const string TheName = "listMyCredentials";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the signed-in learner's own digital credentials: each with its status, issue day, expiry, whether their name shows on its public page, and the public verification link to share.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.AccessLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var model = await services.GetRequiredService<LearnerCredentials>().BuildAsync(UserIdOf(user), cancellationToken);

        if (model.Entries.Count == 0)
        {
            return "The learner holds no digital credential yet.";
        }

        var credentials = new List<object>();

        foreach (var entry in model.Entries)
        {
            credentials.Add(new
            {
                id = entry.Award.ItemId,
                credential = entry.Award.Achievement?.Name,
                status = entry.Status.ToString(),
                issued = await LocalAsync(services, entry.Award.IssuedUtc),
                expires = await LocalAsync(services, entry.Award.ExpiresUtc),
                showsName = entry.Award.ShowName,
                shareLink = entry.ShareUrl,
            });
        }

        return Json(new
        {
            timeZone = await TimeZoneAsync(services),
            credentials,
        });
    }
}

/// <summary>
/// Shows or hides the signed-in learner's name on the public verification page of one of their own credentials, as
/// My credentials does.
/// </summary>
internal sealed class SetMyCredentialNameVisibilityTool : CredentialToolBase
{
    public const string TheName = "setMyCredentialNameVisibility";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Shows or hides the signed-in learner's name on the public verification page of one of their own credentials.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "credentialId": { "type": "string", "description": "The award's id (listMyCredentials returns it)." },
            "showName": { "type": "boolean", "description": "true shows the learner's name; false hides it." }
          },
          "required": ["credentialId", "showName"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPermissions.AccessLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (ReadBool(arguments, "showName") is not { } showName)
        {
            return "Nothing was changed: say whether to show the name (true) or hide it (false).";
        }

        var award = await services.GetRequiredService<LearnerCredentials>().FindOwnAsync(user, Read(arguments, "credentialId"), cancellationToken);

        if (award is null)
        {
            return "Nothing was changed: the learner holds no credential with this id.";
        }

        await services.GetRequiredService<ICredentialAwardService>().SetShowNameAsync(award.ItemId, UserIdOf(user), showName, cancellationToken);

        return Json(new
        {
            message = showName ? "Your name now shows on the credential's public page." : "Your name no longer shows on the credential's public page.",
            credential = award.Achievement?.Name,
            showsName = showName,
        });
    }
}
