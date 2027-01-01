namespace CrestApps.OrchardCore;

/// <summary>
/// Marks work that brings in what already happened somewhere else, such as years of records from another system, so that
/// nobody is told about it now: no emails, text messages, notifications, webhooks or workflows. What sends them asks
/// <see cref="IsActive"/>, and work started inside the scope is inside it too.
/// </summary>
public static class QuietWork
{
    private static readonly AsyncLocal<int> _depth = new();

    /// <summary>
    /// Gets whether the current work tells nobody.
    /// </summary>
    public static bool IsActive
        => _depth.Value > 0;

    /// <summary>
    /// Begins quiet work, which lasts until the returned scope is disposed.
    /// </summary>
    /// <returns>The scope. Dispose it in the method that began it.</returns>
    public static IDisposable Begin()
    {
        _depth.Value++;

        return new Scope();
    }

    private sealed class Scope : IDisposable
    {
        private bool _isDisposed;

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _depth.Value--;
        }
    }
}
