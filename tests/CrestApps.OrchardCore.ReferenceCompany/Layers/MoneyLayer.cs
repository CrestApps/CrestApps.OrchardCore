using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.ReferenceCompany.Layers;

/// <summary>
/// What the accounts are billed: invoices in every state, recurring plans and agreements, payments, credit notes, late fees
/// and the rules for chasing. Everything happens in the order it happened, each step at its own time, through the same
/// services the site uses.
/// </summary>
internal sealed class MoneyLayer : ReferenceLayer
{
    private const string AccountsFeature = "CrestApps.OrchardCore.Accounts";

    public override string Name => ReferenceLayers.Money;

    // The lines of the invoices name products.
    public override IReadOnlyList<string> Requires => [ReferenceLayers.Core, ReferenceLayers.Sales];

    public override IReadOnlyList<string> Features =>
    [
        AccountsFeature,
        InvoicingConstants.Features.Area,
        InvoicingConstants.Features.Recurring,
        InvoicingConstants.Features.Collections,
        TransactionsConstants.Features.PaymentTerms,
        SubscriptionConstants.Features.Installments,
        CustomersConstants.Features.StoreCredit,
        AgreementsConstants.Features.Agreements,
        AgreementInvoicingConstants.Features.Area,
        ReportsConstants.Feature,
        TaxationConstants.Feature.Taxation,
    ];

    public override async Task SeedAsync(ReferenceSeedContext context)
    {
        var tables = context.Tables;
        var rules = tables.ReadJson<MoneyRules>("money");

        await context.RunStepsAsync(
            new JsonObject
            {
                ["name"] = "PaymentTerms",
                ["Terms"] = ReferenceSeedContext.Array(tables["payment-terms"].Select(row => new JsonObject
                {
                    ["ItemId"] = ReferenceId.For("payment-term", row.Key),
                    ["Name"] = row["name"],
                    ["Kind"] = row["kind"],
                    ["Days"] = row.Integer("days"),
                    ["Enabled"] = true,
                })),
            },
            CreateTaxStep("TaxJurisdiction", "TaxJurisdictions", tables, row => new JsonObject
            {
                ["ItemId"] = ReferenceId.For("tax-jurisdiction", row.Key),
                ["Name"] = row["name"],
                ["Code"] = $"{row["country"]}-{row["region"]}",
                ["Level"] = row["country"] == "US" ? "State" : "Province",
                ["Country"] = row["country"],
                ["Region"] = row["region"],
            }),
            CreateTaxStep("MerchantTaxRegistration", "MerchantTaxRegistrations", tables, row => new JsonObject
            {
                ["ItemId"] = ReferenceId.For("tax-registration", row.Key),
                ["Name"] = row["name"],
                ["JurisdictionId"] = ReferenceId.For("tax-jurisdiction", row.Key),
                ["IsActive"] = true,
            }),
            CreateTaxStep("TaxRule", "TaxRules", tables, row => new JsonObject
            {
                ["ItemId"] = ReferenceId.For("tax-rule", row.Key),
                ["Name"] = row["name"],
                ["Enabled"] = true,
                ["TaxType"] = "SalesTax",
                ["TaxName"] = row["name"],
                ["TaxCode"] = $"{row["country"]}-{row["region"]}",
                ["JurisdictionId"] = ReferenceId.For("tax-jurisdiction", row.Key),
                ["CategoryCode"] = row["category"],
                ["Source"] = "Percentage",
                ["Rate"] = row.Number("percent") / 100m,
            }),
            new JsonObject
            {
                ["name"] = "Settings",
                [nameof(InvoicingSettings)] = new JsonObject
                {
                    ["DefaultPaymentTermId"] = ReferenceId.For("payment-term", "net-30"),
                    ["DefaultCurrency"] = "USD",
                    ["AllowPartialPayment"] = true,
                    ["ApprovalThreshold"] = rules.ApprovalThreshold,
                    ["ArchivePdfOnIssue"] = false,
                },
                [nameof(AgreementBillingSettings)] = new JsonObject
                {
                    ["DefaultCollectionMode"] = nameof(AgreementCollectionMode.Manual),
                    ["PaymentTermId"] = ReferenceId.For("payment-term", rules.AgreementTerm),
                    ["SendInvoices"] = false,
                    ["CreditUnusedDays"] = true,
                },
            });

        await context.InTenantAsync(async services =>
        {
            var settings = services.GetRequiredService<IPartyCollectionSettingsService>();

            foreach (var row in tables["account-terms"])
            {
                await settings.SaveAsync(GetParty(row["account"]), row.Flag("remindersPaused"), row.Flag("lateFeesExempt"));
            }

            // The LateFeePolicies recipe step updates a policy but can't write a new one.
            var policies = services.GetRequiredService<ILateFeePolicyManager>();

            foreach (var row in tables["late-fee-policies"])
            {
                await policies.CreateAsync(new LateFeePolicy
                {
                    ItemId = ReferenceId.For("late-fee-policy", row.Key),
                    Name = row["name"],
                    Kind = LateFeeKind.Percent,
                    Percent = row.Number("percent"),
                    GraceDays = row.Integer("graceDays"),
                    RepeatEveryDays = 30,
                    MaxFees = row.Integer("maxFees"),
                    CapAmount = row.Number("cap"),
                    MinimumBalance = row.Number("minimumBalance"),
                });
            }
        });

        // A stable sort: what happened at the same minute stays in the order of the tables.
        foreach (var (time, step) in GetHistory(tables, rules).OrderBy(entry => entry.Time))
        {
            context.MoveTo(time);
            await context.InTenantAsync(step);
        }

        context.MoveTo(context.Options.Moment);
    }

