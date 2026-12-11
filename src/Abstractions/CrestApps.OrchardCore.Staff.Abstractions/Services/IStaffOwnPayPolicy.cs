namespace CrestApps.OrchardCore.Staff.Services;

/// <summary>
/// Says whether people may change their own pay on the staff Pay card and through the AI tools, such as Payroll's
/// "Allow changing own pay" setting. Register one with
/// <see cref="StaffServiceCollectionExtensions.AddStaffOwnPayPolicy{TPolicy}"/>. Without any, a person's own pay is
/// treated like anybody else's, as it was before; with one or more, every one must allow it.
/// </summary>
public interface IStaffOwnPayPolicy
{
    /// <summary>
    /// Gets whether a person may change their own pay.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    Task<bool> AllowsChangingOwnPayAsync(CancellationToken cancellationToken = default);
}
