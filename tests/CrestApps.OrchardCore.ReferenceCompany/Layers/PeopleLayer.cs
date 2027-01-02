using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.Checks;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.ReferenceCompany.Layers;

/// <summary>
/// Hours and pay: time clock punches and time sheets, time off, pay profiles with pay items and garnishments, and six finished
/// pay runs. Everything happens in the order it happened, each step at its own time, through the same services the site uses.
/// </summary>
internal sealed class PeopleLayer : ReferenceLayer
{
    private const string PayrollClerk = "paul.novak";
    private const string PayrollApprover = "grace.holloway";
    private const string PayrollClerkName = "Paul Novak";
    private const string VacationName = "Vacation";
    private const string SickName = "Sick";

    public override string Name => ReferenceLayers.People;

    public override IReadOnlyList<string> Requires => [ReferenceLayers.Core];

    public override IReadOnlyList<string> Features =>
    [
        StaffConstants.Features.Compensation,
        WorkforceConstants.Features.Workforce,
        WorkforceConstants.Features.TimeOff,
        WorkforceConstants.Features.TimeClock,
        BankingConstants.Features.Banking,
        ChecksConstants.Features.Checks,
        DisbursementsConstants.Features.Disbursements,
        DisbursementsConstants.Features.DirectDeposit,
        AchOriginationConstants.Features.AchOrigination,
        TaxationConstants.Feature.IncomeTaxUnitedStates,
        PayrollConstants.Features.Payroll,
        PayrollConstants.Features.UnitedStates,
        PayrollConstants.Features.Garnishments,
        PayrollConstants.Features.SelfService,
    ];

    public override async Task SeedAsync(ReferenceSeedContext context)
    {
        var tables = context.Tables;
        var rules = tables.ReadJson<PeopleRules>("people");

        context.MoveTo(rules.FirstPeriod.AddDays(-3).ToDateTime(new TimeOnly(9, 0)));

        await context.InTenantAsync(services => OrchardTestHost.RunHarvestedRecipeAsync(services, "IncomeTaxUnitedStatesFederal2026"));
        await context.RunStepsAsync([.. CreateSetup(tables, rules)]);
        await context.InTenantAsync(services => SetUpPeopleAsync(services, tables, rules));
        await context.RunStepsAsync([.. CreateProfiles(tables, rules)]);

        // A stable sort: what happened at the same minute stays in the order it is listed in.
        foreach (var (time, step) in GetHistory(tables, rules).Where(entry => entry.Time <= context.Options.Moment).OrderBy(entry => entry.Time))
        {
            context.MoveTo(time);
            await context.InTenantAsync(step);
        }

        context.MoveTo(context.Options.Moment);
    }

