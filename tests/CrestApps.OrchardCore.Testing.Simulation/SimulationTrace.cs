using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// What happened in a run, in order. Two runs of one seed are the same when their hashes are.
/// </summary>
public sealed class SimulationTrace
{
    private readonly List<SimulationTraceEntry> _entries = [];

    /// <summary>
    /// Gets what happened.
    /// </summary>
    public IReadOnlyList<SimulationTraceEntry> Entries => _entries;

    /// <summary>
    /// Adds something that happened.
    /// </summary>
    /// <param name="at">The virtual time.</param>
    /// <param name="kind">What kind of thing it was.</param>
    /// <param name="details">What it was about. Never put a real person's number or name here: traces are stored.</param>
    public void Add(DateTimeOffset at, string kind, string details = null)
        => _entries.Add(new SimulationTraceEntry(at, kind, details));

    /// <summary>
    /// Gets a hash of everything that happened.
    /// </summary>
    /// <returns>The hash, in hexadecimal digits.</returns>
    public string GetHash()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        foreach (var entry in _entries)
        {
            hash.AppendData(Encoding.UTF8.GetBytes($"{entry.At.UtcTicks}|{entry.Kind}|{entry.Details}\n"));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
