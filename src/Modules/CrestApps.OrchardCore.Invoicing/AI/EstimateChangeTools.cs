using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Changes a draft estimate as its edit page does: the form is read from the draft (<see cref="EstimateDraftEditor.Build"/>),
/// the values given replace those of the form, and the page's own write, checks and totals run
/// (<see cref="EstimateDraftEditor.Apply"/>, <see cref="InvoiceCalculation"/>, the manager's validation), with
/// <c>ManageEstimates</c>. An estimate's terms may hold bank details, so they are neither shown nor taken: a person edits
/// them on the page.
/// </summary>
internal sealed class UpdateDraftEstimateTool : InvoiceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateDraftEstimate";

    private const int MaxLines = 100;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "estimate": { "type": "string", "description": "The draft estimate's id, from draftEstimate or listRecords with the kind estimate." },
        "customer": { "type": ["string", "null"], "description": "Who it is for, as a party such as User:42 or Account:7; null clears it." },
        "customerName": { "type": "string", "description": "The customer's name printed on it." },
        "customerEmail": { "type": "string", "description": "The address it is sent to." },
        "currency": { "type": "string", "description": "A three-letter currency code such as USD." },
        "reference": { "type": ["string", "null"], "description": "A reference printed on it." },
        "purchaseOrderNumber": { "type": ["string", "null"], "description": "The customer's purchase order number." },
        "notes": { "type": ["string", "null"], "description": "Notes printed on it." },
        "expiryDate": { "type": ["string", "null"], "description": "The last day the customer can accept it, as yyyy-MM-dd." },
        "depositPercent": { "type": ["number", "null"], "description": "The percent of the total asked as a deposit." },
        "depositAmount": { "type": ["number", "null"], "description": "The amount asked as a deposit, instead of a percent." },
        "onAcceptance": { "type": "string", "enum": ["none", "full", "deposit"], "description": "What accepting it invoices at once." },
        "lines": {
          "type": "array",
          "description": "Every line of the estimate, replacing the lines it has. Left out, the lines are kept.",
          "items": {
            "type": "object",
            "properties": {
              "description": { "type": "string", "description": "What is offered." },
              "quantity": { "type": "number", "description": "How many; 1 when left out." },
              "unitPrice": { "type": "number", "description": "The price of one." }
            },
            "required": ["description", "unitPrice"],
            "additionalProperties": false
          }
        }
      },
      "required": ["estimate"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes a draft estimate: the customer, currency, reference, notes, expiry date, deposit, what accepting it invoices, or its lines (lines given replace all of them). Only the fields given change. A sent estimate is revised instead (reviseEstimate).";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!await IsAuthorizedAsync(services, caller, InvoicingPermissions.ManageEstimates))
        {
            return NotAllowedMessage;
        }

        var estimate = await EstimateToolSupport.FindAsync(services, Read(arguments, "estimate"), cancellationToken);

        if (estimate is null)
        {
            return "Nothing was changed: no estimate has that number or id. Find it with listRecords and the kind estimate.";
        }

        if (!EstimateLifecycle.CanEdit(estimate))
        {
            return $"Nothing was changed: the estimate is {ToCamel(estimate.Status.ToString())}, and only a draft is changed. Start a revision with reviseEstimate.";
        }

        var model = new EstimateEditViewModel();

        EstimateDraftEditor.Build(estimate, model);

        if (await ApplyAsync(arguments, services, model, cancellationToken) is { } error)
        {
            return $"Nothing was changed: {error}";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        EstimateDraftEditor.Apply(model, estimate);

        // The page's own checks of the form.
        if (string.IsNullOrWhiteSpace(estimate.Currency) || estimate.Currency.Length != 3)
        {
            return "Nothing was changed: the currency must be a three-letter code, such as USD.";
        }

        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>();
        var estimates = services.GetRequiredService<IEstimateManager>();

        await InvoiceCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), estimate, settings, issueDate: null, cancellationToken);

        var validation = await estimates.ValidateAsync(estimate, cancellationToken);

        if (!validation.Succeeded)
        {
            return "Nothing was changed: " + string.Join(" ", validation.Errors.Select(problem => problem.ErrorMessage));
        }

        await estimates.UpdateAsync(estimate, cancellationToken: cancellationToken);

        if (!await SaveAsync(services, cancellationToken))
        {
            return "Nothing was changed: the estimate changed at the same moment. Read it again in your next message.";
        }

        return Json(new
        {
            id = estimate.ItemId,
            status = ToCamel(estimate.Status.ToString()),
            customer = estimate.BillTo?.Contact?.Name,
            currency = estimate.Currency,
            total = estimate.Totals?.Total ?? 0m,
            lines = estimate.Lines.Count,
            expiryDate = Date(estimate.ExpiryDate),
            depositPercent = estimate.DepositPercent,
            depositAmount = estimate.DepositAmount,
            onAcceptance = ToCamel(estimate.OnAcceptance.ToString()),
            hasTerms = !string.IsNullOrEmpty(estimate.Terms),
            adminUrl = EstimateToolSupport.AdminPath(services, "EstimatesAdmin", estimate.ItemId),
            message = $"The draft was changed; it totals {Format(estimate.Totals?.Total ?? 0m, estimate.Currency)}. Nothing was sent.",
        });
    }

    private static async Task<string> ApplyAsync(AIFunctionArguments arguments, IServiceProvider services, EstimateEditViewModel model, CancellationToken cancellationToken)
    {
        if (arguments.ContainsKey("customer"))
        {
            var customer = Read(arguments, "customer");

            if (customer is null)
            {
                model.BillTo = null;
            }
            else if (!PartyRef.TryParse(customer, out var party) || party.IsEmpty)
            {
                return $"'{customer}' is not a party. Give it as Kind:Id, such as User:42 or Account:7.";
            }
            else if (services.GetService<IPartyDirectory>() is { } parties && await parties.GetNameAsync(party, cancellationToken) is null)
            {
                return $"no customer is {customer}.";
            }
            else
            {
                model.BillTo = party.ToString();

                // As the page's picker: the party's name and e-mail, unless given.
                if (services.GetService<IPartyDirectory>() is { } directory && await directory.GetContactInfoAsync(party, cancellationToken) is { } contact)
                {
                    model.ContactName = contact.Name ?? model.ContactName;
                    model.ContactEmail = contact.Email ?? model.ContactEmail;
                }
            }
        }

        foreach (var (field, set) in new (string, Action<string>)[]
        {
            ("customerName", value => model.ContactName = value),
            ("customerEmail", value => model.ContactEmail = value),
            ("currency", value => model.Currency = value),
            ("reference", value => model.Reference = value),
            ("purchaseOrderNumber", value => model.PurchaseOrderNumber = value),
            ("notes", value => model.Notes = value),
        })
        {
            if (arguments.ContainsKey(field))
            {
                var value = Read(arguments, field);

                if (value?.Length > MaxReasonLength * 4)
                {
                    return $"{field} is too long.";
                }

                set(value);
            }
        }

        if (arguments.ContainsKey("expiryDate"))
        {
            if (!TryReadDate(arguments, "expiryDate", out var expiry))
            {
                return "give expiryDate as yyyy-MM-dd.";
            }

            model.ExpiryDate = expiry;
        }

        if (!TryReadDecimal(arguments, "depositPercent", out var percent) || !TryReadDecimal(arguments, "depositAmount", out var amount))
        {
            return "depositPercent and depositAmount must be numbers.";
        }

        if (arguments.ContainsKey("depositPercent"))
        {
            model.DepositPercent = percent;
        }

        if (arguments.ContainsKey("depositAmount"))
        {
            model.DepositAmount = amount;
        }

        if (Read(arguments, "onAcceptance") is { } conversion)
        {
            if (!Enum.TryParse<EstimateConversion>(conversion, ignoreCase: true, out var onAcceptance) || !Enum.IsDefined(onAcceptance) || int.TryParse(conversion, out _))
            {
                return "onAcceptance is none, full or deposit.";
            }

            model.OnAcceptance = onAcceptance;
        }

        if (arguments.ContainsKey("lines"))
        {
            var (lines, error) = EstimateToolSupport.ReadLines(arguments, "the lines were refused", MaxLines);

            if (error is not null)
            {
                return error["the lines were refused: ".Length..];
            }

            model.Lines = [.. lines.Select(line => new InvoiceLineEditViewModel
            {
                Kind = DocumentLineKind.Item,
                Name = line.Description,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
            })];
        }

        return null;
    }
}

