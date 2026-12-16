using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Staff.AI;

/// <summary>
/// Sets a staff member's pay as the staff editor's Pay card does, through the same rules (<see cref="StaffPayRules"/>):
/// Hourly or Salary, dated hourly rates (optionally for one kind of work) and dated yearly salaries, the loaded hourly
/// cost and the commission percent. Like the card, it needs <see cref="StaffPermissions.ManageStaffPay"/>, a staff
/// member the caller may edit (their staff scope), a password confirmed within the last minutes (else it gives the
/// confirmation link and changes nothing), and, for the caller's own pay, a site that allows changing one's own pay.
/// The staff manager saves it, so the change is written to the staff member's history. Only the parts given change; the
/// answer shows the pay as stored.
/// </summary>
internal sealed class SetStaffPayTool : StaffManagementAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setStaffPay";

    private const string DateFormat = "yyyy-MM-dd";

    private static readonly string[] _changeNames = ["payBasis", "hourlyCost", "commissionRate", "rates", "addRates", "removeRates", "salaries", "addSalaries", "removeSalaries"];

    private const string RateItem = """
        {
          "type": "object",
          "properties": {
            "effectiveFrom": { "type": "string", "description": "The first day the rate applies, yyyy-MM-dd. Today when left out." },
            "hourlyRate": { "type": "number", "description": "The hourly rate, zero or more, such as 25.50." },
            "activityCodeId": { "type": "string", "description": "The kind of work (a Workforce activity code id) the rate is for; leave it out for all work." }
          },
          "required": ["hourlyRate"],
          "additionalProperties": false
        }
        """;

    private const string SalaryItem = """
        {
          "type": "object",
          "properties": {
            "effectiveFrom": { "type": "string", "description": "The first day the salary applies, yyyy-MM-dd. Today when left out." },
            "annualAmount": { "type": "number", "description": "The yearly amount, zero or more, such as 52000." }
          },
          "required": ["annualAmount"],
          "additionalProperties": false
        }
        """;

    private static readonly JsonElement _jsonSchema = Schema(
    $$"""
    {
      "type": "object",
      "properties": {
        "staffMemberId": { "type": "string", "description": "The staff member's id." },
        "employeeNumber": { "type": "string", "description": "The staff member's employee number, when the id is not known." },
        "name": { "type": "string", "description": "The staff member's name, when neither the id nor the employee number is known." },
        "payBasis": { "type": "string", "enum": ["Hourly", "Salary"], "description": "How the person is paid: by the hour at the dated rates, or a yearly salary at the dated salary rows." },
        "hourlyCost": { "type": ["number", "null"], "description": "The loaded cost of an hour of their work (pay, taxes and benefits), used to price labor; zero or more. null clears it." },
        "commissionRate": { "type": ["number", "null"], "description": "The commission on the sales they make, as a percent from 0 to 100, such as 5 for 5%. null clears it." },
        "rates": {
          "type": "array",
          "description": "Every hourly rate in full; replaces them all (an empty list removes them). Use addRates and removeRates to change a few.",
          "items": {{RateItem}}
        },
        "addRates": {
          "type": "array",
          "description": "Hourly rates to add, such as a raise from a day; a rate on the same first day for the same kind of work replaces it.",
          "items": {{RateItem}}
        },
        "removeRates": {
          "type": "array",
          "description": "Hourly rates to remove, by first day and kind of work.",
          "items": {
            "type": "object",
            "properties": {
              "effectiveFrom": { "type": "string", "description": "The rate's first day, yyyy-MM-dd." },
              "activityCodeId": { "type": "string", "description": "The kind of work the rate is for; leave it out for the general rate." }
            },
            "required": ["effectiveFrom"],
            "additionalProperties": false
          }
        },
        "salaries": {
          "type": "array",
          "description": "Every yearly salary in full; replaces them all (an empty list removes them). Use addSalaries and removeSalaries to change a few.",
          "items": {{SalaryItem}}
        },
        "addSalaries": {
          "type": "array",
          "description": "Yearly salaries to add; a salary on the same first day replaces it.",
          "items": {{SalaryItem}}
        },
        "removeSalaries": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The first days, yyyy-MM-dd, of the yearly salaries to remove."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets a staff member's pay as the Pay card does: Hourly or Salary, hourly rates (optionally per kind of work) and yearly salaries, each from a first day, the loaded hourly cost and the commission percent. Only the parts given change; add a raise with addRates or addSalaries. Pay is private: the user must have confirmed their password within the last minutes, otherwise nothing changes and the answer gives the confirmation link. A person can change their own pay only when the site allows it.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Task<bool> IsAllowedAsync(IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => HasAsync(services, caller, StaffPermissions.ManageStaffPay);

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        // Pay is private, as on the Pay card: nothing is read or changed until the password is confirmed.
        if (await PasswordConfirmationRequests.DescribeUnconfirmedAsync(services.GetService<IHttpContextAccessor>()?.HttpContext, "Pay", cancellationToken) is { } unconfirmed)
        {
            return "Nothing was saved. " + unconfirmed;
        }

        var scopeService = services.GetRequiredService<IStaffScopeService>();
        var (staff, error) = await FindStaffAsync(arguments, services, person => scopeService.CanManageAsync(caller, person, cancellationToken), cancellationToken);

        if (error is not null)
        {
            return "Nothing was saved: " + error;
        }

        if (!_changeNames.Any(name => Has(arguments, name)))
        {
            return "Nothing was saved: give at least one part of the pay to change.";
        }

        if (!await StaffPayRules.MayChangePayOfAsync(services.GetServices<IStaffOwnPayPolicy>(), caller, staff, cancellationToken))
        {
            return "Nothing was saved: you can't change your own pay. The site's settings don't allow it; ask someone else who manages pay.";
        }

        if (Has(arguments, "rates") && (Has(arguments, "addRates") || Has(arguments, "removeRates")))
        {
            return "Nothing was saved: give rates, or addRates and removeRates, not both.";
        }

        if (Has(arguments, "salaries") && (Has(arguments, "addSalaries") || Has(arguments, "removeSalaries")))
        {
            return "Nothing was saved: give salaries, or addSalaries and removeSalaries, not both.";
        }

        var today = await GetTodayAsync(services);
        var existing = staff.TryGet<StaffPayRates>(out var stored) && stored is not null ? stored : new StaffPayRates();
        var errors = new List<string>();
        var basis = StaffPayRules.Offered(existing.PayBasis);

        if (ReadString(arguments, "payBasis") is { } basisText)
        {
            if (!Enum.TryParse<StaffPayBasis>(basisText, ignoreCase: true, out var parsed) || parsed is not (StaffPayBasis.Hourly or StaffPayBasis.Salary))
            {
                errors.Add("payBasis must be Hourly or Salary.");
            }
            else
            {
                basis = parsed;
            }
        }

        var hourlyCost = Has(arguments, "hourlyCost") ? ReadAmount(arguments, "hourlyCost", "hourlyCost", errors) : existing.HourlyCost;
        var commissionRate = Has(arguments, "commissionRate") ? ReadAmount(arguments, "commissionRate", "commissionRate", errors) : existing.CommissionRate;

        // A salary kept before salaries were dated becomes a row from today, as the Pay card dates it when next saved.
        var rates = (existing.Rates ?? []).Where(rate => rate is not null).ToList();
        var salaries = (existing.Salaries ?? []).Where(salary => salary is not null).ToList();

        if (salaries.Count == 0 && existing.AnnualSalary is { } legacy)
        {
            salaries.Add(new StaffSalary { EffectiveFrom = today, AnnualAmount = legacy });
        }

        if (Has(arguments, "rates"))
        {
            rates = ReadRates(arguments, "rates", today, errors);
        }

        foreach (var rate in Has(arguments, "addRates") ? ReadRates(arguments, "addRates", today, errors) : [])
        {
            rates.RemoveAll(item => item.EffectiveFrom == rate.EffectiveFrom && item.ActivityCodeId == rate.ActivityCodeId);
            rates.Add(rate);
        }

        foreach (var (day, activityCodeId) in ReadRateKeys(arguments, errors))
        {
            if (rates.RemoveAll(item => item.EffectiveFrom == day && item.ActivityCodeId == activityCodeId) == 0)
            {
                errors.Add($"No hourly rate starts on {day.ToString(DateFormat, CultureInfo.InvariantCulture)}{(activityCodeId is null ? string.Empty : $" for the kind of work '{activityCodeId}'")}.");
            }
        }

        if (Has(arguments, "salaries"))
        {
            salaries = ReadSalaries(arguments, "salaries", today, errors);
        }

        foreach (var salary in Has(arguments, "addSalaries") ? ReadSalaries(arguments, "addSalaries", today, errors) : [])
        {
            salaries.RemoveAll(item => item.EffectiveFrom == salary.EffectiveFrom);
            salaries.Add(salary);
        }

        foreach (var day in ReadDates(arguments, "removeSalaries", errors))
        {
            if (salaries.RemoveAll(item => item.EffectiveFrom == day) == 0)
            {
                errors.Add($"No yearly salary starts on {day.ToString(DateFormat, CultureInfo.InvariantCulture)}.");
            }
        }

        if (errors.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", errors);
        }

        var problems = StaffPayRules.Validate(rates, salaries, hourlyCost, commissionRate);

        if (problems.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", problems.Select(Describe));
        }

        staff.Put(StaffPayRules.Build(existing, basis, hourlyCost, commissionRate, rates, salaries));

        var manager = services.GetRequiredService<IStaffMemberManager>();
        var validation = await manager.ValidateAsync(staff, cancellationToken);

        if (!validation.Succeeded)
        {
            // A refused change leaves the loaded staff member's pay as it was, so a later change doesn't save it.
            if (stored is null)
            {
                staff.Remove<StaffPayRates>();
            }
            else
            {
                staff.Put(stored);
            }

            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(item => item.ErrorMessage).Where(message => !string.IsNullOrEmpty(message)));
        }

        await manager.UpdateAsync(staff, cancellationToken: cancellationToken);

        var pay = staff.TryGet<StaffPayRates>(out var saved) ? saved : new StaffPayRates();

        return Json(new
        {
            id = staff.ItemId,
            displayName = staff.DisplayName,
            pay = new
            {
                payBasis = pay.PayBasis.ToString(),
                hourlyCost = pay.HourlyCost,
                commissionRate = pay.CommissionRate,
                rates = pay.Rates.Select(rate => new { effectiveFrom = Date(rate.EffectiveFrom), hourlyRate = rate.HourlyRate, activityCodeId = rate.ActivityCodeId }),
                salaries = pay.Salaries.Select(salary => new { effectiveFrom = Date(salary.EffectiveFrom), annualAmount = salary.AnnualAmount }),
                rateToday = pay.RateOn(today),
                salaryToday = pay.SalaryOn(today),
            },
            message = "The pay has been saved and written to the staff member's history.",
        });
    }

    private static string Describe(StaffPayProblem problem)
        => problem switch
        {
            StaffPayProblem.NegativeRate => "Each hourly rate must be zero or more.",
            StaffPayProblem.NegativeSalary => "Each yearly salary must be zero or more.",
            StaffPayProblem.SameFirstDay => "Two rows start on the same day; keep one.",
            StaffPayProblem.NegativeHourlyCost => "hourlyCost must be zero or more.",
            _ => "commissionRate must be a percent from 0 to 100.",
        };

    private static decimal? ReadAmount(AIFunctionArguments arguments, string name, string label, List<string> errors)
    {
        if (ReadString(arguments, name) is not { } text)
        {
            return null;
        }

        if (StaffPayRules.Parse(text) is { } value)
        {
            return value;
        }

        errors.Add($"{label} must be a number, such as 25.50.");

        return null;
    }

    private static List<StaffPayRate> ReadRates(AIFunctionArguments arguments, string name, DateOnly today, List<string> errors)
    {
        var rates = new List<StaffPayRate>();

        foreach (var row in Rows(arguments, name, errors))
        {
            if (!TryReadDay(row, today, name, errors, out var day))
            {
                continue;
            }

            if (Amount(row, "hourlyRate") is not { } rate)
            {
                errors.Add($"Each entry of {name} needs an hourlyRate, such as 25.50.");

                continue;
            }

            rates.Add(new StaffPayRate
            {
                EffectiveFrom = day,
                HourlyRate = rate,
                ActivityCodeId = Text(row, "activityCodeId"),
            });
        }

        return rates;
    }

    private static List<StaffSalary> ReadSalaries(AIFunctionArguments arguments, string name, DateOnly today, List<string> errors)
    {
        var salaries = new List<StaffSalary>();

        foreach (var row in Rows(arguments, name, errors))
        {
            if (!TryReadDay(row, today, name, errors, out var day))
            {
                continue;
            }

            if (Amount(row, "annualAmount") is not { } amount)
            {
                errors.Add($"Each entry of {name} needs an annualAmount, such as 52000.");

                continue;
            }

            salaries.Add(new StaffSalary { EffectiveFrom = day, AnnualAmount = amount });
        }

        return salaries;
    }

    private static List<(DateOnly Day, string ActivityCodeId)> ReadRateKeys(AIFunctionArguments arguments, List<string> errors)
    {
        var keys = new List<(DateOnly Day, string ActivityCodeId)>();

        foreach (var row in Rows(arguments, "removeRates", errors))
        {
            if (Text(row, "effectiveFrom") is { } text && DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                keys.Add((day, Text(row, "activityCodeId")));
            }
            else
            {
                errors.Add("Each entry of removeRates needs its effectiveFrom as yyyy-MM-dd.");
            }
        }

        return keys;
    }

    private static List<DateOnly> ReadDates(AIFunctionArguments arguments, string name, List<string> errors)
    {
        var dates = new List<DateOnly>();

        if (ReadElement(arguments, name) is not { } element)
        {
            return dates;
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{name} must be a list of dates, yyyy-MM-dd.");

            return dates;
        }

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(item.GetString(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                dates.Add(day);
            }
            else
            {
                errors.Add($"'{item}' in {name} is not a date in the form yyyy-MM-dd.");
            }
        }

        return dates;
    }

    private static IEnumerable<JsonElement> Rows(AIFunctionArguments arguments, string name, List<string> errors)
    {
        if (ReadElement(arguments, name) is not { } element || element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return [];
        }

        if (element.ValueKind != JsonValueKind.Array || element.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.Object))
        {
            errors.Add($"{name} must be a list of objects.");

            return [];
        }

        return [.. element.EnumerateArray()];
    }

    private static bool TryReadDay(JsonElement row, DateOnly today, string name, List<string> errors, out DateOnly day)
    {
        day = today;

        if (Text(row, "effectiveFrom") is not { } text)
        {
            return true;
        }

        if (DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return true;
        }

        errors.Add($"'{text}' in {name} is not a date in the form yyyy-MM-dd.");

        return false;
    }

    private static string Text(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString().Trim()
            : null;

    private static decimal? Amount(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetDecimal(out var number) => StaffPayRules.Round(number),
            JsonValueKind.String => StaffPayRules.Parse(value.GetString()),
            _ => null,
        };
    }
}