    public override async Task ReadStateAsync(IServiceProvider services, CompanyState state)
    {
        foreach (var invoice in await services.ReadDocumentsAsync<Invoice>(InvoicingConstants.CollectionName))
        {
            // One that a plan, an agreement or a late fee made gets its id from the service, so its number names it here.
            state.Add("invoices", invoice.Number ?? invoice.ItemId, new
            {
                Kind = invoice.Kind.ToString(),
                Status = invoice.Status.ToString(),
                Settlement = invoice.Settlement.ToString(),
                BillTo = invoice.BillTo.Party.ToString(),
                Name = invoice.BillTo.Contact?.Name,
                Email = invoice.BillTo.Contact?.Email,
                invoice.Currency,
                invoice.IssueDate,
                invoice.DueDate,
                invoice.PaymentTermName,
                invoice.Totals.Subtotal,
                invoice.Totals.TaxTotal,
                invoice.Totals.Total,
                invoice.AmountPaid,
                invoice.AmountCredited,
                invoice.AmountDue,
                invoice.RemindersPaused,
                invoice.LateFeesExempt,
                invoice.PurchaseOrderNumber,
                invoice.Reference,
                invoice.Notes,
                invoice.InternalNote,
                invoice.VoidReason,
                invoice.Approval?.SubmittedBy,
                invoice.Approval?.ApprovedBy,
                Lines = invoice.Lines.Select(line => new { line.Name, line.Quantity, line.UnitPrice, line.DiscountPercent, line.Net, line.TaxAmount }),
                Parts = invoice.Schedule.Select(part => new { part.DueDate, part.Amount }),
            }, invoice.ItemId);
        }

        foreach (var note in await services.ReadDocumentsAsync<CreditNote>(InvoicingConstants.CollectionName))
        {
            state.Add("creditNotes", note.ItemId, new
            {
                note.Number,
                note.InvoiceNumber,
                Disposition = note.Disposition.ToString(),
                Status = note.Status.ToString(),
                note.Reason,
                note.IssueDate,
                note.Totals.Total,
            });
        }

        foreach (var plan in await services.ReadDocumentsAsync<RecurringPlan>(InvoicingConstants.CollectionName))
        {
            state.Add("recurringPlans", string.IsNullOrEmpty(plan.Source) ? plan.ItemId : $"{plan.SourceId}:{plan.Rule}", new
            {
                plan.Name,
                BillTo = plan.BillTo.Party.ToString(),
                plan.Rule,
                plan.StartDate,
                plan.EndDate,
                Mode = plan.Mode.ToString(),
                Status = plan.Status.ToString(),
                plan.NextRunDate,
                plan.Totals.Total,
                plan.PriceIncreasePercent,
                plan.PriceIncreaseEveryRuns,
                Runs = plan.Runs.Select(run => new { run.Occurrence, Outcome = run.Outcome.ToString(), run.InvoiceNumber }),
            }, plan.ItemId);
        }

        foreach (var agreement in await services.ReadDocumentsAsync<Agreement>(AgreementsConstants.CollectionName))
        {
            state.Add("agreements", agreement.ItemId, new
            {
                agreement.Number,
                agreement.Name,
                agreement.AccountId,
                Status = agreement.Status.ToString(),
                agreement.StartDate,
                agreement.EndDate,
                agreement.Currency,
                Lines = agreement.Additions.Select(line => new { line.Description, line.Quantity, line.UnitPrice, Frequency = line.Frequency.ToString(), Timing = line.Timing.ToString(), ProRata = line.ProRata.ToString() }),
            });
        }

        // A transaction gets its id from the ledger, so what it is for names it here.
        foreach (var transaction in await services.ReadDocumentsAsync<Transaction>(TransactionsConstants.CollectionName))
        {
            state.Add("transactions", $"{transaction.Title}:{transaction.DueUtc:yyyy-MM-dd}", new
            {
                transaction.Title,
                Status = transaction.Status.ToString(),
                transaction.Currency,
                transaction.TotalAmount,
                transaction.AmountPaid,
                transaction.OutstandingAmount,
                transaction.DueUtc,
                transaction.RemindersPaused,
            }, transaction.ItemId);
        }

        var parties = services.GetRequiredService<IPartyCollectionSettingsService>();
        var credit = services.GetRequiredService<ICustomerCreditService>();

        foreach (var account in await services.ReadContentAsync("Account"))
        {
            var party = new PartyRef(PartyKinds.Account, account.ContentItemId);
            var settings = await parties.GetAsync(party);

            state.Add("accountMoney", account.ContentItemId, new
            {
                CreditUsd = await credit.GetBalanceAsync(party, "USD"),
                CreditCad = await credit.GetBalanceAsync(party, "CAD"),
                settings?.RemindersPaused,
                settings?.LateFeesExempt,
            });
        }
    }

