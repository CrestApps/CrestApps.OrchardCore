using System.Globalization;
using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Staff.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Applies the arguments of <see cref="SaveCrmRecordTool"/> to the parts of a lead, opportunity or contact.
/// </summary>
internal sealed class CrmRecordChanges
{
    private static readonly string[] _leadOnly = ["status", "company", "listName", "rating"];
    private static readonly string[] _opportunityOnly = ["stage", "probability", "amount", "closeDate", "primaryContactId"];
    private static readonly string[] _personOnly = ["addPhoneNumber", "phoneType", "addEmailAddress", "timeZoneId"];
    private static readonly string[] _owned = ["owner", "source"];

    private readonly AIFunctionArguments _arguments;
    private readonly ClaimsPrincipal _caller;

    /// <summary>
    /// Initializes a new instance of the <see cref="CrmRecordChanges"/> class.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="caller">The caller.</param>
    public CrmRecordChanges(
        AIFunctionArguments arguments,
        ClaimsPrincipal caller)
    {
        _arguments = arguments;
        _caller = caller;
    }

    /// <summary>
    /// Applies the changes.
    /// </summary>
    /// <param name="services">The services the record is saved with.</param>
    /// <param name="item">The record.</param>
    /// <param name="definition">Its content type.</param>
    /// <param name="errors">Takes what is refused. The record is not saved when there is any.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that ends once they are applied.</returns>
    public async Task ApplyAsync(IServiceProvider services, ContentItem item, ContentTypeDefinition definition, List<string> errors, CancellationToken cancellationToken)
    {
        item.TryGet<LeadPart>(out var lead);
        item.TryGet<OpportunityPart>(out var opportunity);
        item.TryGet<OmnichannelContactPart>(out var person);

        RefuseOthers(_leadOnly, lead is not null, "a lead", errors);
        RefuseOthers(_opportunityOnly, opportunity is not null, "an opportunity", errors);
        RefuseOthers(_personOnly, person is not null, "a lead or contact", errors);
        RefuseOthers(_owned, lead is not null || opportunity is not null, "a lead or opportunity", errors);

        if (errors.Count > 0)
        {
            return;
        }

        var owner = await FindOwnerAsync(services, errors, cancellationToken);
        var sourceId = Text("source") is { } source
            ? Take(await CrmRecordArguments.FindLeadSourceAsync(services, source), errors)
            : null;

        if (lead is not null)
        {
            lead.Owner = owner ?? lead.Owner;
            lead.Source = sourceId is null ? lead.Source : new ContentPickerField { ContentItemIds = [sourceId] };
            await ApplyLeadAsync(services, lead, errors);
            lead.Apply();
        }

        if (opportunity is not null)
        {
            opportunity.Owner = owner ?? opportunity.Owner;
            opportunity.Source = sourceId is null ? opportunity.Source : new ContentPickerField { ContentItemIds = [sourceId] };
            await ApplyOpportunityAsync(services, opportunity, definition, errors);
            opportunity.Apply();
        }

        if (person is not null)
        {
            await ApplyPersonAsync(services, item, person, definition, errors);
        }
    }

    private async Task ApplyLeadAsync(IServiceProvider services, LeadPart part, List<string> errors)
    {
        if (Text("status") is { } status)
        {
            if (part.IsConverted)
            {
                errors.Add("a converted lead keeps its converted status.");
            }
            else if (Take(await CrmRecordArguments.FindLeadStatusAsync(services, status), errors) is { } statusId &&
                await services.GetRequiredService<CrmRecordEditRules>().SetLeadStatusAsync(part, statusId) is { } refusal)
            {
                errors.Add(refusal.Value);
            }
        }

        if (Text("rating") is { } rating && Take(await CrmRecordArguments.FindRatingAsync(services, rating), errors) is { } value)
        {
            part.Rating = new TextField { Text = value };
        }

        part.Company = Text("company") is { } company ? new TextField { Text = company } : part.Company;
        part.ListName = Text("listName") is { } listName ? new TextField { Text = listName } : part.ListName;
    }

