using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.AI;

/// <summary>
/// Copies an agreement as a new Draft, such as for a renewal, as the Agreements page's Clone does: the copy carries the
/// source's fields and every feature's terms, is made a Draft with no notices sent yet by
/// <see cref="AgreementEditorRules.PrepareClone"/>, and gets its own number when it is saved. A new name and period can be
/// given for the renewal.
/// </summary>
internal sealed class CloneAgreementTool : AgreementsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "cloneAgreement";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "agreement": {
          "type": "string",
          "description": "The number (such as SA-00042) or id of the agreement to copy, from listRecords with the kind agreement."
        },
        "name": {
          "type": "string",
          "description": "The copy's name. The source's name followed by (copy) when left out."
        },
        "startDate": {
          "type": "string",
          "description": "The copy's first day, written yyyy-MM-dd, such as the day after the source ends for a renewal. The source's when left out."
        },
        "endDate": {
          "type": "string",
          "description": "The copy's last day, written yyyy-MM-dd. An empty text means it runs until it is canceled. The source's when left out."
        }
      },
      "required": ["agreement"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Copies an agreement as a new Draft with its own number, such as for a renewal, with the same account, hours and other features' terms; a new name and period can be given. Activate it with saveAgreement when it should start.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var source = await FindAgreementAsync(services, ReadString(arguments, "agreement"), cancellationToken);

        if (source is null)
        {
            return NotFoundMessage;
        }

        var manager = services.GetRequiredService<IAgreementManager>();
        var clone = await manager.NewAsync(CatalogDeploymentSerializer.Export(source), cancellationToken);

        AgreementEditorRules.PrepareClone(clone);

        var general = AgreementGeneralFields.From(clone);

        general.Name = ReadString(arguments, "name") ?? $"{source.Name} (copy)";

        if (Has(arguments, "startDate"))
        {
            if (!TryParseDay(ReadString(arguments, "startDate"), out var start))
            {
                return "Nothing was copied: startDate must be a day written yyyy-MM-dd.";
            }

            general.StartDate = start;
        }

        if (Has(arguments, "endDate"))
        {
            var text = ReadString(arguments, "endDate");

            if (text is null)
            {
                general.EndDate = null;
            }
            else if (TryParseDay(text, out var end))
            {
                general.EndDate = end;
            }
            else
            {
                return "Nothing was copied: endDate must be a day written yyyy-MM-dd, or an empty text for no end.";
            }
        }

        AgreementEditorRules.ApplyGeneralFields(clone, general);

        var validation = await manager.ValidateAsync(clone, cancellationToken);

        if (!validation.Succeeded)
        {
            return $"Nothing was copied: {string.Join(" ", validation.Errors.Select(error => error.ErrorMessage).Distinct(StringComparer.Ordinal))}";
        }

        await manager.CreateAsync(clone, cancellationToken);

        if (await CommitAsync(services, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return Json(new
        {
            copied = true,
            sourceNumber = source.Number,
            agreement = Describe(clone),
            message = $"Agreement {source.Number} was copied as {clone.Number} {clone.Name}, a Draft. Set its status to Active with saveAgreement when it should start.",
        });
    }
}

/// <summary>
/// Deletes an agreement, as the Agreements page's Delete does: only a Draft may be deleted
/// (<see cref="AgreementEditorRules.CanDelete"/>); any other is canceled instead, which keeps its history.
/// </summary>
internal sealed class DeleteAgreementTool : AgreementsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteAgreement";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "agreement": {
          "type": "string",
          "description": "The number (such as SA-00042) or id of the Draft agreement to delete, from listRecords with the kind agreement."
        }
      },
      "required": ["agreement"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes an agreement whose status is Draft. An agreement in any other status can't be deleted; cancel it with saveAgreement (status Canceled) instead. It can't be undone.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var agreement = await FindAgreementAsync(services, ReadString(arguments, "agreement"), cancellationToken);

        if (agreement is null)
        {
            return NotFoundMessage;
        }

        if (!AgreementEditorRules.CanDelete(agreement))
        {
            return $"Nothing was deleted: only a Draft agreement can be deleted, and {agreement.Number} is {agreement.Status}. Cancel it instead with saveAgreement and the status Canceled.";
        }

        await services.GetRequiredService<IAgreementManager>().DeleteAsync(agreement, cancellationToken);

        if (await CommitAsync(services, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return Json(new
        {
            deleted = true,
            id = agreement.ItemId,
            number = agreement.Number,
            name = agreement.Name,
            message = $"Agreement {agreement.Number} {agreement.Name} was deleted.",
        });
    }
}