    public override async Task ReadStateAsync(IServiceProvider services, CompanyState state)
    {
        var codes = (await services.GetRequiredService<IPayCodeManager>().GetAllAsync()).ToDictionary(code => code.ItemId, code => code.Code, StringComparer.Ordinal);
        var balances = services.GetRequiredService<ITimeOffBalanceService>();

        foreach (var sheet in await services.ReadDocumentsAsync<Timesheet>(WorkforceConstants.CollectionName))
        {
            state.Add("timesheets", $"{sheet.WorkerId}:{sheet.PeriodStart:yyyy-MM-dd}", new
            {
                sheet.WorkerId,
                sheet.PeriodStart,
                Status = sheet.Status.ToString(),
                sheet.RejectionReason,
                sheet.DecidedBy,
                sheet.OpenExceptions,
                IsPaid = sheet.ExportBatchIds.Count > 0,
                Lines = sheet.Lines
                    .Select(line => new { line.Date, Code = codes.GetValueOrDefault(line.PayCodeId), line.Hours, line.Note })
                    .OrderBy(line => line.Date)
                    .ThenBy(line => line.Code, StringComparer.Ordinal),
            }, sheet.ItemId);
        }

        foreach (var request in await services.ReadDocumentsAsync<TimeOffRequest>(WorkforceConstants.CollectionName))
        {
            state.Add("timeOff", $"{request.WorkerId}:{request.StartDate:yyyy-MM-dd}", new
            {
                request.WorkerId,
                request.TypeId,
                request.StartDate,
                request.EndDate,
                request.Amount,
                Status = request.Status.ToString(),
                request.Reason,
                request.DecidedBy,
                request.DecisionNote,
            }, request.ItemId);
        }

        foreach (var staff in await services.GetRequiredService<IStaffMemberManager>().GetAllAsync())
        {
            var pay = staff.TryGet<StaffPayRates>(out var rates) ? rates : null;

            state.Add("pay", staff.ItemId, new { Basis = pay?.PayBasis.ToString(), pay?.Rates, pay?.Salaries });

            var (_, entries) = await balances.PageLedgerAsync(staff.ItemId, policyId: null, 0, 1000);

            if (entries.Count > 0)
            {
                state.Add("timeOffLedger", staff.ItemId, new
                {
                    Entries = entries
                        .Select(entry => new { entry.PolicyId, entry.EffectiveDate, Kind = entry.Kind.ToString(), entry.Amount, entry.Note })
                        .OrderBy(entry => entry.EffectiveDate)
                        .ThenBy(entry => entry.PolicyId, StringComparer.Ordinal)
                        .ThenBy(entry => entry.Kind, StringComparer.Ordinal)
                        .ThenBy(entry => entry.Amount),
                });
            }
        }

        foreach (var profile in await services.ReadDocumentsAsync<EmployeePayProfile>(PayrollConstants.CollectionName))
        {
            state.Add("payProfiles", profile.ItemId, new
            {
                profile.StaffMemberId,
                Status = profile.Status.ToString(),
                OvertimeStatus = profile.OvertimeStatus.ToString(),
                TaxIdHint = profile.TaxId?.Hint,
                profile.HomeAddress,
                Elections = profile.Elections.Select(election => new { election.Jurisdiction, election.EffectiveFrom, election.Values }),
                Distribution = profile.Distribution.Select(row => new { Method = row.Method.ToString(), row.BankAccountId, Split = row.Split.ToString() }),
            });
        }

        foreach (var item in await services.ReadDocumentsAsync<EmployeePayItem>(PayrollConstants.CollectionName))
        {
            state.Add("payItems", item.ItemId, new { item.ProfileId, Code = codes.GetValueOrDefault(item.PayCodeId), item.Amount, item.Percent, item.Goal, item.PaidTowardGoal, item.ArrearsBalance });
        }

        foreach (var order in await services.ReadDocumentsAsync<GarnishmentOrder>(PayrollConstants.CollectionName))
        {
            state.Add("garnishments", order.ItemId, new { order.ProfileId, Type = order.Type.ToString(), order.CaseNumber, order.Amount, order.Withheld, order.StartDate, Status = order.Status.ToString(), Remittances = order.Remittances.Count(remittance => !remittance.Voided) });
        }

        foreach (var account in await services.ReadDocumentsAsync<BankAccount>(BankingConstants.CollectionName))
        {
            state.Add("bankAccounts", account.ItemId, new { account.Name, Owner = account.Owner.ToString(), Status = account.Status.ToString(), account.AccountNumberLastFour });
        }

        var statements = (await services.ReadDocumentsAsync<PayStatement>(PayrollConstants.CollectionName)).ToLookup(statement => statement.RunId, StringComparer.Ordinal);
        var inputs = (await services.ReadDocumentsAsync<PayRunInput>(PayrollConstants.CollectionName)).ToLookup(input => input.RunId, StringComparer.Ordinal);

        foreach (var run in await services.ReadDocumentsAsync<PayRun>(PayrollConstants.CollectionName))
        {
            state.Add("payRuns", $"{run.Type}:{run.PeriodStart:yyyy-MM-dd}:{run.Number}", new
            {
                run.Title,
                Type = run.Type.ToString(),
                run.PeriodStart,
                run.PeriodEnd,
                run.PayDate,
                Status = run.Status.ToString(),
                run.PreparedBy,
                run.ProcessedBy,
                run.Totals.Gross,
                run.Totals.Net,
                run.Totals.CashNeeded,
                Issues = run.Issues.Select(issue => new { issue.StaffMemberId, issue.Message, issue.IsBlocker }).OrderBy(issue => issue.StaffMemberId, StringComparer.Ordinal).ThenBy(issue => issue.Message, StringComparer.Ordinal),
                Inputs = inputs[run.ItemId].Select(input => new { input.StaffMemberId, Code = codes.GetValueOrDefault(input.PayCodeId), input.Hours, input.Amount, input.Note }).OrderBy(input => input.StaffMemberId, StringComparer.Ordinal).ThenBy(input => input.Code, StringComparer.Ordinal).ThenBy(input => input.Amount),
                Statements = statements[run.ItemId].OrderBy(statement => statement.StaffMemberId, StringComparer.Ordinal).Select(statement => new
                {
                    statement.StaffMemberId,
                    Status = statement.Status.ToString(),
                    statement.Gross,
                    statement.Net,
                    Lines = statement.Lines.Select(line => new { Type = line.Type.ToString(), Code = codes.GetValueOrDefault(line.PayCodeId ?? string.Empty) ?? line.TaxCode, line.Hours, line.Rate, line.Amount }),
                    Payments = statement.Payments.Select(payment => new { Method = payment.Method.ToString(), payment.Amount }),
                }),
            }, run.ItemId);
        }
    }

    private static string GetStaffId(string key)
        => ReferenceId.For("staff", key);

    private static string GetProfileId(string key)
        => ReferenceId.For("pay-profile", key);

    private static string GetStaffName(ReferenceTables tables, string key)
    {
        var person = tables.Find("staff", key);

        return $"{person["firstName"]} {person["lastName"]}";
    }

