namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// A notification a test site sent to one of its users.
/// </summary>
/// <param name="UserName">The user it was for.</param>
/// <param name="Subject">The subject.</param>
/// <param name="Body">The text body, or the HTML one when there is no text, or the summary when there is neither.</param>
/// <param name="Type">The kind of notification, when the sender gave one.</param>
/// <param name="ReferenceId">The record it is about, when the sender gave one.</param>
public sealed record RecordedNotification(string UserName, string Subject, string Body, string Type, string ReferenceId);
