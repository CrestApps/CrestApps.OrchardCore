using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;
using YesSql.Indexes;
using YesSql.Services;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Indexes records of employment.
/// </summary>
public sealed class PayrollRecordOfEmploymentIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the employer.</summary>
    public string EmployerId { get; set; }

    /// <summary>Gets or sets the pay profile.</summary>
    public string ProfileId { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }
}

/// <summary>
/// Maps records of employment to <see cref="PayrollRecordOfEmploymentIndex"/> rows.
/// </summary>
public sealed class RecordOfEmploymentIndexProvider : IndexProvider<RecordOfEmployment>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordOfEmploymentIndexProvider"/> class.
    /// </summary>
    public RecordOfEmploymentIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<RecordOfEmployment> context)
        => context
            .For<PayrollRecordOfEmploymentIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(record => new PayrollRecordOfEmploymentIndex
            {
                ItemId = record.ItemId,
                EmployerId = record.EmployerId,
                ProfileId = record.ProfileId,
                Status = record.Status.ToString(),
            });
}

/// <summary>
/// Creates the table of records of employment.
/// </summary>
public static class RecordOfEmploymentIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<PayrollRecordOfEmploymentIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("EmployerId", column => column.Nullable().WithLength(26))
            .Column<string>("ProfileId", column => column.Nullable().WithLength(26))
            .Column<string>("Status", column => column.Nullable().WithLength(20)),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<PayrollRecordOfEmploymentIndex>(table => table
            .CreateIndex("IDX_PayrollRecordOfEmploymentIndex_ItemId", "ItemId", "DocumentId"),
            collection: PayrollConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<PayrollRecordOfEmploymentIndex>(table => table
            .CreateIndex("IDX_PayrollRecordOfEmploymentIndex_Employer", "EmployerId", "ProfileId"),
            collection: PayrollConstants.CollectionName);
    }
}

/// <summary>
/// Stores records of employment in the Payroll collection.
/// </summary>
public sealed class RecordOfEmploymentStore : DocumentCatalog<RecordOfEmployment, PayrollRecordOfEmploymentIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordOfEmploymentStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public RecordOfEmploymentStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <summary>
    /// Lists the records matching a filter on the index.
    /// </summary>
    /// <param name="filter">The filter.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    public async Task<IReadOnlyList<RecordOfEmployment>> ListAsync(System.Linq.Expressions.Expression<Func<PayrollRecordOfEmploymentIndex, bool>> filter, CancellationToken cancellationToken = default)
        => (await Session.Query<RecordOfEmployment, PayrollRecordOfEmploymentIndex>(filter, collection: CollectionName).ListAsync(cancellationToken)).ToList();
}

/// <summary>
/// Manages records of employment.
/// </summary>
public interface IRecordOfEmploymentManager : ICatalogManager<RecordOfEmployment>
{
    /// <summary>
    /// Lists the records of some employers, or of all when <paramref name="employerIds"/> is <see langword="null"/>, the
    /// latest first.
    /// </summary>
    /// <param name="employerIds">The employers, or <see langword="null"/> for every one.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    Task<IReadOnlyList<RecordOfEmployment>> ListByEmployersAsync(IReadOnlyCollection<string> employerIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fills a new draft for a person: the first day worked (the hire date, or the day after the last issued record), the
    /// last day paid, the occupation, the pay frequency and everything their final statements give.
    /// </summary>
    /// <param name="record">The draft, with its pay profile.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task SuggestAsync(RecordOfEmployment record, CancellationToken cancellationToken = default);

    /// <summary>
    /// Works out a draft's pay periods, amounts and notes again from the final statements, for its days.
    /// </summary>
    /// <param name="record">The draft.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task FillAsync(RecordOfEmployment record, CancellationToken cancellationToken = default);
}

