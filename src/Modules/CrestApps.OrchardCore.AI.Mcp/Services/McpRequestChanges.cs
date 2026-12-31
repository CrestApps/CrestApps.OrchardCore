using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Diagnostics;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// What an MCP request committed itself, before it ended, and the work it had deferred for that. When it fails after that,
/// the committed part and its deferred work stay.
/// </summary>
internal sealed class McpRequestChanges
{
    private readonly ShellScope _scope;
    private bool _hasChangedSinceTheCommit = true;
    private int _deferredTasksToKeep;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpRequestChanges"/> class.
    /// </summary>
    /// <param name="scope">The scope of the request.</param>
    public McpRequestChanges(ShellScope scope)
    {
        _scope = scope;
    }

    /// <summary>
    /// Gets a value indicating whether changes were committed.
    /// </summary>
    public bool AreCommitted { get; private set; }

    /// <summary>
    /// Gets a value indicating whether changes were committed, and nothing has changed since.
    /// </summary>
    public bool AreAllCommitted => AreCommitted && !_hasChangedSinceTheCommit;

    /// <summary>
    /// Notes that everything up to now is committed.
    /// </summary>
    public void NoteCommit()
    {
        AreCommitted = true;
        _hasChangedSinceTheCommit = false;
    }

    /// <summary>
    /// Notes that something is about to change. Work that was deferred between the last commit and this, as a service does
    /// that saves first and then tells others, is about what was committed.
    /// </summary>
    public void NoteChange()
    {
        if (!_hasChangedSinceTheCommit)
        {
            _hasChangedSinceTheCommit = true;
            _deferredTasksToKeep = GetDeferredTasks(_scope)?.Count ?? 0;
        }
    }

    /// <summary>
    /// Drops the work that was deferred for what is undone: everything since the first change after the last commit, or all of
    /// it when there was no commit. Work that has to run also then, such as a notice about the failure, stays
    /// (<see cref="DeferredWork.AddEvenWhenUndone"/>). A task that collects the changes of the whole request stays or goes as one.
    /// </summary>
    /// <returns>The work that is left.</returns>
    public IReadOnlyList<Func<ShellScope, Task>> DropWorkOfUndoneChanges()
    {
        if (GetDeferredTasks(_scope) is not { } tasks)
        {
            return [];
        }

        for (var i = tasks.Count - 1; _hasChangedSinceTheCommit && i >= _deferredTasksToKeep; i--)
        {
            if (!DeferredWork.RunsEvenWhenUndone(tasks[i]))
            {
                tasks.RemoveAt(i);
            }
        }

        // With a commit, what the scope defers from here on is about what is stored.
        _hasChangedSinceTheCommit &= !AreCommitted;

        return tasks;
    }

    // A scope has no way to take deferred work back. Without this field the MCP site tests of failed tools fail.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_deferredTasks")]
    private static extern ref List<Func<ShellScope, Task>> GetDeferredTasks(ShellScope scope);
}