    private static IEnumerable<JsonObject> CreateSetup(ReferenceTables tables, PeopleRules rules)
    {
        yield return new JsonObject
        {
            ["name"] = PayrollConstants.PayCodesRecipeStepName,
            ["Codes"] = new JsonArray(
                CreateCode("HPAY", "Company holiday", "Earning", "PaidTimeOff"),
                CreateCode("SICK", "Sick pay", "Earning", "PaidTimeOff"),
                CreateCode("401K", "401(k) retirement plan", "Deduction", "Contribution", new JsonObject
                {
                    ["Calculation"] = "PercentOfEarnings",
                    ["TaxTreatment"] = new JsonObject { ["IncomeTax"] = "Exempt" },
                    ["YearLimits"] = new JsonArray(new JsonObject { ["EffectiveFrom"] = "2026-01-01", ["Amount"] = 24500 }),
                    ["Priority"] = 20,
                }),
                CreateCode("MED", "Health insurance", "Deduction", "Contribution", new JsonObject { ["Priority"] = 10 }),
                CreateCode("CSUP", "Child support", "Deduction", "Garnishment")),
        };
        yield return new JsonObject
        {
            ["name"] = PayrollConstants.PaySchedulesRecipeStepName,
            ["Schedules"] = new JsonArray(new JsonObject
            {
                ["ItemId"] = ReferenceId.For("pay-schedule", "biweekly"),
                ["Name"] = rules.Schedule.Name,
                ["Frequency"] = "Biweekly",
                ["AnchorDate"] = Format(rules.Schedule.Anchor),
                ["WeekStart"] = "Sunday",
                ["PayDateRule"] = "DaysAfterPeriodEnd",
                ["PayDateOffsetDays"] = rules.Schedule.PayDateDaysAfterPeriod,
                ["NonBusinessDayShift"] = "Before",
                ["ApprovalLeadDays"] = 2,
                ["Enabled"] = true,
            }),
        };
        yield return new JsonObject
        {
            ["name"] = "WorkforceTimeClock",
            ["Policies"] = new JsonArray(new JsonObject
            {
                ["ItemId"] = ReferenceId.For("time-clock-policy", "company"),
                ["Name"] = "Company time clock",
                ["payPeriodsName"] = rules.Schedule.Name,
                ["teamNames"] = new JsonArray(tables.Find("teams", "company")["name"]),
                ["AutoMealAfterHours"] = rules.MealAfterHours,
                ["AutoMealMinutes"] = rules.MealMinutes,
                ["WeeklyOvertimeHours"] = rules.WeeklyOvertimeHours,
                ["Holidays"] = ReferenceSeedContext.Array(rules.Holidays.Select(day => JsonValue.Create(Format(day)))),
                ["Enabled"] = true,
            }),
        };
        yield return new JsonObject
        {
            ["name"] = "WorkforceTimeOff",
            ["Types"] = new JsonArray(
                CreateTimeOffType("vacation", VacationName, "PTO", requiresBalance: true, rules),
                CreateTimeOffType("sick", SickName, "SICK", requiresBalance: false, rules)),
            ["Policies"] = new JsonArray(new JsonObject
            {
                ["ItemId"] = ReferenceId.For("time-off-policy", "vacation"),
                ["Name"] = VacationName,
                ["typeName"] = VacationName,
                ["teamNames"] = new JsonArray(tables.Find("teams", "company")["name"]),
                ["AccrualMethod"] = "None",
                ["Enabled"] = true,
            }),
        };
        yield return new JsonObject
        {
            ["name"] = BankingConstants.RecipeStepName,
            ["Accounts"] = ReferenceSeedContext.Array([
                CreateBankAccount("company", "Operating account", rules.Employer.LegalName, rules.Employer.BankAccount, rules, owner: null),
                .. tables["pay"].Where(row => row["bankAccount"] is not null).Select(row => CreateBankAccount(row.Key, $"{tables.Find("staff", row.Key)["firstName"]}'s checking", GetStaffName(tables, row.Key), row["bankAccount"], rules, GetStaffId(row.Key))),
            ]),
        };
        yield return new JsonObject
        {
            ["name"] = AchOriginationConstants.ProfilesRecipeStepName,
            ["Originators"] = new JsonArray(new JsonObject
            {
                ["ItemId"] = ReferenceId.For("ach-originator", "company"),
                ["Name"] = "Payroll",
                ["IsEnabled"] = true,
                ["BankAccountId"] = ReferenceId.For("bank-account", "company"),
                ["ImmediateDestination"] = rules.Employer.RoutingNumber,
                ["ImmediateDestinationName"] = "EXAMPLE BANK",
                ["ImmediateOrigin"] = "1001234567",
                ["ImmediateOriginName"] = "HARBOR PINE SUPPLY",
                ["CompanyName"] = "HARBOR PINE",
                ["CompanyIdentification"] = "1001234567",
                ["CompanyEntryDescription"] = "PAYROLL",
            }),
        };
        yield return new JsonObject
        {
            ["name"] = TaxationConstants.IncomeTaxRulesRecipeStepName,
            ["Rules"] = new JsonArray(new JsonObject
            {
                ["ItemId"] = ReferenceId.For("income-tax-rule", "us-tx-sui"),
                ["TaxCode"] = "US-TX-SUI",
                ["Name"] = "Texas unemployment (SUI)",
                ["Jurisdiction"] = "US-TX",
                ["Category"] = "Unemployment",
                ["Payer"] = "Employer",
                ["EffectiveFrom"] = "2026-01-01",
                ["EffectiveTo"] = "2027-12-31",
                ["Enabled"] = true,
                ["Source"] = "FlatRate",
                ["Method"] = "Percentage",
                ["Rate"] = 2.7,
                ["PayerValue"] = "Rate",
                ["WageBase"] = 9000,
            }),
        };
        yield return new JsonObject
        {
            ["name"] = PayrollConstants.EmployersRecipeStepName,
            ["Employers"] = new JsonArray(new JsonObject
            {
                ["ItemId"] = ReferenceId.For("employer", "company"),
                ["Name"] = rules.Employer.Name,
                ["LegalName"] = rules.Employer.LegalName,
                ["TaxId"] = rules.Employer.TaxId,
                ["Address"] = CreateAddress(rules.Employer.Street, rules.Employer.City, rules.Employer.Region, rules.Employer.PostalCode),
                ["CountryPack"] = "US",
                ["Currency"] = "USD",
                ["FundingBankAccountId"] = ReferenceId.For("bank-account", "company"),
                ["SignatoryName"] = GetStaffName(tables, "grace-holloway"),
                ["SignatoryTitle"] = "Owner",
                ["ContactName"] = PayrollClerkName,
                ["ContactEmail"] = "payroll@harborpine.example.com",
                ["ContactPhone"] = "+15125550190",
                ["Registrations"] = new JsonArray(
                    new JsonObject { ["Jurisdiction"] = "US", ["Agency"] = "Internal Revenue Service", ["AccountId"] = rules.Employer.TaxId, ["DepositFrequency"] = "Monthly" },
                    new JsonObject { ["Jurisdiction"] = "US-TX", ["Agency"] = "Texas Workforce Commission", ["AccountId"] = "99-999999-9", ["DepositFrequency"] = "Quarterly" }),
                ["TaxValues"] = new JsonArray(new JsonObject { ["TaxCode"] = "US-TX-SUI", ["Rates"] = new JsonArray(new JsonObject { ["EffectiveFrom"] = "2026-01-01", ["Rate"] = 2.7 }) }),
                ["Status"] = "Active",
            }),
        };
    }

