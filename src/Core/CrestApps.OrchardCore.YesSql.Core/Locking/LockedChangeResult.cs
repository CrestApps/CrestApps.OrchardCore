namespace CrestApps.OrchardCore.YesSql.Core.Locking;

/// <summary>
/// The outcome of <see cref="LockedChanges.ChangeLockedAsync{T}"/>.
/// </summary>
/// <typeparam name="T">The change's result.</typeparam>
/// <param name="Locked">Whether the locks were taken and the change ran.</param>
/// <param name="Value">The change's result, or the default when the locks were busy.</param>
public readonly record struct LockedChangeResult<T>(bool Locked, T Value);
