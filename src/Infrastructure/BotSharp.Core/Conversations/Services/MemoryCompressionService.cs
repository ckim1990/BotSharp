namespace BotSharp.Core.Conversations.Services;

public class MemoryCompressionService : IMemoryCompressionService
{
    private readonly IServiceProvider _services;
    private readonly ConversationSetting _settings;
    private readonly ILogger<MemoryCompressionService> _logger;

    // Compression priority weights by entry type (higher = more compressible)
    private static readonly Dictionary<string, float> EntryTypeCompressibility = new()
    {
        { "FunctionCall", 0.95f },
        { "Notification", 0.90f },
        { "SystemMessage", 0.70f },
        { "AssistantResponse", 0.50f },
        { "UserInput", 0.30f },
        { "Other", 0.60f }
    };

    public MemoryCompressionService(
        IServiceProvider services,
        ConversationSetting settings,
        ILogger<MemoryCompressionService> logger)
    {
        _services = services;
        _settings = settings;
        _logger = logger;
    }

    public async Task<MemoryCompressionReport> AnalyzeMemoryForCompression(int? thresholdDaysOverride = null)
    {
        var compressionSettings = _settings.MemoryCompression ?? new MemoryCompressionSetting();
        var thresholdDays = thresholdDaysOverride ?? compressionSettings.ThresholdDays;
        var thresholdDate = DateTime.UtcNow.AddDays(-thresholdDays);

        _logger.LogInformation("Starting memory compression analysis with threshold date {ThresholdDate}", thresholdDate);

        // Step 1: Load conversations older than the threshold
        var conversations = await LoadConversationsBefore(thresholdDate, compressionSettings.BatchSize);
        _logger.LogInformation("Found {Count} conversations with entries before threshold", conversations.Count);

        // Step 2: Load dialog entries and enrich with metadata
        var allEntries = new List<MemoryEntryMetadata>();
        foreach (var conversation in conversations)
        {
            var entries = await LoadAndEnrichEntries(conversation, thresholdDate);
            allEntries.AddRange(entries);
        }

        _logger.LogInformation("Analyzed {Count} dialog entries across {ConvCount} conversations",
            allEntries.Count, conversations.Count);

        // Step 3: Compute compression priority scores
        ComputePriorityScores(allEntries, compressionSettings);

        // Step 4: Build the report
        var report = BuildReport(allEntries, conversations.Count, thresholdDate);

        _logger.LogInformation("Compression analysis complete. Summary: {TotalEntries} entries, {TotalTokens} estimated tokens",
            report.TotalEntriesAnalyzed, report.TotalEstimatedTokens);

        return report;
    }

    private async Task<List<Conversation>> LoadConversationsBefore(DateTime thresholdDate, int batchSize)
    {
        var db = _services.GetRequiredService<IBotSharpRepository>();

        var filter = new ConversationFilter
        {
            Pager = new Pagination { Size = batchSize, Page = 1 },
            EndTime = thresholdDate
        };

        var result = await db.GetConversations(filter);
        return result.Items?.ToList() ?? new List<Conversation>();
    }

    private async Task<List<MemoryEntryMetadata>> LoadAndEnrichEntries(
        Conversation conversation, DateTime thresholdDate)
    {
        var db = _services.GetRequiredService<IBotSharpRepository>();
        var dialogs = await db.GetConversationDialogs(conversation.Id);

        var entries = new List<MemoryEntryMetadata>();
        foreach (var dialog in dialogs)
        {
            var createdTime = dialog.MetaData?.CreatedTime ?? default;

            // Only include entries created before the threshold
            if (createdTime >= thresholdDate && createdTime != default) continue;

            var entryType = ClassifyEntryType(dialog);
            var content = dialog.Content ?? string.Empty;
            var estimatedTokens = EstimateTokenCount(content);
            var ageDays = (int)(DateTime.UtcNow - createdTime).TotalDays;

            entries.Add(new MemoryEntryMetadata
            {
                ConversationId = conversation.Id,
                MessageId = dialog.MetaData?.MessageId ?? string.Empty,
                Role = dialog.MetaData?.Role ?? string.Empty,
                MessageType = dialog.MetaData?.MessageType ?? string.Empty,
                EntryType = entryType,
                EstimatedTokenCount = estimatedTokens,
                CreatedTime = createdTime,
                AgeDays = ageDays,
                RetrievalFrequency = conversation.DialogCount,
                Content = content
            });
        }

        return entries;
    }

