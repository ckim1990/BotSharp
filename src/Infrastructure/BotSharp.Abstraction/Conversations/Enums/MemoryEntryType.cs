namespace BotSharp.Abstraction.Conversations.Enums;

public static class MemoryEntryType
{
    public const string UserInput = "user_input";
    public const string ToolOutput = "tool_output";
    public const string Step = "step";
    public const string AssistantResponse = "assistant_response";
    public const string Notification = "notification";
    public const string Other = "other";
}
