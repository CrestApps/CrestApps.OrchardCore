using System.Reflection;
using YesSql;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// A session that runs an action right before one of its queries, so a test decides what another node saves between two of
/// them.
/// </summary>
internal class InterceptedSession : DispatchProxy
{
    private ISession _session;
    private Func<Task> _action;
    private int _remaining;

    /// <summary>
    /// Wraps a session.
    /// </summary>
    /// <param name="session">The session, which everything is passed on to.</param>
    /// <param name="beforeQuery">The query the action runs before, counted from 1.</param>
    /// <param name="action">The action.</param>
    /// <returns>The wrapped session.</returns>
    public static ISession Create(ISession session, int beforeQuery, Func<Task> action)
    {
        var proxy = Create<ISession, InterceptedSession>();
        var intercepted = (InterceptedSession)(object)proxy;

        intercepted._session = session;
        intercepted._remaining = beforeQuery;
        intercepted._action = action;

        return proxy;
    }

    /// <inheritdoc/>
    protected override object Invoke(MethodInfo targetMethod, object[] args)
    {
        if (targetMethod.Name == nameof(ISession.Query) && --_remaining == 0)
        {
            Task.Run(_action).GetAwaiter().GetResult();
        }

        return targetMethod.Invoke(_session, args);
    }
}