    private static IEnumerable<JsonObject> CreateProfiles(ReferenceTables tables, PeopleRules rules)
    {
        // The one who starts later gets a profile when they start, which nobody finished.
        yield return CreateProfilesStep(tables, rules, tables["pay"].Where(row => tables.Find("staff", row.Key).Date("hireDate") < rules.FirstPeriod));
        yield return new JsonObject
        {
            ["name"] = PayrollConstants.PayItemsRecipeStepName,
            ["Items"] = ReferenceSeedContext.Array(tables["pay-items"].Select(row => new JsonObject
            {
                ["ItemId"] = ReferenceId.For("pay-item", row.Key),
                ["ProfileId"] = GetProfileId(row["staff"]),
                ["PayCode"] = row["code"],
                ["Amount"] = row.NumberOrNull("amount"),
                ["Percent"] = row.NumberOrNull("percent"),
                ["StartDate"] = row["startsOn"],
                ["Goal"] = row.NumberOrNull("goal"),
                ["EmployerMatchPercent"] = row.NumberOrNull("matchPercent"),
                ["EmployerMatchLimitPercent"] = row.NumberOrNull("matchLimitPercent"),
                ["Note"] = row["note"],
            })),
        };
    }

    private static JsonObject CreateProfilesStep(ReferenceTables tables, PeopleRules rules, IEnumerable<ReferenceRow> people)
        => new()
        {
            ["name"] = PayrollConstants.PayProfilesRecipeStepName,
            ["Profiles"] = ReferenceSeedContext.Array(people.Select(row => CreateProfile(tables, rules, row))),
        };

    private static JsonObject CreateProfile(ReferenceTables tables, PeopleRules rules, ReferenceRow row)
    {
        var from = tables.Find("staff", row.Key).Date("hireDate") is { } hired && hired > new DateOnly(2026, 1, 1) ? hired : new DateOnly(2026, 1, 1);
        var profile = new JsonObject
        {
            ["ItemId"] = GetProfileId(row.Key),
            ["StaffMemberId"] = GetStaffId(row.Key),
            ["EmployerId"] = ReferenceId.For("employer", "company"),
            ["PayScheduleId"] = ReferenceId.For("pay-schedule", "biweekly"),
            ["WorkerType"] = "Employee",
            ["OvertimeStatus"] = row["overtimeStatus"],
            ["Status"] = "Active",
        };

        if (row["taxId"] is null)
        {
            return profile;
        }

        profile["TaxId"] = row["taxId"];
        profile["HomeAddress"] = CreateAddress(row["street"], rules.Employer.City, rules.Employer.Region, row["postalCode"]);
        profile["Elections"] = new JsonArray(
            new JsonObject { ["Jurisdiction"] = "US", ["EffectiveFrom"] = Format(from), ["Values"] = new JsonObject { ["FormYear"] = "2020", ["FilingStatus"] = row["filingStatus"] } },
            new JsonObject { ["Jurisdiction"] = "US-TX", ["EffectiveFrom"] = Format(from), ["Values"] = new JsonObject() });
        profile["Distribution"] = new JsonArray(row["method"] == "Check"
            ? new JsonObject { ["Method"] = "Check", ["Split"] = "Remainder" }
            : new JsonObject { ["Method"] = "BankAccount", ["BankAccountId"] = ReferenceId.For("bank-account", row.Key), ["Split"] = "Remainder" });

        return profile;
    }

    private static JsonObject CreateCode(string code, string name, string type, string kind, JsonObject settings = null)
    {
        var node = new JsonObject
        {
            ["ItemId"] = ReferenceId.For("pay-code", code),
            ["Code"] = code,
            ["Name"] = name,
            ["Class"] = type,
            ["Kind"] = kind,
            ["Multiplier"] = 1,
            ["Enabled"] = true,
        };

        if (settings is not null)
        {
            node["Properties"] = new JsonObject { ["PayrollPayCodeSettings"] = settings };
        }

        return node;
    }

    private static JsonObject CreateTimeOffType(string key, string name, string payCode, bool requiresBalance, PeopleRules rules)
        => new()
        {
            ["ItemId"] = ReferenceId.For("time-off-type", key),
            ["Name"] = name,
            ["Unit"] = "Hours",
            ["HoursPerDay"] = rules.VacationDayHours,
            ["IsPaid"] = true,
            ["RequiresBalance"] = requiresBalance,
            ["PayCode"] = payCode,
            ["Enabled"] = true,
        };