/// <summary>
/// The default <see cref="IRecordOfEmploymentManager"/>.
/// </summary>
public sealed class RecordOfEmploymentManager : CatalogManager<RecordOfEmployment>, IRecordOfEmploymentManager
{
    private readonly RecordOfEmploymentStore _store;
    private readonly PayStatementStore _statements;
    private readonly IPayProfileManager _profiles;
    private readonly IPayScheduleManager _schedules;
    private readonly IPayCodeManager _codes;
    private readonly RecordsOfEmployment _records;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordOfEmploymentManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="statements">The pay statements.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="schedules">The pay schedules.</param>
    /// <param name="codes">The pay codes.</param>
    /// <param name="records">What works a record out.</param>
    /// <param name="services">The services, for the staff directory.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public RecordOfEmploymentManager(
        RecordOfEmploymentStore store,
        PayStatementStore statements,
        IPayProfileManager profiles,
        IPayScheduleManager schedules,
        IPayCodeManager codes,
        RecordsOfEmployment records,
        IServiceProvider services,
        IEnumerable<ICatalogEntryHandler<RecordOfEmployment>> handlers,
        ILogger<CatalogManager<RecordOfEmployment>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
        _statements = statements;
        _profiles = profiles;
        _schedules = schedules;
        _codes = codes;
        _records = records;
        _services = services;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RecordOfEmployment>> ListByEmployersAsync(IReadOnlyCollection<string> employerIds, CancellationToken cancellationToken = default)
    {
        if (employerIds is { Count: 0 })
        {
            return [];
        }

        var ids = employerIds?.ToArray();
        var records = ids is null ? await _store.GetAllAsync(cancellationToken) : await _store.ListAsync(index => index.EmployerId.IsIn(ids), cancellationToken);

        return [.. records.OrderByDescending(record => record.LastDayPaid).ThenByDescending(record => record.CreatedUtc)];
    }

    /// <inheritdoc />
    public async Task SuggestAsync(RecordOfEmployment record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (await _profiles.FindByIdAsync(record.ProfileId, cancellationToken) is not { } profile)
        {
            return;
        }

        record.EmployerId = profile.EmployerId;
        record.StaffMemberId = profile.StaffMemberId;

        var person = await _services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(profile.StaffMemberId, cancellationToken);
        var statements = (await StatementsAsync(profile, cancellationToken)).Where(statement => statement.VoidOf is null && statement.VoidedBy is null).OrderBy(statement => statement.PeriodEnd).ToList();
        var others = await _store.ListAsync(index => index.EmployerId == profile.EmployerId, cancellationToken);
        var issued = others.Where(other => other.Status == RecordOfEmploymentStatus.Issued).OrderByDescending(other => other.LastDayPaid).ToList();
        var previous = issued.FirstOrDefault(other => other.ProfileId == profile.ItemId);

        record.Frequency = string.IsNullOrEmpty(profile.PayScheduleId) ? record.Frequency : (await _schedules.FindByIdAsync(profile.PayScheduleId, cancellationToken))?.Frequency ?? record.Frequency;
        record.Occupation ??= person?.JobTitle;

        if (record.FirstDayWorked == default)
        {
            record.FirstDayWorked = previous?.LastDayPaid.AddDays(1) ?? person?.HireDate ?? statements.FirstOrDefault()?.PeriodStart ?? default;
        }

        if (record.LastDayPaid == default)
        {
            record.LastDayPaid = person?.TerminationDate ?? statements.LastOrDefault()?.PeriodEnd ?? default;
        }

        // The guide's numbers are the same for every person paid as often, so the last record's are offered.
        if (issued.FirstOrDefault(other => other.Frequency == record.Frequency) is { } like)
        {
            record.HoursPeriods ??= like.HoursPeriods;
            record.EarningsPeriods ??= like.EarningsPeriods;
        }

        await FillAsync(record, cancellationToken);
    }

    /// <inheritdoc />
    public async Task FillAsync(RecordOfEmployment record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.LastDayPaid == default || record.FirstDayWorked == default || await _profiles.FindByIdAsync(record.ProfileId, cancellationToken) is not { } profile)
        {
            return;
        }

