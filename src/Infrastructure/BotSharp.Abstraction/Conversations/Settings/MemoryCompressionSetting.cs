namespace BotSharp.Abstraction.Conversations.Settings;

public class MemoryCompressionSetting
{
    /// <summary>
    /// Number of days after which memory entries are eligible for compression analysis.
    /// Entries older than this threshold are candidates for semantic compression.
    /// </summary>
    public int ThresholdDays { get; set; } = 30;

    /// <summary>
    /// Maximum number of conversations to analyze per batch.
    /// </summary>
    public int BatchSize { get; set; } = 200;

    /// <summary>
    /// Weight multiplier for entry age when computing compression priority (0.0 - 1.0).
    /// </summary>
    public float AgeWeight { get; set; } = 0.4f;

    /// <summary>
    /// Weight multiplier for entry type when computing compression priority (0.0 - 1.0).
    /// </summary>
    public float TypeWeight { get; set; } = 0.3f;

    /// <summary>
    /// Weight multiplier for retrieval frequency when computing compression priority (0.0 - 1.0).
    /// Lower frequency = higher compression priority.
    /// </summary>
    public float FrequencyWeight { get; set; } = 0.3f;
}
