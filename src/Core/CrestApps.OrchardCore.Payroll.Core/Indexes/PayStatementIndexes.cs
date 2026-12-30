using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Indexes pay statements.
/// </summary>
public sealed class PayrollPayStatementIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the pay run.</summary>
    public string RunId { get; set; }

    /// <summary>Gets or sets the staff member.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the employer.</summary>
    public string EmployerId { get; set; }

    /// <summary>Gets or sets the pay date as a number, such as 20261115.</summary>
    public int PayDay { get; set; }

    /// <summary>Gets or sets the number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the statement reversed by this one.</summary>
    public string VoidOf { get; set; }
}

/// <summary>
/// One row per line of a statement that is not a draft: the accumulators are the sums of these rows. Amounts are whole
/// minor units and hours are hundredths, in integer columns: on SQLite a decimal column keeps whole values as integers
/// and the others as reals, and reading rows that mix them fails.
/// </summary>
public sealed class PayrollPayStatementLineIndex : MapIndex
{
    /// <summary>Gets or sets the statement.</summary>
    public string StatementId { get; set; }

    /// <summary>Gets or sets the staff member.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the employer.</summary>
    public string EmployerId { get; set; }

    /// <summary>Gets or sets the pay date as a number, such as 20261115.</summary>
    public int PayDay { get; set; }

    /// <summary>Gets or sets the first day of the period as a number.</summary>
    public int PeriodStartDay { get; set; }

    /// <summary>Gets or sets the last day of the period as a number.</summary>
    public int PeriodEndDay { get; set; }

    /// <summary>Gets or sets the key the line sums under (<see cref="PayAccumulators.CodeKey"/> or <see cref="PayAccumulators.TaxKey"/>).</summary>
    public string LineKey { get; set; }

    /// <summary>Gets or sets the line type.</summary>
    public string LineType { get; set; }

    /// <summary>Gets or sets the jurisdiction of a tax line.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the amount in minor units.</summary>
    public long AmountMinor { get; set; }

    /// <summary>Gets or sets the hours, in hundredths.</summary>
    public long HoursHundredths { get; set; }

    /// <summary>Gets or sets the taxable wages of a tax line, in minor units.</summary>
    public long TaxableWagesMinor { get; set; }

    /// <summary>Gets or sets the part of a tax line's taxable wages withheld on at a flat rate, in minor units.</summary>
    public long FlatWagesMinor { get; set; }

    /// <summary>
    /// Turns a day into the number the index keeps.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The number, such as 20261115.</returns>
    public static int DayNumber(DateOnly day)
        => (day.Year * 10000) + (day.Month * 100) + day.Day;
}

/// <summary>
/// Maps pay statements to <see cref="PayrollPayStatementIndex"/> rows.
/// </summary>
public sealed class PayStatementIndexProvider : IndexProvider<PayStatement>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayStatementIndexProvider"/> class.
    /// </summary>
    public PayStatementIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<PayStatement> context)
    {
        context
            .For<PayrollPayStatementIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(statement => new PayrollPayStatementIndex
            {
                ItemId = statement.ItemId,
                RunId = statement.RunId,
                StaffMemberId = statement.StaffMemberId,
                EmployerId = statement.EmployerId,
                PayDay = PayrollPayStatementLineIndex.DayNumber(statement.PayDate),
                Number = statement.Number,
                Status = statement.Status.ToString(),
                VoidOf = statement.VoidOf,
            });
    }
}