    private static JsonObject CreateBankAccount(string key, string name, string holder, string number, PeopleRules rules, string owner)
    {
        var account = new JsonObject
        {
            ["ItemId"] = ReferenceId.For("bank-account", key),
            ["Name"] = name,
            ["HolderName"] = holder,
            ["Kind"] = "Checking",
            ["Country"] = "US",
            ["Currency"] = "USD",
            ["BankName"] = "Example Bank",
            ["RoutingNumber"] = rules.Employer.RoutingNumber,
            ["AccountNumber"] = number,
            ["Status"] = "Verified",
        };

        if (owner is not null)
        {
            account["OwnerKind"] = "Staff";
            account["OwnerId"] = owner;
        }

        return account;
    }

    private static JsonObject CreateAddress(string street, string city, string region, string postalCode)
        => new()
        {
            ["AddressLine1"] = street,
            ["City"] = city,
            ["Region"] = region,
            ["PostalCode"] = postalCode,
            ["Country"] = "US",
        };

    private static string Format(DateOnly day)
        => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateOnly ParseDay(string value)
        => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task SetUpPeopleAsync(IServiceProvider services, ReferenceTables tables, PeopleRules rules)
    {
        var manager = services.GetRequiredService<IStaffMemberManager>();
        var balances = services.GetRequiredService<ITimeOffBalanceService>();

        foreach (var row in tables["pay"])
        {
            var staff = await manager.FindByIdAsync(GetStaffId(row.Key));
            var hired = staff.HireDate > new DateOnly(2026, 1, 1) ? staff.HireDate.Value : new DateOnly(2026, 1, 1);
            var pay = new StaffPayRates { Currency = "USD", PayBasis = Enum.Parse<StaffPayBasis>(row["basis"]) };

            if (pay.PayBasis == StaffPayBasis.Salary)
            {
                pay.Salaries.Add(new StaffSalary { EffectiveFrom = hired, AnnualAmount = row.Number("amount") });
            }
            else
            {
                pay.Rates.Add(new StaffPayRate { EffectiveFrom = hired, HourlyRate = row.Number("amount") });

                if (row["raise"]?.Split(':') is { } raise)
                {
                    pay.Rates.Add(new StaffPayRate { EffectiveFrom = ParseDay(raise[0]), HourlyRate = decimal.Parse(raise[1], CultureInfo.InvariantCulture) });
                }
            }

            staff.Put(pay);

            // The one who left works until their last day comes.
            if (staff.TerminationDate > rules.FirstPeriod)
            {
                staff.Status = StaffStatus.Active;
            }

            await manager.UpdateAsync(staff);

            if (row.Number("vacationHours") is > 0m and var hours)
            {
                Check(row, (await balances.AdjustAsync(new TimeOffAdjustment
                {
                    WorkerId = staff.ItemId,
                    PolicyId = ReferenceId.For("time-off-policy", "vacation"),
                    Kind = TimeOffLedgerKind.Opening,
                    Amount = hours,
                    EffectiveDate = rules.FirstPeriod,
                    Note = "Carried over from the spreadsheet",
                }, GetStaffName(tables, "hannah-okafor"))).Errors);
            }
        }
    }

    private static IEnumerable<(DateTime Time, Func<IServiceProvider, Task> Step)> GetHistory(ReferenceTables tables, PeopleRules rules)
    {
        foreach (var row in tables["time-off"])
        {
            yield return (row.Time("requestedAt").Value, services => RequestTimeOffAsync(services, tables, row));

            if (row.Time("decidedAt") is { } decidedAt)
            {
                yield return (decidedAt, services => DecideTimeOffAsync(services, tables, row));
            }
        }

        foreach (var row in tables["garnishments"])
        {
            yield return (row.Date("receivedOn").Value.ToDateTime(new TimeOnly(11, 0)), services => CreateGarnishmentAsync(services, rules, row));
        }

        foreach (var row in tables["pay"])
        {
            var staff = tables.Find("staff", row.Key);

            if (row["bankAccountChange"]?.Split(':') is { } change)
            {
                yield return (ParseDay(change[0]).ToDateTime(new TimeOnly(12, 0)), services => ChangeBankAccountAsync(services, row, rules.Employer.RoutingNumber, change[1]));
            }

            if (row.Date("profileStatusOn") is { } changedOn)
            {
                yield return (changedOn.ToDateTime(new TimeOnly(9, 0)), services => SetProfileStatusAsync(services, row));
            }

            if (staff.Date("hireDate") >= rules.FirstPeriod)
            {
                yield return (staff.Date("hireDate").Value.ToDateTime(new TimeOnly(15, 0)), services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
                {
                    ["name"] = "ReferenceCompany",
                    ["steps"] = new JsonArray(CreateProfilesStep(tables, rules, [row])),
                }));
            }

            if (staff.Date("terminationDate") is { } last)
            {
                yield return (last.ToDateTime(new TimeOnly(18, 30)), services => LeaveAsync(services, tables, row, last));
            }
        }

        var sheets = tables["time-sheet-cases"].ToDictionary(row => (row["staff"], row.Date("periodStart").Value));