    private static string ClassifyEntryType(DialogElement dialog)
    {
        var role = dialog.MetaData?.Role ?? string.Empty;
        var messageType = dialog.MetaData?.MessageType ?? string.Empty;

        if (role == AgentRole.Function || messageType == MessageTypeName.FunctionCall)
            return "FunctionCall";

        if (messageType == MessageTypeName.Notification)
            return "Notification";

        if (role == AgentRole.System)
            return "SystemMessage";

        if (role == AgentRole.User)
            return "UserInput";

        if (role == AgentRole.Assistant || role == AgentRole.Model)
            return "AssistantResponse";

        return "Other";
    }

    /// <summary>
    /// Estimate token count using a simple heuristic: ~4 characters per token on average.
    /// </summary>
    private static int EstimateTokenCount(string content)
    {
        if (string.IsNullOrEmpty(content)) return 0;
        return Math.Max(1, content.Length / 4);
    }

    private static void ComputePriorityScores(
        List<MemoryEntryMetadata> entries,
        MemoryCompressionSetting settings)
    {
        if (entries.Count == 0) return;

        var maxAge = entries.Max(e => e.AgeDays);
        var maxFrequency = entries.Max(e => e.RetrievalFrequency);

        foreach (var entry in entries)
        {
            // Normalize age: older = higher score (more compressible)
            var ageScore = maxAge > 0 ? (float)entry.AgeDays / maxAge : 0f;

            // Type compressibility score
            var typeScore = EntryTypeCompressibility.GetValueOrDefault(entry.EntryType, 0.5f);

            // Frequency score: lower frequency = higher compression priority
            var frequencyScore = maxFrequency > 0
                ? 1.0f - ((float)entry.RetrievalFrequency / maxFrequency)
                : 0.5f;

            entry.CompressionPriority =
                (ageScore * settings.AgeWeight) +
                (typeScore * settings.TypeWeight) +
                (frequencyScore * settings.FrequencyWeight);
        }
    }

    private MemoryCompressionReport BuildReport(
        List<MemoryEntryMetadata> allEntries,
        int conversationsAnalyzed,
        DateTime thresholdDate)
    {
        var report = new MemoryCompressionReport
        {
            ThresholdDate = thresholdDate,
            ConversationsAnalyzed = conversationsAnalyzed,
            TotalEntriesAnalyzed = allEntries.Count,
            TotalEstimatedTokens = allEntries.Sum(e => (long)e.EstimatedTokenCount)
        };

        // Stats by type
        var groups = allEntries.GroupBy(e => e.EntryType);
        foreach (var group in groups.OrderByDescending(g => g.Count()))
        {
            var tokens = group.Select(e => e.EstimatedTokenCount).ToList();
            report.StatsByType.Add(new EntryTypeStats
            {
                EntryType = group.Key,
                Count = group.Count(),
                AverageTokenCount = tokens.Count > 0 ? tokens.Average() : 0,
                TotalTokenCount = tokens.Sum(),
                MinTokenCount = tokens.Count > 0 ? tokens.Min() : 0,
                MaxTokenCount = tokens.Count > 0 ? tokens.Max() : 0,
                AverageAgeDays = group.Average(e => e.AgeDays)
            });
        }

        // Entries sorted by priority (highest first)
        report.EntriesByPriority = allEntries
            .OrderByDescending(e => e.CompressionPriority)
            .ToList();

        // Generate summary
        report.Summary = GenerateSummary(report);

        return report;
    }