/// <summary>
/// Deletes a draft estimate, as the Delete button of a draft's page does (<see cref="EstimateLifecycle.CanEdit"/>: a sent
/// estimate is canceled instead), with <c>ManageEstimates</c>. It cannot be undone, so it asks for approval.
/// </summary>
internal sealed class DeleteDraftEstimateTool : InvoiceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteDraftEstimate";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "estimate": { "type": "string", "description": "The draft estimate's id, from draftEstimate or listRecords with the kind estimate." }
      },
      "required": ["estimate"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a draft estimate. A sent estimate is canceled instead (cancelEstimate).";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!await IsAuthorizedAsync(services, caller, InvoicingPermissions.ManageEstimates))
        {
            return NotAllowedMessage;
        }

        var estimate = await EstimateToolSupport.FindAsync(services, Read(arguments, "estimate"), cancellationToken);

        if (estimate is null)
        {
            return "Nothing was deleted: no estimate has that number or id.";
        }

        if (!EstimateLifecycle.CanEdit(estimate))
        {
            return "Nothing was deleted: a sent estimate can't be deleted. Cancel it with cancelEstimate instead.";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        await services.GetRequiredService<IEstimateManager>().DeleteAsync(estimate, cancellationToken);

        return Json(new { deleted = true, id = estimate.ItemId, message = "The draft estimate was deleted." });
    }
}

