using System.ComponentModel.DataAnnotations;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Learning.Certifications.AITools;
using CrestApps.OrchardCore.Learning.Certifications.Core;
using CrestApps.OrchardCore.Learning.Certifications.Core.Services;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Certifications;

/// <summary>
/// Registers the Certifications AI tools when the Learning Certifications and Orchard Core AI Agent features are on: the
/// certification paths and their people, external learning review, the review actions of an enrollment whose result
/// changed, the learner's own certifications and credits, and the <c>educationCreditType</c> record kind the generic
/// record tools write through the Credit types editor and the credit service.
/// </summary>
[Feature(CertificationsConstants.Features.Certifications)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    /// <summary>
    /// The name of the education credit type record kind.
    /// </summary>
    public const string CreditTypeKind = "educationCreditType";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListCertificationPathsTool>(ListCertificationPathsTool.TheName)
            .WithTitle(S["List Certification Paths"])
            .WithDescription(S["Lists the certifications earned through learning, with their initial and renewal requirements, join, renewal window and grace period."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<ListCertificationPathPeopleTool>(ListCertificationPathPeopleTool.TheName)
            .WithTitle(S["List Certification Path People"])
            .WithDescription(S["Lists the people on a certification path by state: in progress, certified, renewal open, lapsed or revoked."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<SaveCertificationPathTool>(SaveCertificationPathTool.TheName)
            .WithTitle(S["Save Certification Path"])
            .WithDescription(S["Sets how a certification is earned and renewed through learning: required courses, quizzes and credits, reference date, renewal window, grace and enroll on renewal."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<StartCertificationPathForUserTool>(StartCertificationPathForUserTool.TheName)
            .WithTitle(S["Start Certification Path for User"])
            .WithDescription(S["Puts a person on a certification path, which enrolls them in its first courses."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<RecheckCertificationPathTool>(RecheckCertificationPathTool.TheName)
            .WithTitle(S["Recheck Certification Path"])
            .WithDescription(S["Checks a person's certification path again now and issues the certificate when it is earned."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<ListExternalLearningTool>(ListExternalLearningTool.TheName)
            .WithTitle(S["List External Learning"])
            .WithDescription(S["Lists the external learning people recorded for credits, by state: waiting for review, accepted or rejected."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<ReviewExternalLearningTool>(ReviewExternalLearningTool.TheName)
            .WithTitle(S["Review External Learning"])
            .WithDescription(S["Accepts external learning, which posts its credits, or rejects it, with a note. Nobody reviews their own."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<ReverseEnrollmentCreditsTool>(ReverseEnrollmentCreditsTool.TheName)
            .WithTitle(S["Reverse Enrollment Credits"])
            .WithDescription(S["Takes back the education credits of a completed enrollment under review."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<RevokeCertificateFromReviewTool>(RevokeCertificateFromReviewTool.TheName)
            .WithTitle(S["Revoke Certificate From Review"])
            .WithDescription(S["Revokes a certificate that rests on a completed enrollment under review."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<ListMyCertificationsTool>(ListMyCertificationsTool.TheName)
            .WithTitle(S["My Certifications"])
            .WithDescription(S["Lists the signed-in learner's certifications earned through learning, with state, number, issue day and the renewal courses when renewal is open."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<GetMyEducationCreditsTool>(GetMyEducationCreditsTool.TheName)
            .WithTitle(S["My Education Credits"])
            .WithDescription(S["Shows the signed-in learner's credit balances by type, and their external learning with its review state."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<SubmitMyExternalLearningTool>(SubmitMyExternalLearningTool.TheName)
            .WithTitle(S["Submit My External Learning"])
            .WithDescription(S["Records external learning for the signed-in learner, for review, without an evidence file."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddAIRecordKind<EducationCreditType>(CreditTypeKind, kind => kind
            .WithTitle(S["Education Credit Type"])
            .WithDescription(S["a kind of education credit people earn from courses, learning paths and accepted external learning: its name, unit (such as hours), description, and whether people may record external learning for it. A type a certification path requires or a course or learning path awards cannot be deleted; credits already earned stay"])
            .WithPermission(LearningCertificationsPermissions.ManageEducationCredits)
            .FindUsing(async (provider, id, cancellationToken) => await provider.GetRequiredService<IEducationCreditService>().FindTypeAsync(id, cancellationToken))
            .NewUsing((_, _) => ValueTask.FromResult(new EducationCreditType()))
            .ListUsing(ListCreditTypesAsync)
            .WithProjection(DescribeCreditType)
            .ValidateUsing(ValidateCreditTypeAsync)
            .SaveUsing(async (provider, type, _, cancellationToken) => await provider.GetRequiredService<IEducationCreditService>().SaveTypeAsync(type, cancellationToken))
            .DeleteUsing(async (provider, type, cancellationToken) => await provider.GetRequiredService<IEducationCreditService>().DeleteTypeAsync(type.ItemId, cancellationToken))
            .WithInUseCheck(async (provider, type, cancellationToken) => await provider.GetRequiredService<EducationCreditTypeUsage>().DescribeInUseAsync(type.ItemId, cancellationToken))
            .UseEditorReplay());
    }

    /// <summary>
    /// The fields of a credit type the record tools return.
    /// </summary>
    /// <param name="type">The credit type.</param>
    /// <returns>The fields.</returns>
    internal static object DescribeCreditType(EducationCreditType type)
        => new
        {
            id = type.ItemId,
            name = type.Name,
            unit = type.Unit,
            description = type.Description,
            allowExternalLearning = type.AllowExternalLearning,
        };

    /// <summary>
    /// Lists a page of credit types by name.
    /// </summary>
    internal static async ValueTask<PageResult<EducationCreditType>> ListCreditTypesAsync(IServiceProvider services, AIRecordQuery query, CancellationToken cancellationToken)
    {
        var types = (await services.GetRequiredService<IEducationCreditService>().ListTypesAsync(cancellationToken))
            .Where(type => string.IsNullOrWhiteSpace(query?.Text) || (type.Name ?? string.Empty).Contains(query.Text.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(type => type.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var page = Math.Max(1, query?.Page ?? 1);
        var pageSize = Math.Clamp(query?.PageSize ?? 20, 1, 100);

        return new PageResult<EducationCreditType>
        {
            Count = types.Length,
            Entries = [.. types.Skip((page - 1) * pageSize).Take(pageSize)],
        };
    }

    /// <summary>
    /// Checks a credit type as the credit service does when it is saved.
    /// </summary>
    internal static async ValueTask<ValidationResultDetails> ValidateCreditTypeAsync(IServiceProvider services, EducationCreditType type, CancellationToken cancellationToken)
    {
        var result = new ValidationResultDetails();

        foreach (var error in await services.GetRequiredService<IEducationCreditService>().ValidateTypeAsync(type, cancellationToken))
        {
            result.Fail(new ValidationResult(error, [nameof(EducationCreditType.Name)]));
        }

        return result;
    }
}

/// <summary>
/// Registers the learner's competencies AI tool when Learning Competencies and the Orchard Core AI Agent feature are on.
/// </summary>
[Feature(CertificationsConstants.Features.Competencies)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class CompetenciesAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CompetenciesAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CompetenciesAIToolsStartup(IStringLocalizer<CompetenciesAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyCompetenciesTool>(ListMyCompetenciesTool.TheName)
            .WithTitle(S["My Competencies"])
            .WithDescription(S["Lists the signed-in learner's competencies: the skills at a level their courses, paths and other sources gave them."])
            .WithCategory(S["Learning"])
            .Selectable();
    }
}

/// <summary>
/// Adds the Learning Credentials Agent while the Learning Certifications and AI Agent features are on: certifications
/// earned through learning and their people, education credit types and external learning, the review actions of an
/// enrollment whose result changed, and digital credentials. The credential tools need Digital Credentials; they are
/// named by string and skipped when it is off.
/// </summary>
[Feature(CertificationsConstants.Features.Certifications)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "learning-credentials-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Learning Credentials Agent"];
            agent.Description = S["Works with what learning earns people: certifications earned through learning (how each is earned and renewed, who is on a path, putting a person on a path, checking a path again), education credit types and the external learning people record for credits, taking back the certificate or credits of a completed enrollment whose result changed, and digital credentials (find, read, award, revoke, verify, and set up a credential's definition). Hand it any job about certifications earned through courses, education credits, external learning review or digital credentials and badges. Pass the certification, credential, person or enrollment number when known."];
            agent.Instructions = """
                You manage what learning earns people.
                - Certification paths: listCertificationPaths shows how each certification is earned and renewed; saveCertificationPath sets it (courses, quizzes with a minimum grade, credits, all or any, reference date, renewal window, grace, enroll on renewal). The certification itself (its name, validity, numbering) is a Skills certification: that is not here.
                - listCertificationPathPeople lists who is on a path by state. startCertificationPathForUser puts a person on a path; recheckCertificationPath checks a person again and issues the certificate when it is earned.
                - Education credit types are records of the kind educationCreditType: use listRecords, getRecord, saveRecord and deleteRecord with that kind. A type a path requires or a course awards cannot be deleted.
                - listExternalLearning lists what people recorded for credits; reviewExternalLearning accepts it (posting the credits) or rejects it, with a note. Nobody reviews their own.
                - For a completed enrollment under review (its result changed after completion), find it with listEnrollments (status NeedsReview, by person or course) and use its id: revokeCertificateFromReview revokes a certificate resting on it, reverseEnrollmentCredits takes back its credits, and revokeCredentialAward with the enrollmentId revokes the credential it earned. Then the enrollment's review is cleared by learning-admin-agent's clearEnrollmentReview.
                - Digital credentials: listCredentialAwards and getCredentialAward find and read awards; awardCredential awards one by hand with a reason; revokeCredentialAward revokes one with a reason; verifyCredential checks a public verification code; saveCredentialDefinition creates or changes what a credential states and the rules that award it.
                - Dates you give are in the user's time zone; times come back in it too. Give them as they are.
                - When a tool refuses, say why in plain words; never claim a change a tool did not make.
                """;

            agent.AddTools(
                "listCertificationPathPeople",
                "listCertificationPaths",
                "listExternalLearning",
                "reviewExternalLearning",
                "saveCertificationPath",
                "startCertificationPathForUser",
                "recheckCertificationPath",
                "reverseEnrollmentCredits",
                "revokeCertificateFromReview",
                "awardCredential",
                "listCredentialAwards",
                "revokeCredentialAward",
                "getCredentialAward",
                "verifyCredential",
                "saveCredentialDefinition",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");

            agent.AddSupportingTools("listEnrollments");
        });
    }
}
