using OrchardCore.DataSources;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// A data set of the access review.
/// </summary>
public interface IAccessReviewDataSet : IRecordDataSet
{
}

/// <summary>
/// The access review: who may sign in, with which roles and factors and when they last did; what each role grants; and
/// the memberships that widen what someone sees (teams, accounts, projects). A reviewer reads it with the
/// <c>ViewAccessReview</c> permission, in a report or a data pipeline, to certify access each period. It shows no
/// password, security stamp, token or recovery code.
/// </summary>
public sealed class AccessReviewDataSource : RecordDataSource, IDataSource
{
    private readonly IAccessReviewDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccessReviewDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public AccessReviewDataSource(IEnumerable<IAccessReviewDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the data source's technical name.
    /// </summary>
    public static string Name => "AccessReview";

    /// <summary>
    /// Gets the data source's name.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<AccessReviewDataSource>("Access review");

    /// <summary>
    /// Gets the data source's description.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<AccessReviewDataSource>("Users with their roles, sign-in factors and last sign-in, the permissions of each role, and the memberships that widen what a user sees.");

    /// <inheritdoc />
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