    private async Task ApplyOpportunityAsync(IServiceProvider services, OpportunityPart part, ContentTypeDefinition definition, List<string> errors)
    {
        if (!AIModuleTools.TryReadInt(_arguments, "probability", out var probability))
        {
            errors.Add("probability must be a whole number from 1 to 100.");
        }

        // A model that has nothing to give sends 0. Only a lost deal has no chance, and its stage says so.
        probability = probability == 0 ? null : probability;

        var stages = OpportunityStages.ForType(await services.GetRequiredService<INamedCatalog<OpportunityStage>>().GetAllAsync(), definition);

        // A new opportunity starts in the first stage. Left to the part's handler, that would drop a probability given here.
        var stageId = string.IsNullOrEmpty(part.StageId) ? OpportunityStages.First(stages)?.ItemId : part.StageId;

        if (Text("stage") is { } stage)
        {
            stageId = Take(CrmRecordArguments.FindStage(stages, stage), errors) ?? stageId;
        }

        if (stageId != part.StageId || probability is not null)
        {
            var refused = await services.GetRequiredService<CrmRecordEditRules>()
                .SetOpportunityStageAsync(part, definition, stageId, probability ?? part.Probability, probabilityTyped: probability is not null);

            errors.AddRange(refused.Select(error => error.Message.Value));
        }

        if (!AIModuleTools.TryReadDecimal(_arguments, "amount", out var amount) || amount < 0)
        {
            errors.Add("amount must be a number such as 1250.50, without a currency.");
        }
        else if (amount > 0)
        {
            part.Amount = new NumericField { Value = amount };
        }

        if (Text("closeDate") is { } closeDate)
        {
            if (DateOnly.TryParseExact(closeDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                part.CloseDate = new DateField { Value = day.ToDateTime(TimeOnly.MinValue) };
            }
            else
            {
                errors.Add("closeDate must be a day such as 2026-12-31.");
            }
        }

        if (Text("primaryContactId") is { } contactId)
        {
            var contact = await services.GetRequiredService<IContentManager>().GetAsync(contactId, VersionOptions.Published);

            if (contact is null || await services.GetRequiredService<CrmRecordTypes>().FindKindAsync(contact.ContentType) != CrmRecordTypes.Contact)
            {
                errors.Add($"no contact has the ID '{contactId}'.");
            }
            else
            {
                part.PrimaryContact = new ContentPickerField { ContentItemIds = [contactId] };
            }
        }
    }

    private async Task ApplyPersonAsync(IServiceProvider services, ContentItem item, OmnichannelContactPart part, ContentTypeDefinition definition, List<string> errors)
    {
        if (Text("timeZoneId") is { } timeZoneId)
        {
            part.TimeZoneId = TimeZoneIds.Normalize(timeZoneId);

            if (part.TimeZoneId is null)
            {
                errors.Add($"'{timeZoneId}' is not a time zone such as America/Los_Angeles.");
            }
        }

        var settings = definition.Parts.FirstOrDefault(entry => entry.PartDefinition.Name == nameof(OmnichannelContactPart))?.GetSettings<OmnichannelContactPartSettings>()
            ?? new OmnichannelContactPartSettings();

        if (!settings.AutoDetectTimeZone && settings.RequireTimeZone && string.IsNullOrEmpty(part.TimeZoneId))
        {
            errors.Add("the person's time zone is required: give timeZoneId.");
        }

        part.Apply();

        var writer = services.GetRequiredService<IContactMethodsWriter>();

        if (Text("addPhoneNumber") is { } number)
        {
            if (!services.GetRequiredService<IPhoneNumberService>().TryParse(number, null, out var parsed))
            {
                errors.Add($"'{number}' is not a phone number with its country code, such as +17025550104.");
            }
            else if (!await writer.TryAddPhoneNumberAsync(item, new ContactPhoneNumber { PhoneNumber = parsed.Value, Type = Text("phoneType") ?? ContactPhoneTypes.Cell }))
            {
                errors.Add($"the phone number {parsed.Value} can't be added to this record. It may have it already.");
            }
        }

        if (Text("addEmailAddress") is { } email && !await writer.TryAddEmailAddressAsync(item, email))
        {
            errors.Add($"the email address '{email}' can't be added to this record. It may have it already, or it isn't an address.");
        }
    }

    private async Task<UserPickerField> FindOwnerAsync(IServiceProvider services, List<string> errors, CancellationToken cancellationToken)
    {
        if (Text("owner") is not { } owner)
        {
            return null;
        }

        var (person, problem) = await services.GetRequiredService<PersonLookup>().FindPersonAsync(owner, _caller, cancellationToken);

        if (problem is not null)
        {
            errors.Add(problem);

            return null;
        }

        var field = new UserPickerField { UserIds = [person.UserId] };

        field.SetUserNames([person.UserName]);

        return field;
    }

    private void RefuseOthers(string[] names, bool belong, string what, List<string> errors)
    {
        if (!belong && names.FirstOrDefault(IsGiven) is { } name)
        {
            errors.Add($"{name} is for {what}.");
        }
    }

    // A model that has nothing to give sends empty text or 0.
    private bool IsGiven(string name)
        => Text(name) is not null || (AIModuleTools.TryReadDecimal(_arguments, name, out var number) && number is not null and not 0);

    private static string Take((string Value, string Problem) found, List<string> errors)
    {
        if (found.Problem is not null)
        {
            errors.Add(found.Problem);
        }

        return found.Value;
    }

    private string Text(string name)
        => AIModuleTools.ReadString(_arguments, name);
}