        for (var start = rules.FirstPeriod; start <= rules.CurrentPeriod; start = start.AddDays(14))
        {
            var period = start;
            var monday = start.AddDays(15);
            var people = tables["pay"].Where(row => row["schedule"] is not null && IsEmployed(tables, row, period)).ToList();
            var usual = people.Where(row => !sheets.ContainsKey((row.Key, period))).ToList();

            for (var day = start; day < start.AddDays(14); day = day.AddDays(1))
            {
                var date = day;

                // The people who are done before the sheets are handed in, and the ones who aren't.
                foreach (var group in people.GroupBy(row => GetShift(tables, rules, row, date)?.End > new TimeOnly(17, 55)).Where(group => group.Any(row => GetShift(tables, rules, row, date) is not null)))
                {
                    yield return (day.ToDateTime(group.Key ? new TimeOnly(21, 5) : new TimeOnly(17, 55)), services => PunchDayAsync(services, tables, rules, group, date));
                }
            }

            foreach (var holiday in rules.Holidays.Where(day => day >= period && day < period.AddDays(14)))
            {
                yield return (holiday.AddDays(1).ToDateTime(new TimeOnly(10, 0)), services => AddHolidayAsync(services, tables, rules, people, period, holiday));
            }

            yield return (start.AddDays(13).ToDateTime(rules.SheetsSubmittedAt), services => SubmitAsync(services, tables, usual, period));
            yield return (monday.ToDateTime(rules.SheetsApprovedAt), services => ApproveAsync(services, tables, usual, period));
            yield return (monday.ToDateTime(rules.SheetsLockedAt), services => LockAsync(services, period));
        }

        foreach (var row in tables["time-sheet-cases"])
        {
            var person = tables.Find("pay", row["staff"]);
            var start = row.Date("periodStart").Value;

            if (row["status"] == "Open")
            {
                yield return (start.AddDays(14).ToDateTime(new TimeOnly(9, 0)), services => FindSheetAsync(services, person, start));
            }

            if (row.Time("submittedAt") is { } submittedAt)
            {
                yield return (submittedAt, services => SubmitAsync(services, tables, [person], start));
            }

            if (row.Time("decidedAt") is { } decidedAt)
            {
                yield return (decidedAt, async services =>
                {
                    if (row["status"] == "Rejected")
                    {
                        await RejectAsync(services, tables, row, person, start);
                    }
                    else
                    {
                        await ApproveAsync(services, tables, [person], start);
                        await LockAsync(services, start);
                    }
                });
            }
        }

        foreach (var row in tables["pay-runs"])
        {
            yield return (row.Time("calculatedAt").Value.AddHours(-1), services => OpenRunAsync(services, row));
            yield return (row.Time("calculatedAt").Value, services => MoveRunAsync(services, row, PayrollClerk, (runs, run, user) => runs.CalculateAsync(run, user)));
            yield return (row.Time("submittedAt").Value, services => MoveRunAsync(services, row, PayrollClerk, (runs, run, user) => runs.SubmitAsync(run, user)));
            yield return (row.Time("approvedAt").Value, services => ApproveRunAsync(services, row));
            yield return (row.Time("processedAt").Value, services => MoveRunAsync(services, row, PayrollClerk, (runs, run, user) => runs.ProcessAsync(run, user)));
            yield return (row.Time("processedAt").Value.AddMinutes(30), services => SendDepositsAsync(services, row));
        }

