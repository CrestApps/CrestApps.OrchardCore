using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Taxation.AI;

/// <summary>
/// What the e-filing tools share: the permission of the document's target provider (the same check as
/// <c>EFilingController</c>), finding a submission, and describing one.
/// </summary>
internal static class EFilingToolSupport
{
    /// <summary>
    /// Whether the caller may file the document, as the e-filing page checks it through the document's target provider.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="target">The document.</param>
    /// <returns><see langword="true"/> when the caller may file it.</returns>
    public static async Task<bool> CanFileAsync(IServiceProvider services, ClaimsPrincipal caller, EFileTarget target)
        => services.GetServices<IEFileTargetProvider>().FirstOrDefault(provider => provider.TargetType == target.Type) is { } provider
            && await provider.CanFileAsync(caller, target);

    /// <summary>
    /// Finds a submission by its id, else the latest submission of a tax return with that id.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="key">The submission's id, or the return's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The submission and its document, or the sentence that says why there is none.</returns>
    public static async Task<(EFileSubmission Submission, EFileTarget Target, string Error)> FindAsync(IServiceProvider services, string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return (null, null, "give the submission's id, or the tax return's id, from getTaxReturn's eFilings.");
        }

        var submissions = services.GetRequiredService<IEFileSubmissionManager>();
        var submission = await submissions.FindByIdAsync(key.Trim(), cancellationToken)
            ?? (await submissions.ListAsync(TaxationConstants.TaxReturnEFileTargetType, key.Trim(), cancellationToken))
                .OrderByDescending(candidate => candidate.SubmittedUtc ?? candidate.CreatedUtc)
                .FirstOrDefault();

        if (submission is null)
        {
            return (null, null, $"no e-file submission has the id '{key}', and no tax return with that id was filed electronically. Read the return's eFilings with getTaxReturn.");
        }

        var target = await services.GetRequiredService<IEFilingService>().FindTargetAsync(submission.TargetType, submission.TargetId, cancellationToken);

        return target is null
            ? (null, null, "the document of the submission was removed.")
            : (submission, target, null);
    }

    /// <summary>
    /// Describes a submission.
    /// </summary>
    /// <param name="submission">The submission.</param>
    /// <param name="target">The document.</param>
    /// <returns>The description.</returns>
    public static object Describe(EFileSubmission submission, EFileTarget target)
        => new
        {
            id = submission.ItemId,
            document = target?.DisplayText ?? submission.TargetDisplayText,
            taxReturn = submission.TargetType == TaxationConstants.TaxReturnEFileTargetType ? submission.TargetId : null,
            format = submission.Format,
            channel = submission.Transport,
            status = TaxReturnToolSupport.Camel(submission.Status.ToString()),
            manual = submission.IsManual,
            test = submission.IsTest,
            confirmationNumber = submission.ConfirmationNumber,
            messages = submission.Messages,
        };
}

