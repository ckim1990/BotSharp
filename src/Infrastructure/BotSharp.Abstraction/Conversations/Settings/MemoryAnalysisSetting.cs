namespace BotSharp.Abstraction.Conversations.Settings;

public class MemoryAnalysisSetting
{
    public int RetentionDays { get; set; } = 30;
    public int ConversationPageSize { get; set; } = 200;
    public int LogPageSize { get; set; } = 200;
    public int ReportEntryLimit { get; set; } = 200;
    public bool IncludeContentLogs { get; set; } = true;
    public bool IncludeStateLogs { get; set; } = false;
    public MemoryPriorityWeightSetting PriorityWeights { get; set; } = new();
}

public class MemoryPriorityWeightSetting
{
    public float AgeDays { get; set; } = 1.0f;
    public float Frequency { get; set; } = 1.0f;
    public MemoryEntryTypeWeights TypeWeights { get; set; } = new();
}

public class MemoryEntryTypeWeights
{
    public float UserInput { get; set; } = 0.7f;
    public float ToolOutput { get; set; } = 1.2f;
    public float Step { get; set; } = 1.1f;
    public float AssistantResponse { get; set; } = 0.9f;
    public float Notification { get; set; } = 0.6f;
    public float Other { get; set; } = 1.0f;
}
