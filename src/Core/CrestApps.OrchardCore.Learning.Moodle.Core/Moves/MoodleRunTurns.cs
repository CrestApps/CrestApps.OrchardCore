namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Lets only a few sites of a server move at the same time, so the other sites don't notice. The site that has waited
/// longest is next.
/// </summary>
public sealed class MoodleRunTurns
{
    // Every site of the server has its own services, so they share this one.
    internal static readonly MoodleRunTurns Shared = new();

    // A site asks again within minutes. One that no longer does was paused, suspended or moved to another server.
    private static readonly TimeSpan _patience = TimeSpan.FromMinutes(15);

    private readonly Lock _lock = new();
    private readonly HashSet<string> _working = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Site, DateTime AskedUtc)> _waiting = [];

    /// <summary>
    /// Asks for a turn.
    /// </summary>
    /// <param name="site">The id of the site.</param>
    /// <param name="places">How many sites may move at the same time.</param>
    /// <param name="utcNow">The time.</param>
    /// <returns>The turn, which ends when it is disposed, or <see langword="null"/> when other sites come first.</returns>
    public IDisposable TryTake(string site, int places, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrEmpty(site);

        lock (_lock)
        {
            _waiting.RemoveAll(other => other.AskedUtc < utcNow - _patience);

            var position = _waiting.FindIndex(other => string.Equals(other.Site, site, StringComparison.OrdinalIgnoreCase));
            var ahead = position < 0 ? _waiting.Count : position;

            if (!_working.Contains(site) && ahead < Math.Max(1, places) - _working.Count)
            {
                if (position >= 0)
                {
                    _waiting.RemoveAt(position);
                }

                _working.Add(site);

                return new Turn(this, site);
            }

            if (position < 0)
            {
                _waiting.Add((site, utcNow));
            }
            else
            {
                _waiting[position] = (site, utcNow);
            }

            return null;
        }
    }

    private void End(string site)
    {
        lock (_lock)
        {
            _working.Remove(site);
        }
    }

    private sealed class Turn : IDisposable
    {
        private MoodleRunTurns _turns;
        private readonly string _site;

        public Turn(MoodleRunTurns turns, string site)
        {
            _turns = turns;
            _site = site;
        }

        public void Dispose()
            => Interlocked.Exchange(ref _turns, null)?.End(_site);
    }
}