/// <summary>
/// Files a ready return electronically through a filing channel, as the submission form of a return's page
/// (<see cref="IEFilingService.SubmitAsync"/>), with the permission the return's target provider checks
/// (<c>FileTaxReturns</c>). A real submission sends the return to the agency, so it asks for approval; the manual channel
/// only builds the file a person downloads and files on the agency's site.
/// </summary>
internal sealed class SubmitTaxReturnEFilingTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "submitTaxReturnEFiling";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "taxReturn": {
          "type": "string",
          "description": "The id of the ready return to file, from listTaxReturnPeriods."
        },
        "format": {
          "type": "string",
          "description": "The file format's name. Left out with only one way to file the return, that one; otherwise the answer lists the ways."
        },
        "channel": {
          "type": "string",
          "description": "The filing channel's name, such as Manual. Left out with only one way to file the return, that one."
        },
        "test": {
          "type": "boolean",
          "description": "true sends a test submission to the agency's test system, when the channel takes tests: nothing is filed."
        }
      },
      "required": ["taxReturn"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Files a ready sales tax return electronically through a filing channel, or as a test to the agency's test system. With the manual channel it builds the file a person downloads from the return's page and files on the agency's site. Without a format and channel, it lists the ways the return can be filed.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.FileTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var id = Read(arguments, "taxReturn");
        var eFiling = services.GetRequiredService<IEFilingService>();
        var target = string.IsNullOrEmpty(id) ? null : await eFiling.FindTargetAsync(TaxationConstants.TaxReturnEFileTargetType, id, cancellationToken);

        if (target is null)
        {
            return $"Nothing was filed: no tax return has the id '{id}'. Find it with listTaxReturnPeriods.";
        }

        if (!await EFilingToolSupport.CanFileAsync(services, caller, target))
        {
            return NotAllowedMessage;
        }

        if (!string.IsNullOrEmpty(target.NotFileableReason))
        {
            return $"Nothing was filed: {target.NotFileableReason}";
        }

        var options = eFiling.GetOptions(target);
        var format = Read(arguments, "format");
        var channel = Read(arguments, "channel");
        var localizer = services.GetService<IStringLocalizerFactory>();

        if (format is null && channel is null && options.Count == 1)
        {
            format = options[0].Format.Name;
            channel = options[0].Transport.Name;
        }

        var chosen = options.FirstOrDefault(option =>
            string.Equals(option.Format.Name, format, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(option.Transport.Name, channel, StringComparison.OrdinalIgnoreCase));

        if (chosen.Format is null)
        {
            return Json(new
            {
                filed = false,
                message = options.Count == 0
                    ? "Nothing was filed: no filing channel can file this return. Turn on a feature that adds one, or file it on the agency's site and record it with markTaxReturnFiled."
                    : "Nothing was filed: choose one of these ways to file it and call again with its format and channel.",
                ways = options.Select(option => new
                {
                    format = option.Format.Name,
                    formatName = localizer is null ? option.Format.Name : localizer.Localize(option.Format.DisplayName).Value,
                    channel = option.Transport.Name,
                    channelName = localizer is null ? option.Transport.Name : localizer.Localize(option.Transport.DisplayName).Value,
                    manual = option.Transport.IsManual,
                    takesTests = option.Transport.SupportsTestSubmissions,
                }),
            });
        }

        var request = new EFileSubmissionRequest
        {
            Target = target,
            Format = chosen.Format.Name,
            Transport = chosen.Transport.Name,
            IsTest = ReadBool(arguments, "test") == true,
        };

        var (result, failure) = await RunAsync(services, $"the e-filing of the tax return '{target.Id}'", () => eFiling.SubmitAsync(request, caller, cancellationToken));

        if (failure is not null)
        {
            return failure;
        }

        if (!result.Succeeded)
        {
            return $"Nothing was filed: {string.Join(" ", result.Errors)}";
        }

        var submission = result.Submission;

        return Json(new
        {
            filed = !submission.IsTest && submission.Status == EFileSubmissionStatus.Accepted,
            submission = EFilingToolSupport.Describe(submission, target),
            message = submission.IsTest
                ? "The test submission has been sent to the agency's test system: nothing is filed."
                : submission.Status == EFileSubmissionStatus.Submitted && submission.IsManual
                    ? "The file is ready: a person downloads it from the return's page, files it on the agency's site, then records the agency's answer with recordEFilingAnswer."
                    : submission.Status == EFileSubmissionStatus.Accepted
                        ? "The agency accepted the return, and it is marked as filed."
                        : "The return has been submitted. Ask for the agency's answer later with checkEFilingStatus.",
            dataNote = TaxReturnToolSupport.DataNote,
        });
    }
}

/// <summary>
/// Asks a submission's filing channel for the agency's answer and records it, as the Check button of a return's e-filing
/// card (<see cref="IEFilingService.CheckAsync"/>), with the permission the return's target provider checks. It only asks
/// and records the answer, so it asks for no approval.
/// </summary>
internal sealed class CheckEFilingStatusTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "checkEFilingStatus";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "submission": {
          "type": "string",
          "description": "The e-file submission's id, from getTaxReturn's eFilings, or the tax return's id for its latest submission."
        }
      },
      "required": ["submission"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Asks the filing channel of an e-file submission for the agency's answer (accepted or rejected) and records it; an accepted return is marked as filed.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.FileTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (submission, target, error) = await EFilingToolSupport.FindAsync(services, Read(arguments, "submission"), cancellationToken);

        if (submission is null)
        {
            return $"Nothing was checked: {error}";
        }

        if (!await EFilingToolSupport.CanFileAsync(services, caller, target))
        {
            return NotAllowedMessage;
        }

        if (submission.IsManual)
        {
            return "Nothing was checked: the submission was filed by hand, so its channel has no answer to give. Record the agency's answer with recordEFilingAnswer.";
        }

        var (result, failure) = await RunAsync(services, $"the e-file submission '{submission.ItemId}'", () => services.GetRequiredService<IEFilingService>().CheckAsync(submission, cancellationToken));

        if (failure is not null)
        {
            return failure;
        }

        return result.Succeeded
            ? Json(new
            {
                checkedNow = true,
                submission = EFilingToolSupport.Describe(result.Submission ?? submission, target),
                message = (result.Submission ?? submission).Status switch
                {
                    EFileSubmissionStatus.Accepted => "The agency accepted the return, and it is marked as filed.",
                    EFileSubmissionStatus.Rejected => "The agency rejected the return: read its messages, correct the return and file it again.",
                    EFileSubmissionStatus.Failed => "The submission failed: read its messages and file it again.",
                    _ => "The agency has not answered yet. Check again later.",
                },
                dataNote = TaxReturnToolSupport.DataNote,
            })
            : $"Nothing was checked: {string.Join(" ", result.Errors)}";
    }
}