        var codes = (await _codes.GetAllAsync(cancellationToken)).ToDictionary(code => code.ItemId, StringComparer.Ordinal);

        _records.Fill(record, await StatementsAsync(profile, cancellationToken), codes);
    }

    // Reversals and the statements they void are both kept: together they come to nothing.
    private async Task<IReadOnlyList<PayStatement>> StatementsAsync(EmployeePayProfile profile, CancellationToken cancellationToken)
        => [.. (await _statements.ListAsync(index => index.StaffMemberId == profile.StaffMemberId && index.EmployerId == profile.EmployerId, cancellationToken))
            .Where(statement => statement.Status != PayStatementStatus.Draft && statement.ProfileId == profile.ItemId)];
}

/// <summary>
/// Stamps records of employment and checks them. An import never changes an issued record.
/// </summary>
public sealed class RecordOfEmploymentHandler : CatalogEntryHandlerBase<RecordOfEmployment>
{
    private readonly IClock _clock;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordOfEmploymentHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="services">The services.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordOfEmploymentHandler(IClock clock, IServiceProvider services, IStringLocalizer<RecordOfEmploymentHandler> stringLocalizer)
    {
        _clock = clock;
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<RecordOfEmployment> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<RecordOfEmployment> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<RecordOfEmployment> context, CancellationToken cancellationToken = default)
    {
        // An issued record is kept as it was sent; a correction is a record of its own.
        if (context.Data is not null && context.Model.Status == RecordOfEmploymentStatus.Issued)
        {
            return Task.CompletedTask;
        }

        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<RecordOfEmployment> context, CancellationToken cancellationToken = default)
    {
        var record = context.Model;

        if (string.IsNullOrEmpty(record.ProfileId) || await _services.GetRequiredService<IPayProfileManager>().FindByIdAsync(record.ProfileId, cancellationToken) is not { } profile)
        {
            context.Result.Fail(new ValidationResult(S["Choose the person the record is about."], [nameof(RecordOfEmployment.ProfileId)]));

            return;
        }

        record.EmployerId = profile.EmployerId;
        record.StaffMemberId = profile.StaffMemberId;

        if (RoeXml.PeriodTypeOf(record.Frequency) is null)
        {
            context.Result.Fail(new ValidationResult(S["A record of employment is for weekly, two-weekly, four-weekly, semi-monthly or monthly pay."], [nameof(RecordOfEmployment.Frequency)]));
        }

        if (record.LastDayPaid != default && record.LastDayPaid < record.FirstDayWorked)
        {
            context.Result.Fail(new ValidationResult(S["The last day paid comes on or after the first day worked."], [nameof(RecordOfEmployment.LastDayPaid)]));
        }

        if (record.HoursPeriods is < 1 || record.EarningsPeriods is < 1)
        {
            context.Result.Fail(new ValidationResult(S["The number of pay periods counted is one or more, or empty for every one."], [nameof(RecordOfEmployment.HoursPeriods)]));
        }

        if (record.VacationPay < 0 || record.OtherMoney < 0 || record.Periods.Any(period => period.Hours < 0 || period.Earnings < 0))
        {
            context.Result.Fail(new ValidationResult(S["Hours and amounts can't be below zero."], [nameof(RecordOfEmployment.Periods)]));
        }
    }
}

/// <summary>
/// Registers records of employment.
/// </summary>
public static class RecordOfEmploymentServiceCollectionExtensions
{
    /// <summary>
    /// Adds the store, the manager, the handler and what works a record out.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddRecordsOfEmploymentCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<RecordOfEmploymentStore>();
        services.TryAddScoped<RecordsOfEmployment>();
        services.TryAddScoped<IRecordOfEmploymentManager, RecordOfEmploymentManager>();
        services.TryAddScoped<ICatalogManager<RecordOfEmployment>>(serviceProvider => serviceProvider.GetRequiredService<IRecordOfEmploymentManager>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecordOfEmployment>, RecordOfEmploymentHandler>());

        return services;
    }
}
