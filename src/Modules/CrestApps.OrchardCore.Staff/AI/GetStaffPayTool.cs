using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Staff.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Staff.AI;

/// <summary>
/// Returns what one staff member is paid, as the Pay card of their profile shows it. Like the card, it asks for the
/// password of whoever wants to see it.
/// </summary>
internal sealed class GetStaffPayTool : StaffManagementAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getStaffPay";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "staffMemberId": {
          "type": "string",
          "description": "The staff member's id."
        },
        "employeeNumber": {
          "type": "string",
          "description": "The staff member's employee (badge) number, when the id is not known."
        },
        "name": {
          "type": "string",
          "description": "The staff member's name, or part of it, when neither the id nor the employee number is known. When several people match, they are listed with their ids."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns what one staff member is paid: by the hour or a salary, the hourly rates and salaries with the day each starts, the cost of an hour and the commission rate. Find the person by id, employee number or name.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var (staff, error) = await FindStaffAsync(arguments, services, cancellationToken);

        if (error is not null)
        {
            return error;
        }

        if (!staff.TryGet<StaffPayRates>(out var rates) || rates is null)
        {
            return $"{staff.DisplayName} has no pay rates on file.";
        }

        return Json(new
        {
            id = staff.ItemId,
            displayName = staff.DisplayName,
            payBasis = rates.PayBasis.ToString(),
            currency = rates.Currency,
            rates = (rates.Rates ?? []).Where(rate => rate is not null).OrderBy(rate => rate.EffectiveFrom).Select(rate => new
            {
                effectiveFrom = Date(rate.EffectiveFrom),
                hourlyRate = rate.HourlyRate,
                activityCodeId = rate.ActivityCodeId,
            }),
            salaries = (rates.Salaries ?? []).Where(salary => salary is not null).OrderBy(salary => salary.EffectiveFrom).Select(salary => new
            {
                effectiveFrom = Date(salary.EffectiveFrom),
                annualAmount = salary.AnnualAmount,
            }),
            annualSalary = rates.AnnualSalary,
            hourlyCost = rates.HourlyCost,
            commissionRate = rates.CommissionRate,
        });
    }
}
