namespace CrestApps.OrchardCore.AI.Agent.Communications;

/// <summary>
/// Names the texts of the AI tools to the outbound rules.
/// </summary>
public static class AIToolTexts
{
    /// <summary>
    /// The source of a text an AI sends with the <c>sendSmsMessage</c> tool.
    /// </summary>
    public const string SourceKey = "ai.send-sms";

    /// <summary>
    /// The source of the fixed text that checks an SMS provider.
    /// </summary>
    public const string TestSourceKey = "ai.test-sms";
}