    private static JsonObject CreateTaxStep(string name, string entries, ReferenceTables tables, Func<ReferenceRow, JsonObject> create)
        => new()
        {
            ["name"] = name,
            [entries] = ReferenceSeedContext.Array(tables["tax-rates"].Select(create)),
        };

    private static PartyRef GetParty(string account)
        => new(PartyKinds.Account, ReferenceId.For("account", account));

    private static IEnumerable<(DateTime Time, Func<IServiceProvider, Task> Step)> GetHistory(ReferenceTables tables, MoneyRules rules)
    {
        var revised = tables["invoices"].Select(row => row["revisionOf"]).OfType<string>().ToHashSet(StringComparer.Ordinal);

        foreach (var row in tables["invoices"])
        {
            yield return (row.Time("createdAt").Value, services => CreateInvoiceAsync(services, tables, row));

            if (row.Time("submittedAt") is { } submittedAt)
            {
                yield return (submittedAt, services => RunAsync(services, row, commands => commands.SubmitForApprovalAsync(GetInvoiceId(row.Key), GetUserName(tables, row["submittedBy"]))));
            }

            if (row.Time("issuedAt") is { } issuedAt)
            {
                yield return (issuedAt, services => RunAsync(services, row, commands => row["approvedBy"] is { } approver
                    ? commands.ApproveAsync(GetInvoiceId(row.Key), GetUserName(tables, approver))
                    : commands.IssueAsync(GetInvoiceId(row.Key))));

                if (row.Flag("remindersPaused"))
                {
                    yield return (issuedAt.AddMinutes(5), services => PauseRemindersAsync(services, row));
                }
            }

            // The invoice a revision replaces is voided by issuing the revision.
            if (row.Time("endedAt") is { } endedAt && !revised.Contains(row.Key))
            {
                yield return (endedAt, services => RunAsync(services, row, commands => row["status"] == "Void"
                    ? commands.VoidAsync(GetInvoiceId(row.Key), row["reason"])
                    : commands.WriteOffAsync(GetInvoiceId(row.Key), row["reason"])));
            }
        }

        foreach (var row in tables["recurring-plans"])
        {
            var starts = row.Date("startsOn").Value;

            yield return (row.Time("createdAt").Value, services => CreatePlanAsync(services, tables, row));

            // Early in the morning of every day something came due, until the billing stopped running by itself.
            foreach (var day in RunDays(row, starts, rules.BilledThrough))
            {
                yield return (day.ToDateTime(new TimeOnly(6, 0)), services => RunPlanAsync(services, row, day));
            }

            if (row.Time("stoppedAt") is { } stoppedAt)
            {
                yield return (stoppedAt, services => StopPlanAsync(services, row));
            }
        }

        foreach (var row in tables["agreements"])
        {
            var starts = row.Date("startsOn").Value;

            yield return (row.Time("createdAt").Value, services => CreateAgreementAsync(services, tables, row));

            // In the evening of the last day of every month.
            for (var month = new DateOnly(starts.Year, starts.Month, 1); month.AddMonths(1).AddDays(-1) <= rules.BilledThrough; month = month.AddMonths(1))
            {
                yield return (month.AddMonths(1).AddDays(-1).ToDateTime(new TimeOnly(18, 0)), services => BillAgreementAsync(services, row));
            }

            if (row.Time("suspendedAt") is { } suspendedAt)
            {
                yield return (suspendedAt, services => SuspendAgreementAsync(services, row));
            }
        }

        foreach (var row in tables["payments"])
        {
            yield return (row.Time("receivedAt").Value, services => RecordPaymentAsync(services, row));
        }

        foreach (var row in tables["credit-notes"])
        {
            yield return (row.Time("at").Value, services => CreateCreditNoteAsync(services, tables, row));
        }

        foreach (var row in tables["late-fee-policies"])
        {
            var assessedAt = row.Time("assessedAt").Value;

            yield return (assessedAt, services => services.GetRequiredService<ILateFeeService>().AssessDueAsync(DateOnly.FromDateTime(assessedAt)));
        }
    }