/// <summary>
/// Maps the lines of statements that are not drafts to <see cref="PayrollPayStatementLineIndex"/> rows.
/// </summary>
public sealed class PayStatementLineIndexProvider : IndexProvider<PayStatement>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayStatementLineIndexProvider"/> class.
    /// </summary>
    public PayStatementLineIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<PayStatement> context)
    {
        context
            .For<PayrollPayStatementLineIndex>()
            .ExclusiveToDocumentType()
            .Map(statement => statement.Status == PayStatementStatus.Draft
                ? []
                : Rows(statement, statement.Lines));
    }

    // The rows of some of a statement's lines.
    internal static IEnumerable<PayrollPayStatementLineIndex> Rows(PayStatement statement, IEnumerable<PayStatementLine> lines)
        => lines.Select(line => new PayrollPayStatementLineIndex
        {
            StatementId = statement.ItemId,
            StaffMemberId = statement.StaffMemberId,
            EmployerId = statement.EmployerId,

            // A tax that corrects an earlier pay counts for that pay's day, and in no period's running totals.
            PayDay = PayrollPayStatementLineIndex.DayNumber(line.CorrectsPayDate ?? statement.PayDate),
            PeriodStartDay = PayrollPayStatementLineIndex.DayNumber(line.CorrectsPayDate ?? statement.PeriodStart),
            PeriodEndDay = PayrollPayStatementLineIndex.DayNumber(line.CorrectsPayDate ?? statement.PeriodEnd),
            LineKey = line.Type == PayLineType.Tax ? PayAccumulators.TaxKey(line.TaxCode) : PayAccumulators.CodeKey(line.PayCodeId),
            LineType = line.Type.ToString(),
            Jurisdiction = line.Jurisdiction,
            AmountMinor = Minor(line.Amount, statement.Currency),
            HoursHundredths = (long)Math.Round((line.Hours ?? 0) * 100, MidpointRounding.AwayFromZero),
            TaxableWagesMinor = Minor(line.TaxableWages ?? 0, statement.Currency),
            FlatWagesMinor = Minor(line.FlatWages ?? 0, statement.Currency),
        });

    private static long Minor(decimal amount, string currency)
        => string.IsNullOrEmpty(currency) ? (long)Math.Round(amount * 100, MidpointRounding.AwayFromZero) : CurrencyScale.ToMinorUnits(amount, currency);
}

/// <summary>
/// Creates the tables of pay statements and their lines.
/// </summary>
public static class PayStatementIndexSchema
{
    /// <summary>
    /// Adds the flat-rate wages of tax lines to the line rows of a site made before them, unless the table has them (it
    /// was made by a later version of <see cref="CreateAsync"/>).
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static Task AddFlatWagesAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        return IndexTableColumnCreation.AddIfMissingAsync<PayrollPayStatementLineIndex>(
            schemaBuilder,
            PayrollConstants.CollectionName,
            "FlatWagesMinor",
            table => table.AddColumn<long>("FlatWagesMinor", column => column.NotNull().WithDefault(0L)));
    }

    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = PayrollConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<PayrollPayStatementIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("RunId", column => column.Nullable().WithLength(26))
            .Column<string>("StaffMemberId", column => column.Nullable().WithLength(26))
            .Column<string>("EmployerId", column => column.Nullable().WithLength(26))
            .Column<int>("PayDay")
            .Column<string>("Number", column => column.Nullable().WithLength(40))
            .Column<string>("Status", column => column.Nullable().WithLength(20))
            .Column<string>("VoidOf", column => column.Nullable().WithLength(26)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<PayrollPayStatementIndex>(table =>
        {
            table.CreateIndex("IDX_PayrollPayStatementIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_PayrollPayStatementIndex_Run", "RunId", "DocumentId");
            table.CreateIndex("IDX_PayrollPayStatementIndex_Staff", "StaffMemberId", "EmployerId", "PayDay", "DocumentId");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<PayrollPayStatementLineIndex>(table => table
            .Column<string>("StatementId", column => column.WithLength(26))
            .Column<string>("StaffMemberId", column => column.Nullable().WithLength(26))
            .Column<string>("EmployerId", column => column.Nullable().WithLength(26))
            .Column<int>("PayDay")
            .Column<int>("PeriodStartDay")
            .Column<int>("PeriodEndDay")
            .Column<string>("LineKey", column => column.Nullable().WithLength(80))
            .Column<string>("LineType", column => column.Nullable().WithLength(30))
            .Column<string>("Jurisdiction", column => column.Nullable().WithLength(50))
            .Column<long>("AmountMinor")
            .Column<long>("HoursHundredths")
            .Column<long>("TaxableWagesMinor")
            .Column<long>("FlatWagesMinor", column => column.WithDefault(0L)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<PayrollPayStatementLineIndex>(table =>
        {
            table.CreateIndex("IDX_PayrollPayStatementLineIndex_Staff", "StaffMemberId", "EmployerId", "PayDay", "DocumentId");
            table.CreateIndex("IDX_PayrollPayStatementLineIndex_Statement", "StatementId", "DocumentId");
        }, collection: collection);
    }
}
