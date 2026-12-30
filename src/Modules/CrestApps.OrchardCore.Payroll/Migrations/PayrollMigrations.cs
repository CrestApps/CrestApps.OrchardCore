using CrestApps.Core.Support;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundJobs;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell;
using YesSql;

namespace CrestApps.OrchardCore.Payroll.Migrations;

/// <summary>
/// Creates the Payroll feature's tables, adds the pay codes payroll needs and makes the key tax ids are hashed with.
/// </summary>
internal sealed class PayrollMigrations : DataMigration
{
    private readonly PayrollPayCodeSeeder _seeder;
    private readonly PayRunApprovalPolicySeeder _policySeeder;
    private readonly PayrollTaxIdHasher _taxIdHasher;
    private readonly IStore _store;
    private readonly ShellSettings _shellSettings;

    public PayrollMigrations(
        PayrollPayCodeSeeder seeder,
        PayRunApprovalPolicySeeder policySeeder,
        PayrollTaxIdHasher taxIdHasher,
        IStore store,
        ShellSettings shellSettings)
    {
        _seeder = seeder;
        _policySeeder = policySeeder;
        _taxIdHasher = taxIdHasher;
        _store = store;
        _shellSettings = shellSettings;
    }

    public async Task<int> CreateAsync()
    {
        await PayrollIndexSchema.CreateAsync(SchemaBuilder);
        await PayrollFilingIndexSchema.CreateAsync(SchemaBuilder);
        await PayTaxReviewIndexSchema.CreateAsync(SchemaBuilder);
        await _seeder.SeedAsync();
        await _policySeeder.SeedAsync();
        await _taxIdHasher.EnsureKeyAsync();

        return 13;
    }

    // Pay profiles and pay items.
    public async Task<int> UpdateFrom1Async()
    {
        await PayrollIndexSchema.CreateProfileTablesAsync(SchemaBuilder);

        return 2;
    }

    // Salary, bonus, commission, tips, a reimbursement and a loan repayment; codes already there are left alone.
    public async Task<int> UpdateFrom2Async()
    {
        await _seeder.SeedAsync();

        return 3;
    }

    // Pay statements and the line rows the accumulators sum.
    public async Task<int> UpdateFrom3Async()
    {
        await PayStatementIndexSchema.CreateAsync(SchemaBuilder);

        return 4;
    }

    // Pay runs, their inputs, and the approval policy runs are approved by.
    public async Task<int> UpdateFrom4Async()
    {
        await PayRunIndexSchema.CreateAsync(SchemaBuilder);
        await _policySeeder.SeedAsync();

        return 5;
    }

    // Cash tips reported and the tip credit make-up; codes already there are left alone.
    public async Task<int> UpdateFrom5Async()
    {
        await _seeder.SeedAsync();

        return 6;
    }

    // Tax deposits and filings.
    public async Task<int> UpdateFrom6Async()
    {
        await PayrollFilingIndexSchema.CreateAsync(SchemaBuilder);

        return 7;
    }

    // The flat-rate wages of tax lines, so a bonus paid on its own isn't counted as wages the tables withheld on.
    public async Task<int> UpdateFrom7Async()
    {
        await PayStatementIndexSchema.AddFlatWagesAsync(SchemaBuilder);

        return 8;
    }

    // The pay run approval policy serves pay runs only, so a request of another type that names no policy never
    // lands on it (policies saved before approval types served every type).
    public async Task<int> UpdateFrom8Async()
    {
        await _policySeeder.ServePayRunsOnlyAsync();

        return 9;
    }

    // The seeded policy's stage is titled after its rule, "Payroll approver", while it still has the seeded rule.
    public async Task<int> UpdateFrom9Async()
    {
        await _policySeeder.TitleSeededStageAsync();

        return 10;
    }