/// <summary>
/// Withdraws a sent estimate, with a reason, as the Cancel button of an estimate's page
/// (<see cref="IEstimateCommandService.CancelAsync"/>), with <c>ManageEstimates</c>. The customer can no longer accept it
/// and it can't be reopened, so it asks for approval.
/// </summary>
internal sealed class CancelEstimateTool : EstimateCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "cancelEstimate";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "estimate": { "type": "string", "description": "The estimate's number, such as EST-1001, or its id." },
        "reason": { "type": "string", "description": "Why it is withdrawn, kept on the estimate." }
      },
      "required": ["estimate", "reason"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Withdraws a sent estimate with a reason, so the customer can no longer accept it. It can't be reopened; a draft is deleted instead.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => RunCommandAsync(
            arguments,
            services,
            caller,
            "Nothing was canceled",
            requireReason: true,
            (commands, estimate, reason) => commands.CancelAsync(estimate.ItemId, reason, cancellationToken),
            estimate => $"Estimate {estimate.Number} was canceled; the customer can no longer accept it.",
            cancellationToken);
}

/// <summary>
/// Records the customer's answer given outside the site: accepted, with the name of who accepted, or declined, with a
/// reason, as the Accept and Decline buttons of an estimate's page (<see cref="IEstimateCommandService.AcceptAsync"/> and
/// <see cref="IEstimateCommandService.DeclineAsync"/>), with <c>ManageEstimates</c>. Accepting may draft the invoice the
/// estimate says to make on acceptance; a draft invoice is checked and issued by staff, so it asks for no approval.
/// </summary>
internal sealed class RecordEstimateDecisionTool : EstimateCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "recordEstimateDecision";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "estimate": { "type": "string", "description": "The estimate's number, such as EST-1001, or its id." },
        "decision": { "type": "string", "enum": ["accepted", "declined"], "description": "What the customer answered." },
        "name": { "type": "string", "description": "For an acceptance: the name of who accepted, as they gave it." },
        "reason": { "type": "string", "description": "For a decline: the reason the customer gave." }
      },
      "required": ["estimate", "decision"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Records that the customer accepted a sent estimate (with the name of who accepted) or declined it (with their reason), when they answered outside the site. Accepting drafts the invoice the estimate says to make on acceptance.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var decision = Read(arguments, "decision");

        if (decision is not ("accepted" or "declined"))
        {
            return "Nothing was recorded: give decision as accepted or declined.";
        }

        if (decision == "accepted")
        {
            var name = Read(arguments, "name");

            if (string.IsNullOrWhiteSpace(name) || name.Length > MaxReasonLength)
            {
                return "Nothing was recorded: give the name of who accepted, as they gave it.";
            }

            var today = await TodayAsync(services);

            return await RunCommandAsync(
                arguments,
                services,
                caller,
                "Nothing was recorded",
                requireReason: false,
                (commands, estimate, _) => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = name, Today = today }, cancellationToken),
                estimate => $"Estimate {estimate.Number} was marked accepted by {name}.",
                cancellationToken);
        }

        return await RunCommandAsync(
            arguments,
            services,
            caller,
            "Nothing was recorded",
            requireReason: true,
            (commands, estimate, reason) => commands.DeclineAsync(estimate.ItemId, reason, cancellationToken),
            estimate => $"Estimate {estimate.Number} was marked declined.",
            cancellationToken);
    }
}