    // A sweep every day would do the same and take longer. A plan without a run that day makes nothing.
    private static IEnumerable<DateOnly> RunDays(ReferenceRow plan, DateOnly first, DateOnly last)
    {
        if (plan["status"] == "Draft")
        {
            yield break;
        }

        var days = plan["rule"].Split(';').Single(part => part.StartsWith("BYMONTHDAY=", StringComparison.Ordinal)).Split('=')[1].Split(',').Select(int.Parse).ToHashSet();

        for (var day = first; day <= last; day = day.AddDays(1))
        {
            if (days.Contains(day.Day))
            {
                yield return day;
            }
        }
    }

    private static string GetInvoiceId(string key)
        => ReferenceId.For("invoice", key);

    // The site keeps the login of who asked and who approved, and compares them.
    private static string GetUserName(ReferenceTables tables, string key)
        => tables.Find("staff", key)["userName"];

    private static DocumentParty CreateBillTo(ReferenceTables tables, string key)
    {
        var account = tables.Find("accounts", key);
        var exemption = tables["account-terms"].FirstOrDefault(row => row["account"] == key)?["taxExemption"];

        return new DocumentParty
        {
            Party = GetParty(key),
            Contact = new ContactInfo
            {
                Name = account["name"],
                Email = account["billingEmail"],
                Phone = PhoneNumber.FromE164(account["phone"]),
                Address = CoreLayer.ReadAddress(account, name: null, account["name"]),
            },
            TaxTreatment = exemption is null ? TaxTreatment.Taxable : TaxTreatment.Exempt,
            ExemptionReason = exemption,
        };
    }

    private static DocumentLine CreateLine(ReferenceTables tables, string id, ReferenceRow row)
    {
        var product = row["product"] is { } key ? tables.Find("products", key) : null;
        return new DocumentLine
        {
            Id = id,
            Kind = product?["type"] == "Good" ? DocumentLineKind.Item : DocumentLineKind.Service,
            ProductId = product is null ? null : ReferenceId.For("product", product.Key),
            Sku = product?["sku"],
            Name = row["text"] ?? product?["title"],
            Quantity = row.Number("quantity"),
            UnitPrice = row.Number("unitPrice"),
            DiscountPercent = row.Values.ContainsKey("discountPercent") ? row.NumberOrNull("discountPercent") : null,

            // The tax rules find the rate from the address. In Texas only goods are taxed.
            TaxCategoryCode = product?["type"] == "Good" ? "Goods" : null,
        };
    }

    private static async Task CreateInvoiceAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var manager = services.GetRequiredService<IInvoiceManager>();
        var invoice = await manager.NewAsync();