    // The index tables get module-specific names (Payroll_PayRunIndex becomes Payroll_PayrollPayRunIndex), so an
    // application module with an index of the same generic name in a Payroll collection of its own no longer shares
    // them. The rows are copied and the old tables dropped. The key tax ids are hashed with is made here too, in the
    // migration's own unit of work, so a recipe or an import that hashes a tax id finds it.
    public async Task<int> UpdateFrom10Async()
    {
        if (await PayrollIndexTableMove.MoveAsync(SchemaBuilder, _store, "Payroll_EmployerIndex", typeof(PayrollEmployerIndex), PayrollIndexSchema.CreateEmployerTableAsync))
        {
            await SchemaBuilder.DropTableAsync("Payroll_EmployerIndex");
        }

        if (await PayrollIndexTableMove.MoveAsync(SchemaBuilder, _store, "Payroll_PayProfileIndex", typeof(PayrollPayProfileIndex), PayrollIndexSchema.CreateProfileTablesAsync))
        {
            await SchemaBuilder.DropTableAsync("Payroll_PayProfileIndex");
        }

        if (await PayrollIndexTableMove.MoveAsync(SchemaBuilder, _store, "Payroll_PayItemIndex", typeof(PayrollPayItemIndex), PayrollIndexSchema.CreateProfileTablesAsync))
        {
            await SchemaBuilder.DropTableAsync("Payroll_PayItemIndex");
        }

        if (await PayrollIndexTableMove.MoveAsync(SchemaBuilder, _store, "Payroll_PayStatementIndex", typeof(PayrollPayStatementIndex), PayStatementIndexSchema.CreateAsync))
        {
            await SchemaBuilder.DropTableAsync("Payroll_PayStatementIndex");
        }

        if (await PayrollIndexTableMove.MoveAsync(SchemaBuilder, _store, "Payroll_PayStatementLineIndex", typeof(PayrollPayStatementLineIndex), PayStatementIndexSchema.CreateAsync))
        {
            await SchemaBuilder.DropTableAsync("Payroll_PayStatementLineIndex");
        }

        if (await PayrollIndexTableMove.MoveAsync(SchemaBuilder, _store, "Payroll_PayRunIndex", typeof(PayrollPayRunIndex), PayRunIndexSchema.CreateAsync))
        {
            await SchemaBuilder.DropTableAsync("Payroll_PayRunIndex");
        }

        if (await PayrollIndexTableMove.MoveAsync(SchemaBuilder, _store, "Payroll_PayRunInputIndex", typeof(PayrollPayRunInputIndex), PayRunIndexSchema.CreateAsync))
        {
            await SchemaBuilder.DropTableAsync("Payroll_PayRunInputIndex");
        }

        if (await PayrollIndexTableMove.MoveAsync(SchemaBuilder, _store, "Payroll_TaxDepositIndex", typeof(PayrollTaxDepositIndex), PayrollFilingIndexSchema.CreateTaxDepositTableAsync))
        {
            await SchemaBuilder.DropTableAsync("Payroll_TaxDepositIndex");
        }

        await _taxIdHasher.EnsureKeyAsync();

        return 11;
    }

    // The rates an employer's registrations carried move to the taxes whose rules read them (Employer.TaxValues, by
    // tax code). A tenant that starts runs no deferred tasks and may still be moving the employer index in this start,
    // so the employers are read after the request ends.
    public async Task<int> UpdateFrom11Async()
    {
        if (_shellSettings.IsInitializing())
        {
            return 12;
        }

        await HttpBackgroundJob.ExecuteAfterEndOfRequestAsync("payroll-employer-tax-values", static async scope =>
        {
            var employers = scope.ServiceProvider.GetRequiredService<IEmployerManager>();
            var rules = scope.ServiceProvider.GetService<IIncomeTaxRuleManager>() is { } manager ? [.. await manager.ListAsync()] : new List<Taxation.Models.IncomeTaxRule>();
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<PayrollMigrations>>();

            foreach (var employer in await employers.GetAllAsync())
            {
                var move = EmployerTaxValues.MoveLegacyRates(employer, rules);

                if (!move.Changed)
                {
                    continue;
                }

                if (move.Dropped.Count > 0)
                {
                    logger.LogWarning("The rates of the {Jurisdictions} registrations of employer {Employer} were dropped: no income tax rule takes each payer's rate from them.", string.Join(", ", move.Dropped).SanitizeLogValue(), employer.Name.SanitizeLogValue());
                }

                await employers.UpdateAsync(employer);
            }

            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync();
        });

        return 12;
    }

    // The reviews of past pay that a changed tax rule applies to.
    public async Task<int> UpdateFrom12Async()
    {
        await PayTaxReviewIndexSchema.CreateAsync(SchemaBuilder);

        return 13;
    }
}