/// <summary>
/// Starts a revision of a sent estimate, as the Revise button of an estimate's page (<see cref="IEstimateCommandService.ReviseAsync"/>),
/// with <c>ManageEstimates</c>: a new draft copied from it, which is changed with <c>updateDraftEstimate</c> and sent with
/// <c>sendEstimate</c>. It only drafts, so it asks for no approval.
/// </summary>
internal sealed class ReviseEstimateTool : EstimateCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "reviseEstimate";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "estimate": { "type": "string", "description": "The sent estimate's number, such as EST-1001, or its id." }
      },
      "required": ["estimate"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Starts a revision of a sent estimate: a new draft copied from it, to change with updateDraftEstimate and send with sendEstimate.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => RunCommandAsync(
            arguments,
            services,
            caller,
            "Nothing was started",
            requireReason: false,
            (commands, estimate, _) => commands.ReviseAsync(estimate.ItemId, cancellationToken),
            estimate => null,
            cancellationToken);
}

/// <summary>
/// The base of the estimate tools that run an estimate command: the permission of the page, the estimate found by number
/// or id, the earlier work of the chat message written first (a refused command discards the session's work), and the
/// command's outcome.
/// </summary>
internal abstract class EstimateCommandToolBase : InvoiceAIToolBase
{
    /// <summary>
    /// Runs a command on an estimate.
    /// </summary>
    /// <param name="arguments">The arguments: <c>estimate</c>, and <c>reason</c> when the command needs one.</param>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="refused">How a refusal starts.</param>
    /// <param name="requireReason">Whether the command needs a reason.</param>
    /// <param name="command">The command.</param>
    /// <param name="success">The sentence that says what was done; a revision has its own.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tool's answer.</returns>
    protected static async Task<object> RunCommandAsync(
        AIFunctionArguments arguments,
        IServiceProvider services,
        ClaimsPrincipal caller,
        string refused,
        bool requireReason,
        Func<IEstimateCommandService, Estimate, string, Task<EstimateCommandResult>> command,
        Func<Estimate, string> success,
        CancellationToken cancellationToken)
    {
        if (!await IsAuthorizedAsync(services, caller, InvoicingPermissions.ManageEstimates))
        {
            return NotAllowedMessage;
        }

        var reason = Read(arguments, "reason");

        if (requireReason && (string.IsNullOrWhiteSpace(reason) || reason.Length > MaxReasonLength))
        {
            return $"{refused}: give the reason, at most {MaxReasonLength} characters.";
        }

        var estimate = await EstimateToolSupport.FindAsync(services, Read(arguments, "estimate"), cancellationToken);

        if (estimate is null)
        {
            return $"{refused}: no estimate has that number or id. Find it with listRecords and the kind estimate.";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        var result = await command(services.GetRequiredService<IEstimateCommandService>(), estimate, reason);

        if (!result.Succeeded && !result.AlreadyDone)
        {
            MarkSessionClosed(services);

            return $"{refused}: {string.Join(" ", result.Errors)}";
        }

        var changed = result.Estimate ?? estimate;

        if (result.Revision is { } revision)
        {
            return Json(new
            {
                revisionId = revision.ItemId,
                revision = revision.Revision,
                revises = changed.Number,
                status = ToCamel(revision.Status.ToString()),
                adminUrl = EstimateToolSupport.AdminPath(services, "EstimatesAdmin", revision.ItemId),
                message = $"Revision {revision.Revision} of estimate {changed.Number} was started as a draft. Change it with updateDraftEstimate and send it with sendEstimate.",
            });
        }

        return Json(new
        {
            id = changed.ItemId,
            number = changed.Number,
            status = ToCamel(changed.Status.ToString()),
            alreadyDone = result.AlreadyDone ? true : (bool?)null,
            invoiceId = result.Invoice?.ItemId,
            message = result.AlreadyDone ? "Nothing changed: the estimate already was so." : success(changed),
        });
    }
}