    private static string GenerateSummary(MemoryCompressionReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== Memory Compression Analysis Summary ===");
        sb.AppendLine();
        sb.AppendLine($"Analysis Date: {report.AnalysisTimestamp:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine($"Threshold Date: {report.ThresholdDate:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine($"Conversations Analyzed: {report.ConversationsAnalyzed}");
        sb.AppendLine($"Total Entries Analyzed: {report.TotalEntriesAnalyzed}");
        sb.AppendLine($"Total Estimated Tokens: {report.TotalEstimatedTokens:N0}");
        sb.AppendLine();

        // Per-type breakdown
        sb.AppendLine("--- Entries Per Type ---");
        foreach (var stat in report.StatsByType)
        {
            sb.AppendLine($"  {stat.EntryType}: {stat.Count} entries, " +
                          $"avg {stat.AverageTokenCount:F0} tokens/entry, " +
                          $"total {stat.TotalTokenCount:N0} tokens, " +
                          $"avg age {stat.AverageAgeDays:F0} days");
        }
        sb.AppendLine();

        // Compression recommendations
        sb.AppendLine("--- Compression Recommendations ---");
        sb.AppendLine();

        // What can be compressed
        sb.AppendLine("WHAT CAN BE COMPRESSED:");
        var functionCallStats = report.StatsByType.FirstOrDefault(s => s.EntryType == "FunctionCall");
        var notificationStats = report.StatsByType.FirstOrDefault(s => s.EntryType == "Notification");
        var systemStats = report.StatsByType.FirstOrDefault(s => s.EntryType == "SystemMessage");
        var assistantStats = report.StatsByType.FirstOrDefault(s => s.EntryType == "AssistantResponse");
        var userStats = report.StatsByType.FirstOrDefault(s => s.EntryType == "UserInput");

        if (functionCallStats != null && functionCallStats.Count > 0)
        {
            sb.AppendLine($"  1. FunctionCall entries ({functionCallStats.Count} entries, {functionCallStats.TotalTokenCount:N0} tokens)");
            sb.AppendLine("     - Highest compressibility. Tool invocations and their raw outputs can be");
            sb.AppendLine("       replaced with a brief summary of what action was taken and the key result.");
        }

        if (notificationStats != null && notificationStats.Count > 0)
        {
            sb.AppendLine($"  2. Notification entries ({notificationStats.Count} entries, {notificationStats.TotalTokenCount:N0} tokens)");
            sb.AppendLine("     - System notifications are ephemeral and can be safely summarized or removed.");
        }

        if (systemStats != null && systemStats.Count > 0)
        {
            sb.AppendLine($"  3. SystemMessage entries ({systemStats.Count} entries, {systemStats.TotalTokenCount:N0} tokens)");
            sb.AppendLine("     - Repeated system prompts can be deduplicated; context-setting messages");
            sb.AppendLine("       can be merged into a single summary per conversation.");
        }

        if (assistantStats != null && assistantStats.Count > 0)
        {
            sb.AppendLine($"  4. AssistantResponse entries ({assistantStats.Count} entries, {assistantStats.TotalTokenCount:N0} tokens)");
            sb.AppendLine("     - Long assistant responses can be condensed to key points and decisions.");
            sb.AppendLine("       Older responses have diminishing relevance and are good candidates.");
        }

        if (userStats != null && userStats.Count > 0)
        {
            sb.AppendLine($"  5. UserInput entries ({userStats.Count} entries, {userStats.TotalTokenCount:N0} tokens)");
            sb.AppendLine("     - Lowest compressibility. User inputs carry intent and should be preserved");
            sb.AppendLine("       as much as possible; only very old, redundant messages should be summarized.");
        }

        sb.AppendLine();
        sb.AppendLine("WHICH CLUSTERS SHOULD BE SUMMARIZED FIRST:");

        // Identify top priority clusters
        var topEntries = report.EntriesByPriority.Take(Math.Min(100, report.EntriesByPriority.Count)).ToList();
        var topClusters = topEntries
            .GroupBy(e => e.EntryType)
            .OrderByDescending(g => g.Sum(e => e.EstimatedTokenCount))
            .ToList();

        var rank = 1;
        foreach (var cluster in topClusters)
        {
            var totalTokens = cluster.Sum(e => e.EstimatedTokenCount);
            var avgPriority = cluster.Average(e => e.CompressionPriority);
            sb.AppendLine($"  {rank}. {cluster.Key} (top {cluster.Count()} entries, " +
                          $"{totalTokens:N0} tokens, avg priority {avgPriority:F3})");
            rank++;
        }

        sb.AppendLine();
        sb.AppendLine("NOTE: Original memory entries are preserved. This analysis is read-only.");

        return sb.ToString();
    }
}