        invoice.ItemId = GetInvoiceId(row.Key);
        invoice.Kind = Enum.Parse<InvoiceKind>(row["kind"]);
        invoice.BillTo = CreateBillTo(tables, row["account"]);
        invoice.Currency = tables.Find("accounts", row["account"])["currency"];
        invoice.PaymentTermId = ReferenceId.For("payment-term", row["term"]);
        invoice.AllowPartialPayment = true;
        invoice.PurchaseOrderNumber = row["poNumber"];
        invoice.RevisionOfId = row["revisionOf"] is { } replaced ? GetInvoiceId(replaced) : null;
        invoice.RemindersPaused = row.Flag("remindersPaused");
        invoice.LateFeesExempt = row.Flag("lateFeesExempt");
        invoice.Notes = row["notes"];
        invoice.InternalNote = row["internalNote"];
        invoice.Lines = [.. tables["invoice-lines"].Where(line => line["invoice"] == row.Key).Select(line => CreateLine(tables, ReferenceId.For("invoice-line", line.Key), line))];
        invoice.Schedule = [.. (row["schedule"]?.Split(' ') ?? []).Select(part => part.Split(':')).Select(part => new InvoiceInstallment
        {
            DueDate = DateOnly.Parse(part[0], System.Globalization.CultureInfo.InvariantCulture),
            Amount = decimal.Parse(part[1], System.Globalization.CultureInfo.InvariantCulture),
        })];

        await InvoiceCalculation.ApplyAsync(
            services.GetRequiredService<IDocumentCalculator>(),
            invoice,
            await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>(),
            issueDate: null,
            CancellationToken.None);

        var validation = await manager.ValidateAsync(invoice);

