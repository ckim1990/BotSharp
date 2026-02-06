namespace BotSharp.Abstraction.Conversations;

public interface IMemoryCompressionService
{
    /// <summary>
    /// Analyze conversation memory entries older than the configured threshold
    /// and produce a compression analysis report with statistics and priority rankings.
    /// Original entries are never modified.
    /// </summary>
    /// <param name="thresholdDaysOverride">Optional override for the threshold days setting.</param>
    /// <returns>A report with per-type statistics, priority-sorted entries, and a summary.</returns>
    Task<MemoryCompressionReport> AnalyzeMemoryForCompression(int? thresholdDaysOverride = null);
}
