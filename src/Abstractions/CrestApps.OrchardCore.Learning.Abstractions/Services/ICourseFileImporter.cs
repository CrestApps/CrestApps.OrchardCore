using System.Security.Claims;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Turns an uploaded file into a course item, such as a learning package, so that a course can be started from it in one
/// action. A module that reads a kind of file registers one.
/// </summary>
public interface ICourseFileImporter
{
    /// <summary>
    /// Gets the extensions the importer reads, such as <c>.zip</c>, separated by commas.
    /// </summary>
    string AcceptedExtensions { get; }

    /// <summary>
    /// Gets what the file is, for the label of its field.
    /// </summary>
    LocalizedString Label { get; }

    /// <summary>
    /// Gets which files it reads and how large they can be, for the hint of its field.
    /// </summary>
    LocalizedString Hint { get; }

    /// <summary>
    /// Returns whether a person may import this kind of file.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    Task<bool> CanImportAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the file into a new course item that isn't saved yet: the caller puts it in a course and saves both.
    /// </summary>
    /// <param name="fileName">The name the file was uploaded with.</param>
    /// <param name="content">The file's content.</param>
    /// <param name="user">The person who imports it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The item, or why the file was refused.</returns>
    Task<CourseFileImport> ImportAsync(string fileName, Stream content, ClaimsPrincipal user, CancellationToken cancellationToken = default);
}