/// <summary>
/// Records the agency's answer to a return filed by hand through the manual channel: accepted, with the confirmation
/// number and the day, or rejected, with the agency's message, as the answer form of a return's e-filing card
/// (<see cref="IEFilingService.RecordAnswerAsync"/>). An accepted answer marks the return filed, which only an amendment
/// changes, so it asks for approval.
/// </summary>
internal sealed class RecordEFilingAnswerTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "recordEFilingAnswer";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "submission": {
          "type": "string",
          "description": "The manual e-file submission's id, from getTaxReturn's eFilings, or the tax return's id for its latest submission."
        },
        "accepted": {
          "type": "boolean",
          "description": "true when the agency accepted the return; false when it rejected it."
        },
        "confirmationNumber": {
          "type": "string",
          "description": "The agency's confirmation number of an accepted return."
        },
        "filedOn": {
          "type": "string",
          "description": "The day the return was filed, as yyyy-MM-dd; needed when it was accepted."
        },
        "message": {
          "type": "string",
          "description": "The agency's message, such as the reason of a rejection."
        }
      },
      "required": ["submission", "accepted"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Records the agency's answer to a sales tax return filed by hand (manual channel): accepted, with the confirmation number and the day it was filed, which marks the return filed; or rejected, with the agency's message.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.FileTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadBool(arguments, "accepted") is not { } accepted)
        {
            return "Nothing was recorded: give accepted as true or false.";
        }

        if (!TryReadDate(arguments, "filedOn", out var filedOn))
        {
            return "Nothing was recorded: give filedOn as yyyy-MM-dd.";
        }

        if (accepted && filedOn is null)
        {
            return "Nothing was recorded: give the day the return was filed (filedOn).";
        }

        var confirmation = Read(arguments, "confirmationNumber");
        var message = Read(arguments, "message");

        if (confirmation?.Length > MaxTextLength || message?.Length > MaxTextLength)
        {
            return $"Nothing was recorded: the confirmation number and the message are at most {MaxTextLength} characters.";
        }

        var (submission, target, error) = await EFilingToolSupport.FindAsync(services, Read(arguments, "submission"), cancellationToken);

        if (submission is null)
        {
            return $"Nothing was recorded: {error}";
        }

        if (!await EFilingToolSupport.CanFileAsync(services, caller, target))
        {
            return NotAllowedMessage;
        }

        if (!submission.IsManual)
        {
            return "Nothing was recorded: the submission went through a filing channel that gives the agency's answer itself. Ask it with checkEFilingStatus.";
        }

        var (result, failure) = await RunAsync(services, $"the e-file submission '{submission.ItemId}'", () => services.GetRequiredService<IEFilingService>()
            .RecordAnswerAsync(submission, accepted, confirmation, filedOn ?? default, message, caller, cancellationToken));

        if (failure is not null)
        {
            return failure;
        }

        return result.Succeeded
            ? Json(new
            {
                recorded = true,
                submission = EFilingToolSupport.Describe(result.Submission ?? submission, target),
                message = accepted
                    ? "The acceptance has been recorded and the return is marked as filed."
                    : "The rejection has been recorded: correct the return and file it again.",
            })
            : $"Nothing was recorded: {string.Join(" ", result.Errors)}";
    }
}