        Check(row, validation.Errors.Select(error => error.ErrorMessage));
        await manager.CreateAsync(invoice);
    }

    private static async Task RunAsync(IServiceProvider services, ReferenceRow row, Func<IInvoiceCommandService, Task<InvoiceCommandResult>> command)
        => Check(row, (await command(services.GetRequiredService<IInvoiceCommandService>())).Errors);

    private static async Task PauseRemindersAsync(IServiceProvider services, ReferenceRow row)
    {
        var invoice = await ReferenceInvoices.FindAsync(services, row.Key);

        Check(row, (await services.GetRequiredService<ITransactionCommandService>().SetRemindersPausedAsync(invoice.TransactionId, paused: true)).Errors);
    }

    private static async Task CreatePlanAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var manager = services.GetRequiredService<IRecurringPlanManager>();
        var plan = await manager.NewAsync();

        plan.ItemId = ReferenceId.For("recurring-plan", row.Key);
        plan.Name = row["name"];
        plan.Rule = row["rule"];
        plan.StartDate = row.Date("startsOn").Value;
        plan.EndDate = row.Date("endsOn");
        plan.Mode = Enum.Parse<RecurringPlanMode>(row["mode"]);
        plan.PaymentTermId = ReferenceId.For("payment-term", row["term"]);
        plan.BillTo = CreateBillTo(tables, row["account"]);
        plan.Currency = tables.Find("accounts", row["account"])["currency"];
        plan.PriceIncreasePercent = row.NumberOrNull("increasePercent");
        plan.PriceIncreaseEveryRuns = (int?)row.NumberOrNull("increaseEveryRuns");
        plan.Lines = [.. tables["recurring-plan-lines"].Where(line => line["plan"] == row.Key).Select(line => CreateLine(tables, ReferenceId.For("recurring-plan-line", line.Key), line))];

        await InvoiceCalculation.ApplyAsync(
            services.GetRequiredService<IDocumentCalculator>(),
            plan,
            await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>(),
            issueDate: null,
            CancellationToken.None);

        Check(row, (await manager.ValidateAsync(plan)).Errors.Select(error => error.ErrorMessage));
        await manager.CreateAsync(plan);

        if (row["status"] != "Draft")
        {
            await services.GetRequiredService<ISession>().SaveChangesAsync();

            Check(row, (await services.GetRequiredService<IRecurringPlanService>().ActivateAsync(plan.ItemId)).Errors);
        }
    }

    private static async Task RunPlanAsync(IServiceProvider services, ReferenceRow row, DateOnly day)
    {
        var id = ReferenceId.For("recurring-plan", row.Key);

        // A plan that stopped, or has no run that day, is not among the due ones of a sweep either.
        if (await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(id) is { Status: RecurringPlanStatus.Active } plan && plan.NextRunDate <= day)
        {
            Check(row, (await services.GetRequiredService<IRecurringPlanService>().RunAsync(id, day)).Errors);
        }
    }

    private static async Task StopPlanAsync(IServiceProvider services, ReferenceRow row)
    {
        var plans = services.GetRequiredService<IRecurringPlanService>();
        var id = ReferenceId.For("recurring-plan", row.Key);

        Check(row, (row["status"] == "Paused" ? await plans.PauseAsync(id) : await plans.CancelAsync(id)).Errors);
    }

    private static async Task CreateAgreementAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var manager = services.GetRequiredService<IAgreementManager>();
        var agreement = await manager.NewAsync();

        agreement.ItemId = ReferenceId.For("agreement", row.Key);
        agreement.Number = row["number"];
        agreement.Name = row["name"];
        agreement.AccountId = ReferenceId.For("account", row["account"]);
        agreement.Kind = AgreementKinds.RecurringService;
        agreement.StartDate = row.Date("startsOn").Value;
        agreement.EndDate = row.Date("endsOn");
        agreement.TimeZoneId = ReferenceCompanyOptions.TimeZone;
        agreement.Currency = row["currency"];
        agreement.Additions = [.. tables["agreement-lines"].Where(line => line["agreement"] == row.Key).Select(line => new AgreementAddition
        {
            Id = ReferenceId.For("agreement-line", line.Key),
            Description = line["text"],
            Quantity = line.Number("quantity"),
            UnitPrice = line.Number("unitPrice"),
            Frequency = Enum.Parse<AdditionFrequency>(line["frequency"]),
            Timing = Enum.Parse<AdditionTiming>(line["timing"]),
            ProRata = Enum.Parse<AdditionProRata>(line["proRata"]),
        })];

        Check(row, (await manager.ValidateAsync(agreement)).Errors.Select(error => error.ErrorMessage));
        await manager.CreateAsync(agreement);
        await services.GetRequiredService<ISession>().SaveChangesAsync();

        // One that was suspended or has ended since was active first.
        if (row["status"] is not ("Active" or "Suspended" or "Ended"))
        {
            throw Failed(row, $"The layer writes no agreement with the status '{row["status"]}'.");
        }

        Check(row, (await services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Activate)).Errors);
    }

    private static async Task BillAgreementAsync(IServiceProvider services, ReferenceRow row)
        => Check(row, (await services.GetRequiredService<IAgreementBillingService>().SyncAsync(ReferenceId.For("agreement", row.Key))).Errors);

    private static async Task SuspendAgreementAsync(IServiceProvider services, ReferenceRow row)
        => Check(row, (await services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(ReferenceId.For("agreement", row.Key), AgreementAction.Suspend)).Errors);

    private static async Task RecordPaymentAsync(IServiceProvider services, ReferenceRow row)
    {
        var invoice = await ReferenceInvoices.FindAsync(services, row["invoice"]);
        var transactionId = row["part"] is null ? invoice.TransactionId : invoice.Schedule[row.Integer("part") - 1].TransactionId;
        var transaction = await services.GetRequiredService<ITransactionManager>().FindByIdAsync(transactionId)
            ?? throw Failed(row, $"The invoice '{row["invoice"]}' has no transaction.");

        Check(row, (await services.GetRequiredService<ITransactionCommandService>().RecordPaymentAsync(transactionId, new TransactionPaymentRequest
        {
            Amount = row["amount"] == "all" ? transaction.OutstandingAmount : row.Number("amount"),
            PaymentMethod = row["method"],
            ReceivedUtc = ReferenceSeedContext.ToUtc(row.Time("receivedAt").Value),
            Reference = row["reference"],
        })).Errors);
    }

    private static async Task CreateCreditNoteAsync(IServiceProvider services, ReferenceTables tables, ReferenceRow row)
    {
        var id = ReferenceId.For("credit-note", row.Key);
        var commands = services.GetRequiredService<ICreditNoteCommandService>();
        var amounts = tables["credit-note-lines"].Where(line => line["creditNote"] == row.Key).ToDictionary(line => ReferenceId.For("invoice-line", line["invoiceLine"]), line => line.Number("net"), StringComparer.Ordinal);
        var drafted = await commands.CreateDraftAsync(GetInvoiceId(row["invoice"]), amounts, row["reason"], id);

        Check(row, drafted.Errors);

        drafted.CreditNote.Disposition = Enum.Parse<CreditNoteDisposition>(row["disposition"]);

        await services.GetRequiredService<ICreditNoteStore>().UpdateAsync(drafted.CreditNote);
        await services.GetRequiredService<ISession>().SaveChangesAsync();

        if (row["status"] == "Issued")
        {
            Check(row, (await commands.IssueAsync(id)).Errors);
        }
    }

    private static void Check(ReferenceRow row, IEnumerable<string> errors)
    {
        if (errors?.Any() == true)
        {
            throw Failed(row, string.Join(" ", errors));
        }
    }

    private static InvalidOperationException Failed(ReferenceRow row, string error)
        => new($"The row '{row.Key}' could not be written: {error}");
}
