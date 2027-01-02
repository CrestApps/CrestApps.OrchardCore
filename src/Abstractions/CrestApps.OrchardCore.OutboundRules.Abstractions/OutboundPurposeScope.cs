namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Says why the texts sent inside a block of code are sent, for a path that goes through an API without a place for a
/// purpose, such as Orchard Core's SMS service.
/// </summary>
/// <example>
/// <code>
/// using (OutboundPurposeScope.Begin(ConsentPurposes.SecurityCode))
/// {
///     await smsService.SendAsync(message);
/// }
/// </code>
/// </example>
public static class OutboundPurposeScope
{
    private static readonly AsyncLocal<Scope> _current = new();

    /// <summary>
    /// Gets the purpose of the innermost scope, or <see langword="null"/> outside one.
    /// </summary>
    public static string CurrentPurpose => _current.Value?.Purpose;

    /// <summary>
    /// Gets the path of the innermost scope, or <see langword="null"/> when none was named.
    /// </summary>
    public static string CurrentSourceKey => _current.Value?.SourceKey;

    /// <summary>
    /// Starts a scope, which ends when the returned object is disposed.
    /// </summary>
    /// <param name="purpose">The purpose, one of the consent purposes.</param>
    /// <param name="sourceKey">The registered path that sends, or <see langword="null"/>.</param>
    public static IDisposable Begin(string purpose, string sourceKey = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        var scope = new Scope(_current.Value, purpose, sourceKey);
        _current.Value = scope;

        return scope;
    }

    private sealed class Scope : IDisposable
    {
        private readonly Scope _outer;
        private bool _isDisposed;

        public Scope(Scope outer, string purpose, string sourceKey)
        {
            _outer = outer;
            Purpose = purpose;
            SourceKey = sourceKey;
        }

        public string Purpose { get; }

        public string SourceKey { get; }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;

            // A scope that is disposed late must not bring back a purpose that ended before it.
            if (ReferenceEquals(_current.Value, this))
            {
                _current.Value = _outer;
            }
        }
    }
}
