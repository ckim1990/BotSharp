namespace BotSharp.Abstraction.Conversations.Models;

public class MemoryAnalysisRequest
{
    public int? ThresholdDays { get; set; }
    public int? MaxEntries { get; set; }
    public string? ConversationId { get; set; }
    public string? AgentId { get; set; }
    public string? UserId { get; set; }
}

public class ConversationMemoryReport
{
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    public DateTime ThresholdTime { get; set; }
    public int TotalEntryCount { get; set; }
    public List<MemoryEntryTypeStats> EntryTypeStats { get; set; } = new();
    public List<MemoryPriorityEntry> PrioritizedEntries { get; set; } = new();
}

public class MemoryEntryTypeStats
{
    public string EntryType { get; set; } = string.Empty;
    public int Count { get; set; }
    public double AverageTokenCount { get; set; }
}

public class MemoryPriorityEntry
{
    public string ConversationId { get; set; } = string.Empty;
    public string MessageId { get; set; } = string.Empty;
    public string EntryType { get; set; } = string.Empty;
    public string? Role { get; set; }
    public string? MessageType { get; set; }
    public string? FunctionName { get; set; }
    public int TokenCount { get; set; }
    public DateTime CreatedTime { get; set; }
    public DateTime LastAccessed { get; set; }
    public int RetrievalFrequency { get; set; }
    public double PriorityScore { get; set; }
}
