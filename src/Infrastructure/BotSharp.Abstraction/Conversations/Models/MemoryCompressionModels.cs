namespace BotSharp.Abstraction.Conversations.Models;

/// <summary>
/// Enriched metadata for a dialog entry used in compression analysis.
/// </summary>
public class MemoryEntryMetadata
{
    public string ConversationId { get; set; } = string.Empty;
    public string MessageId { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string MessageType { get; set; } = string.Empty;

    /// <summary>
    /// Categorized entry type for compression grouping.
    /// Values: UserInput, AssistantResponse, FunctionCall, SystemMessage, Notification, Other
    /// </summary>
    public string EntryType { get; set; } = string.Empty;

    /// <summary>
    /// Estimated token count for the entry content.
    /// Uses a simple word/whitespace heuristic (content length / 4).
    /// </summary>
    public int EstimatedTokenCount { get; set; }

    /// <summary>
    /// When the entry was created.
    /// </summary>
    public DateTime CreatedTime { get; set; }

    /// <summary>
    /// Age in days from the analysis threshold date.
    /// </summary>
    public int AgeDays { get; set; }

    /// <summary>
    /// Simulated retrieval frequency score.
    /// Based on conversation dialog count as a proxy for how often the conversation is accessed.
    /// </summary>
    public int RetrievalFrequency { get; set; }

    /// <summary>
    /// Computed priority score for compression (higher = compress first).
    /// </summary>
    public float CompressionPriority { get; set; }

    /// <summary>
    /// Original content preserved for reference.
    /// </summary>
    public string Content { get; set; } = string.Empty;
}

/// <summary>
/// Statistics for a specific entry type.
/// </summary>
public class EntryTypeStats
{
    public string EntryType { get; set; } = string.Empty;
    public int Count { get; set; }
    public double AverageTokenCount { get; set; }
    public int TotalTokenCount { get; set; }
    public int MinTokenCount { get; set; }
    public int MaxTokenCount { get; set; }
    public double AverageAgeDays { get; set; }
}

/// <summary>
/// Full compression analysis report.
/// </summary>
public class MemoryCompressionReport
{
    /// <summary>
    /// When the analysis was performed.
    /// </summary>
    public DateTime AnalysisTimestamp { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// The configured threshold date. Entries before this date are analyzed.
    /// </summary>
    public DateTime ThresholdDate { get; set; }

    /// <summary>
    /// Number of conversations analyzed.
    /// </summary>
    public int ConversationsAnalyzed { get; set; }

    /// <summary>
    /// Total number of dialog entries analyzed.
    /// </summary>
    public int TotalEntriesAnalyzed { get; set; }

    /// <summary>
    /// Total estimated token count across all analyzed entries.
    /// </summary>
    public long TotalEstimatedTokens { get; set; }

    /// <summary>
    /// Breakdown of statistics per entry type.
    /// </summary>
    public List<EntryTypeStats> StatsByType { get; set; } = new();

    /// <summary>
    /// Entries sorted by compression priority (highest first).
    /// </summary>
    public List<MemoryEntryMetadata> EntriesByPriority { get; set; } = new();

    /// <summary>
    /// Human-readable summary answering what can be compressed and what should be summarized first.
    /// </summary>
    public string Summary { get; set; } = string.Empty;
}
