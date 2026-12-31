using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using YesSql;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// A note that another process changes after a session has read it, so the session can't store a change of its own.
/// </summary>
internal static class OvertakenNote
{
    /// <summary>
    /// Reads such a note. Saved again with a concurrency check, it makes the commit of the session fail.
    /// </summary>
    /// <param name="session">The session, which must not have written anything yet: the other process needs to write.</param>
    /// <returns>The note, as it was before the other process changed it.</returns>
    public static async Task<McpNote> LoadAsync(ISession session)
    {
        await ShellScope.UsingChildScopeAsync(scope => scope.ServiceProvider.GetRequiredService<ISession>().SaveAsync(new McpNote { Text = "overtaken" }));

        var note = await FindAsync(session);

        await ShellScope.UsingChildScopeAsync(async scope =>
        {
            var otherSession = scope.ServiceProvider.GetRequiredService<ISession>();
            var sameNote = await FindAsync(otherSession);
            sameNote.SavedBy = "another process";

            await otherSession.SaveAsync(sameNote, checkConcurrency: true);
        });

        note.SavedBy = "this session";

        return note;
    }

    private static async Task<McpNote> FindAsync(ISession session)
        => (await session.Query<McpNote>().ListAsync()).Last(note => note.Text == "overtaken");
}