        foreach (var row in tables["pay-run-inputs"])
        {
            yield return (row.Time("enteredAt").Value, services => AddInputAsync(services, row));
        }
    }

    private static bool IsEmployed(ReferenceTables tables, ReferenceRow person, DateOnly start)
    {
        var staff = tables.Find("staff", person.Key);

        return staff.Date("hireDate") < start.AddDays(14) && !(staff.Date("terminationDate") < start);
    }

    // When a person clocks in and out on a day, or null when they don't. End is null when they forgot to clock out.
    private static (TimeOnly Start, TimeOnly? End)? GetShift(ReferenceTables tables, PeopleRules rules, ReferenceRow person, DateOnly day)
    {
        var staff = tables.Find("staff", person.Key);

        if (day < staff.Date("hireDate") || day > (staff.Date("terminationDate") ?? DateOnly.MaxValue))
        {
            return null;
        }

        var change = tables["time-changes"].SingleOrDefault(row => row["staff"] == person.Key && row.Date("date") == day);

        if (change is not null)
        {
            return change["kind"] == "Absent" ? null : (Parse(change["start"]), change["end"] is { } end ? Parse(end) : null);
        }

        var schedule = tables.Find("work-schedules", person["schedule"]);
        var isOff = rules.Holidays.Contains(day) || tables["time-off"].Any(row => row["staff"] == person.Key && row["status"] == "Approved" && row.Date("from") <= day && row.Date("to") >= day);

        return isOff || !schedule["weekdays"].Split(' ').Contains(day.DayOfWeek.ToString()) ? null : (Parse(schedule["start"]), Parse(schedule["end"]));

        static TimeOnly Parse(string value)
            => TimeOnly.ParseExact(value, "HH:mm", CultureInfo.InvariantCulture);
    }

    private static async Task PunchDayAsync(IServiceProvider services, ReferenceTables tables, PeopleRules rules, IEnumerable<ReferenceRow> people, DateOnly day)
    {
        var clock = services.GetRequiredService<ITimeClockService>();

        foreach (var person in people)
        {
            if (GetShift(tables, rules, person, day) is not { } shift)
            {
                continue;
            }

            await PunchAsync(person, TimePunchKind.In, shift.Start);

            if (shift.End is { } end)
            {
                await PunchAsync(person, TimePunchKind.Out, end);
            }
        }

        async Task PunchAsync(ReferenceRow person, TimePunchKind kind, TimeOnly time)
            => Check(person, (await clock.PunchAsync(new TimePunchRequest
            {
                WorkerId = GetStaffId(person.Key),
                Kind = kind,
                Utc = ReferenceSeedContext.ToUtc(day.ToDateTime(time)),
            }, GetStaffName(tables, person.Key))).Errors);
    }

    private static async Task<Timesheet> FindSheetAsync(IServiceProvider services, ReferenceRow person, DateOnly start)
    {
        var staff = await services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(GetStaffId(person.Key));

        // Someone who starts or leaves within the period has no time clock policy on the other days of it.
        var day = staff.HireDate > start ? staff.HireDate.Value : start;
        var found = await services.GetRequiredService<ITimesheetService>().GetForDateAsync(staff, day);

        Check(person, found.Errors);

        return found.Value;
    }

    // Full-time people are paid for a holiday, whether they worked on it or not. Human resources write those hours on their sheets.
    private static async Task AddHolidayAsync(IServiceProvider services, ReferenceTables tables, PeopleRules rules, IEnumerable<ReferenceRow> people, DateOnly start, DateOnly holiday)
    {
        var sheets = services.GetRequiredService<ITimesheetService>();
        var code = await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync("HPAY");

        foreach (var person in people)
        {
            var staff = tables.Find("staff", person.Key);

            if (staff["employmentType"] != "FullTime" || staff.Date("hireDate") > holiday || staff.Date("terminationDate") < holiday)
            {
                continue;
            }

            var sheet = await FindSheetAsync(services, person, start);

            Check(person, (await sheets.AddLineAsync(sheet.ItemId, new TimesheetLine { Date = holiday, PayCodeId = code.ItemId, Hours = rules.HolidayHours, Note = "Company holiday" }, GetStaffName(tables, "hannah-okafor"))).Errors);
        }
    }

    private static async Task SubmitAsync(IServiceProvider services, ReferenceTables tables, IEnumerable<ReferenceRow> people, DateOnly start)
    {
        var sheets = services.GetRequiredService<ITimesheetService>();

        foreach (var person in people)
        {
            var sheet = await FindSheetAsync(services, person, start);

            Check(person, (await sheets.SubmitAsync(sheet.ItemId, "These are the hours I worked.", GetStaffName(tables, person.Key))).Errors);
        }
    }

    private static async Task ApproveAsync(IServiceProvider services, ReferenceTables tables, IEnumerable<ReferenceRow> people, DateOnly start)
    {
        foreach (var person in people)
        {
            var sheet = await FindSheetAsync(services, person, start);

            Check(person, (await services.GetRequiredService<ITimesheetService>().ApproveAsync(sheet.ItemId, GetStaffName(tables, tables.Find("staff", person.Key)["manager"]))).Errors);
        }
    }

    private static async Task RejectAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row, ReferenceRow person, DateOnly start)
    {
        var sheet = await FindSheetAsync(services, person, start);

        Check(row, (await services.GetRequiredService<ITimesheetService>().RejectAsync(sheet.ItemId, row["reason"], GetStaffName(tables, tables.Find("staff", person.Key)["manager"]))).Errors);
    }

    private static async Task LockAsync(IServiceProvider services, DateOnly start)
        => await services.GetRequiredService<ITimesheetService>().LockPeriodAsync(ReferenceId.For("pay-schedule", "biweekly"), start, PayrollClerkName);

    private static async Task RequestTimeOffAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
        => Check(row, (await services.GetRequiredService<ITimeOffRequestService>().SubmitAsync(new TimeOffRequestInput
        {
            WorkerId = GetStaffId(row["staff"]),
            TypeId = ReferenceId.For("time-off-type", row["type"] == SickName ? "sick" : "vacation"),
            StartDate = row.Date("from").Value,
            EndDate = row.Date("to").Value,
            Reason = row["reason"],
        }, GetStaffName(tables, row["staff"]))).Errors);

    private static async Task DecideTimeOffAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var requests = services.GetRequiredService<ITimeOffRequestService>();
        var request = (await services.ReadDocumentsAsync<TimeOffRequest>(WorkforceConstants.CollectionName))
            .Single(entry => entry.WorkerId == GetStaffId(row["staff"]) && entry.StartDate == row.Date("from"));
        var actor = GetStaffName(tables, row["decidedBy"]);

        Check(row, (row["status"] == "Declined"
            ? await requests.DeclineAsync(request.ItemId, actor, row["decisionNote"])
            : await requests.ApproveAsync(request.ItemId, actor, row["decisionNote"])).Errors);
    }

    private static async Task CreateGarnishmentAsync(IServiceProvider services, PeopleRules rules, ReferenceRow row)
    {
        var code = await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync(row["code"]);

        await OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "ReferenceCompany",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = PayrollConstants.GarnishmentsRecipeStepName,
                ["Orders"] = new JsonArray(new JsonObject
                {
                    ["ItemId"] = ReferenceId.For("garnishment", row.Key),
                    ["ProfileId"] = GetProfileId(row["staff"]),
                    ["Type"] = row["type"],
                    ["CaseNumber"] = row["caseNumber"],
                    ["Agency"] = row["agency"],
                    ["PayCodeId"] = code.ItemId,
                    ["Amount"] = row.Number("amount"),
                    ["ReceivedDate"] = row["receivedOn"],
                    ["StartDate"] = row["startsOn"],
                    ["Status"] = "Active",
                    ["PayeeName"] = row["payee"],
                    ["PayeeAddress"] = CreateAddress("PO Box 1000", row["payeeCity"], rules.Employer.Region, "78711"),
                    ["PaymentMethod"] = "Check",
                    ["Notes"] = row["note"],
                }),
            }),
        });
    }

    private static async Task ChangeBankAccountAsync(IServiceProvider services, ReferenceRow row, string routingNumber, string accountNumber)
    {
        var accounts = services.GetRequiredService<IBankAccountManager>();
        var account = await accounts.FindByIdAsync(ReferenceId.For("bank-account", row.Key));

        Check(row, services.GetRequiredService<IBankAccountService>().ApplyNumbers(account, routingNumber, accountNumber).Select(error => error.Message));
        await accounts.UpdateAsync(account);
    }

    private static async Task SetProfileStatusAsync(IServiceProvider services, ReferenceRow row)
    {
        var profiles = services.GetRequiredService<IPayProfileManager>();
        var profile = await profiles.FindByIdAsync(GetProfileId(row.Key));

        profile.Status = Enum.Parse<PayProfileStatus>(row["profileStatus"]);
        await profiles.UpdateAsync(profile);
    }

    // The vacation that is left is paid out, and the person can't clock in any more.
    private static async Task LeaveAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row, DateOnly last)
    {
        var manager = services.GetRequiredService<IStaffMemberManager>();
        var balances = services.GetRequiredService<ITimeOffBalanceService>();
        var policyId = ReferenceId.For("time-off-policy", "vacation");
        var left = (await balances.GetBalanceAsync(GetStaffId(row.Key), policyId, last)).Current;

        if (left > 0m)
        {
            Check(row, (await balances.AdjustAsync(new TimeOffAdjustment
            {
                WorkerId = GetStaffId(row.Key),
                PolicyId = policyId,
                Kind = TimeOffLedgerKind.Payout,
                Amount = -left,
                EffectiveDate = last,
                Note = "Paid out on leaving",
            }, GetStaffName(tables, "hannah-okafor"))).Errors);
        }

        // The balance service writes what it changed at once, so the person is read only after it.
        var staff = await manager.FindByIdAsync(GetStaffId(row.Key));

        staff.Status = StaffStatus.Terminated;
        await manager.UpdateAsync(staff);
    }

    private static string GetRunId(ReferenceRow row)
        => ReferenceId.For("pay-run", row.Key);

    private static async Task<ClaimsPrincipal> SignInAsync(IServiceProvider services, string userName)
        => await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName));

    private static async Task OpenRunAsync(IServiceProvider services, ReferenceRow row)
    {
        var run = await services.GetRequiredService<IPayRunManager>().NewAsync();

        run.ItemId = GetRunId(row);
        run.EmployerId = ReferenceId.For("employer", "company");
        run.PayScheduleId = ReferenceId.For("pay-schedule", "biweekly");
        run.Type = PayRunType.Regular;
        run.PeriodStart = row.Date("periodStart").Value;
        run.PeriodEnd = row.Date("periodEnd").Value;
        run.PayDate = row.Date("payDate").Value;

        Check(row, (await services.GetRequiredService<IPayRunService>().OpenAsync(run, await SignInAsync(services, PayrollClerk))).Errors);
    }

    private static async Task AddInputAsync(IServiceProvider services, ReferenceRow row)
    {
        var inputs = services.GetRequiredService<IPayRunInputManager>();
        var input = await inputs.NewAsync();

        input.ItemId = ReferenceId.For("pay-run-input", row.Key);
        input.RunId = ReferenceId.For("pay-run", row["run"]);
        input.StaffMemberId = GetStaffId(row["staff"]);
        input.PayCodeId = (await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync(row["code"])).ItemId;
        input.Hours = row.NumberOrNull("hours");
        input.Amount = row.NumberOrNull("amount");
        input.Note = row["note"];
        input.Origin = "Typed on the pay run's page";
        input.EnteredById = (await SignInAsync(services, PayrollClerk)).FindFirstValue(ClaimTypes.NameIdentifier);

        Check(row, (await inputs.ValidateAsync(input)).Errors.Select(error => error.ErrorMessage));
        await inputs.CreateAsync(input);
    }

    private static async Task MoveRunAsync(IServiceProvider services, ReferenceRow row, string userName, Func<IPayRunService, PayRun, ClaimsPrincipal, Task<PayRunResult>> move)
    {
        var run = await services.GetRequiredService<IPayRunManager>().FindByIdAsync(GetRunId(row));

        Check(row, (await move(services.GetRequiredService<IPayRunService>(), run, await SignInAsync(services, userName))).Errors);
    }

    private static async Task ApproveRunAsync(IServiceProvider services, ReferenceRow row)
    {
        var run = await services.GetRequiredService<IPayRunManager>().FindByIdAsync(GetRunId(row));
        var request = await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(run.ApprovalRequestId);

        Check(row, (await services.GetRequiredService<IApprovalService>().DecideAsync(request, await SignInAsync(services, PayrollApprover), ApprovalDecisionKind.Approve, note: null)).Errors);
    }

    // The deposits of the run go to the bank in one file.
    private static async Task SendDepositsAsync(IServiceProvider services, ReferenceRow row)
    {
        var disbursements = services.GetRequiredService<IDisbursementService>();
        var waiting = (await services.ReadDocumentsAsync<Disbursement>(DisbursementsConstants.CollectionName)).Where(entry => entry.Status == DisbursementStatus.Pending).Select(entry => entry.ItemId);
        var (batch, problems) = await disbursements.CreateBatchAsync("Nacha", waiting, row.Date("payDate").Value);

        Check(row, problems);
        Check(row, await disbursements.ReleaseBatchAsync(batch));
    }

    private static void Check(ReferenceRow row, IEnumerable<string> errors)
    {
        if (errors.Any())
        {
            throw new InvalidOperationException($"The row '{row.Key}' could not be written: {string.Join(" ", errors)}");
        }
    }
}
