using System.Collections.Concurrent;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// A Moodle backup extracted for one read of an import: its folder and what was read from it.
/// </summary>
/// <param name="Folder">The folder the backup was extracted to.</param>
/// <param name="Backup">The backup.</param>
internal sealed record MoodleWorkspace(string Folder, MoodleBackup Backup);
