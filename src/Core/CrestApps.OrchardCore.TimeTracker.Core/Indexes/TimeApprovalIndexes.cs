using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.TimeTracker.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.TimeTracker.Core.Indexes;

/// <summary>
/// Indexes time approvals by person, period and status.
/// </summary>
public sealed class TimeApprovalIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's name.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the person's staff record.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets the first day of the period, at midnight UTC.
    /// </summary>
    public DateTime PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the period, at midnight UTC.
    /// </summary>
    public DateTime PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets when the period starts, in UTC.
    /// </summary>
    public DateTime PeriodStartUtc { get; set; }

    /// <summary>
    /// Gets or sets when the period ends, in UTC.
    /// </summary>
    public DateTime PeriodEndUtc { get; set; }

    /// <summary>
    /// Gets or sets the status, the name of a <see cref="TimeApprovalStatus"/>.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets whether the period's time is locked.
    /// </summary>
    public bool IsLocked { get; set; }

    /// <summary>
    /// Gets or sets the Approvals request of the last submission.
    /// </summary>
    public string ApprovalRequestId { get; set; }

    /// <summary>
    /// Gets or sets when it was last submitted, in UTC.
    /// </summary>
    public DateTime? SubmittedUtc { get; set; }
}

/// <summary>
/// Maps time approvals to their index.
/// </summary>
public sealed class TimeApprovalIndexProvider : IndexProvider<TimeApproval>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalIndexProvider"/> class.
    /// </summary>
    public TimeApprovalIndexProvider()
    {
        CollectionName = TimeTrackerConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<TimeApproval> context)
        => context.For<TimeApprovalIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(approval => new TimeApprovalIndex
            {
                ItemId = approval.ItemId,
                UserId = approval.UserId,
                UserName = approval.UserName?.Length > TimeApprovalIndexSchema.NameLength ? approval.UserName[..TimeApprovalIndexSchema.NameLength] : approval.UserName,
                StaffMemberId = approval.StaffMemberId,
                PeriodStart = approval.PeriodStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                PeriodEnd = approval.PeriodEnd.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                PeriodStartUtc = approval.PeriodStartUtc,
                PeriodEndUtc = approval.PeriodEndUtc,
                Status = approval.Status.ToString(),
                IsLocked = approval.IsLocked,
                ApprovalRequestId = approval.ApprovalRequestId,
                SubmittedUtc = approval.SubmittedUtc,
            });
}

/// <summary>
/// Creates the time approval index table.
/// </summary>
public static class TimeApprovalIndexSchema
{
    /// <summary>
    /// The longest person's name kept in the index.
    /// </summary>
    public const int NameLength = 255;

    /// <summary>
    /// Creates the table and its database indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = TimeTrackerConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<TimeApprovalIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("UserId", column => column.WithLength(26))
            .Column<string>("UserName", column => column.Nullable().WithLength(NameLength))
            .Column<string>("StaffMemberId", column => column.Nullable().WithLength(26))
            .Column<DateTime>("PeriodStart")
            .Column<DateTime>("PeriodEnd")
            .Column<DateTime>("PeriodStartUtc")
            .Column<DateTime>("PeriodEndUtc")
            .Column<string>("Status", column => column.WithLength(16))
            .Column<bool>("IsLocked")
            .Column<string>("ApprovalRequestId", column => column.Nullable().WithLength(26))
            .Column<DateTime>("SubmittedUtc", column => column.Nullable()),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<TimeApprovalIndex>(table =>
        {
            table.CreateIndex("IDX_TimeApprovalIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_TimeApprovalIndex_Period", "UserId", "PeriodStart", "Status");
            table.CreateIndex("IDX_TimeApprovalIndex_Staff", "StaffMemberId", "PeriodStart", "Status");
            table.CreateIndex("IDX_TimeApprovalIndex_Lock", "UserId", "IsLocked", "PeriodStartUtc", "PeriodEndUtc");
            table.CreateIndex("IDX_TimeApprovalIndex_Status", "Status", "PeriodStart");
            table.CreateIndex("IDX_TimeApprovalIndex_Request", "ApprovalRequestId");
        }, collection: collection);
    }
}
