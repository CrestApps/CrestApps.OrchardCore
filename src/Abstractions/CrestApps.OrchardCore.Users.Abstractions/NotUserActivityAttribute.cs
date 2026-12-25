namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Marks an endpoint that a page calls on its own, such as a presence check-in or a poll, rather than the person doing
/// something. A request to it does not count as the person's activity, so it never keeps an idle session open: the
/// Session Policy (<c>CrestApps.OrchardCore.Users.SessionPolicy</c>) still ends the session when it sits idle or lasts too
/// long, but does not record the request as its last use. Put it on a controller action, or add it to a minimal API
/// endpoint's metadata.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true, AllowMultiple = false)]
public sealed class NotUserActivityAttribute : Attribute
{
}
