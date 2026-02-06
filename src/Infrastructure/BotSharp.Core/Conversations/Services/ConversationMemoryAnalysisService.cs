using System.Text.RegularExpressions;
using BotSharp.Abstraction.Loggers.Models;

namespace BotSharp.Core.Conversations.Services;

public class ConversationMemoryAnalysisService : IConversationMemoryAnalysisService
{
    private static readonly Regex TokenRegex = new(@"\p{L}+|\p{N}+|[^\s\p{L}\p{N}]", RegexOptions.Compiled);
    private readonly IBotSharpRepository _repository;
    private readonly ConversationSetting _settings;
    private readonly ILogger<ConversationMemoryAnalysisService> _logger;

    public ConversationMemoryAnalysisService(
        IBotSharpRepository repository,
        ConversationSetting settings,
        ILogger<ConversationMemoryAnalysisService> logger)
    {
        _repository = repository;
        _settings = settings;
        _logger = logger;
    }

    public async Task<ConversationMemoryReport> BuildReport(MemoryAnalysisRequest? request = null)
    {
        request ??= new MemoryAnalysisRequest();
        var memorySettings = _settings.MemoryAnalysis ?? new MemoryAnalysisSetting();

        var thresholdDays = request.ThresholdDays ?? memorySettings.RetentionDays;
        if (thresholdDays <= 0)
        {
            thresholdDays = memorySettings.RetentionDays > 0 ? memorySettings.RetentionDays : 30;
        }

        var reportLimit = request.MaxEntries ?? memorySettings.ReportEntryLimit;
        if (reportLimit < 0)
        {
            reportLimit = memorySettings.ReportEntryLimit;
        }

        var analysisTime = DateTime.UtcNow;
        var thresholdTime = analysisTime.AddDays(-thresholdDays);

        var conversations = await LoadConversations(request, thresholdTime, memorySettings);
        var entries = new List<MemoryPriorityEntry>();

        foreach (var conversation in conversations)
        {
            if (string.IsNullOrWhiteSpace(conversation.Id))
            {
                continue;
            }

            var accessStats = await BuildAccessStats(conversation.Id, memorySettings);
            var dialogs = await _repository.GetConversationDialogs(conversation.Id);

            foreach (var dialog in dialogs)
            {
                var meta = dialog.MetaData;
                var createdTime = meta?.CreatedTime ?? DateTime.UtcNow;
                if (createdTime == default)
                {
                    createdTime = DateTime.UtcNow;
                }

                if (createdTime >= thresholdTime)
                {
                    continue;
                }

                var entryType = ResolveEntryType(dialog);
                var tokenCount = EstimateTokenCount(dialog);
                var messageId = meta?.MessageId ?? string.Empty;
                var accessKey = BuildAccessKey(conversation.Id, messageId);
                var access = accessStats.TryGetValue(accessKey, out var stats) ? stats : null;
                var lastAccessed = access?.LastAccessed ?? createdTime;
                var retrievalFrequency = access?.AccessCount ?? 0;
                var priorityScore = ComputePriorityScore(analysisTime, lastAccessed, entryType, retrievalFrequency, memorySettings.PriorityWeights);

                entries.Add(new MemoryPriorityEntry
                {
                    ConversationId = conversation.Id,
                    MessageId = messageId,
                    EntryType = entryType,
                    Role = meta?.Role,
                    MessageType = meta?.MessageType,
                    FunctionName = meta?.FunctionName,
                    TokenCount = tokenCount,
                    CreatedTime = createdTime,
                    LastAccessed = lastAccessed,
                    RetrievalFrequency = retrievalFrequency,
                    PriorityScore = priorityScore
                });
            }
        }

        var entryTypeStats = entries
            .GroupBy(entry => entry.EntryType)
            .Select(group => new MemoryEntryTypeStats
            {
                EntryType = group.Key,
                Count = group.Count(),
                AverageTokenCount = group.Any() ? group.Average(entry => entry.TokenCount) : 0
            })
            .OrderByDescending(stat => stat.Count)
            .ToList();

        var prioritizedEntries = entries
            .OrderByDescending(entry => entry.PriorityScore)
            .ThenByDescending(entry => entry.TokenCount)
            .ThenBy(entry => entry.LastAccessed)
            .ToList();

        if (reportLimit > 0)
        {
            prioritizedEntries = prioritizedEntries.Take(reportLimit).ToList();
        }

        return new ConversationMemoryReport
        {
            GeneratedAt = analysisTime,
            ThresholdTime = thresholdTime,
            TotalEntryCount = entries.Count,
            EntryTypeStats = entryTypeStats,
            PrioritizedEntries = prioritizedEntries
        };
    }

    private async Task<List<Conversation>> LoadConversations(
        MemoryAnalysisRequest request,
        DateTime thresholdTime,
        MemoryAnalysisSetting memorySettings)
    {
        var pageSize = memorySettings.ConversationPageSize > 0 ? memorySettings.ConversationPageSize : 200;
        var filter = new ConversationFilter
        {
            EndTime = thresholdTime,
            Id = request.ConversationId,
            AgentId = request.AgentId,
            UserId = request.UserId
        };

        var conversations = new List<Conversation>();
        var page = 1;

        while (true)
        {
            filter.Pager = new Pagination
            {
                Page = page,
                Size = pageSize
            };

            var batch = await _repository.GetConversations(filter);
            var items = batch.Items?.ToList() ?? new List<Conversation>();
            if (items.Count == 0)
            {
                break;
            }

            conversations.AddRange(items);

            if (items.Count < pageSize)
            {
                break;
            }

            page++;
        }

        return conversations;
    }

    private async Task<Dictionary<string, MemoryAccessStats>> BuildAccessStats(
        string conversationId,
        MemoryAnalysisSetting memorySettings)
    {
        var stats = new Dictionary<string, MemoryAccessStats>(StringComparer.OrdinalIgnoreCase);

        if (memorySettings.IncludeContentLogs && _settings.EnableContentLog)
        {
            await UpdateAccessStatsFromContentLogs(stats, conversationId, memorySettings);
        }

        if (memorySettings.IncludeStateLogs && _settings.EnableStateLog)
        {
            await UpdateAccessStatsFromStateLogs(stats, conversationId, memorySettings);
        }

        return stats;
    }

    private async Task UpdateAccessStatsFromContentLogs(
        Dictionary<string, MemoryAccessStats> stats,
        string conversationId,
        MemoryAnalysisSetting memorySettings)
    {
        var pageSize = memorySettings.LogPageSize > 0 ? memorySettings.LogPageSize : 200;
        var filter = new ConversationLogFilter
        {
            Size = pageSize,
            StartTime = DateTime.UtcNow
        };

        DateTime? lastStart = null;
        while (true)
        {
            var page = await _repository.GetConversationContentLogs(conversationId, filter);
            var items = page.Items?.ToList() ?? new List<ContentLogOutputModel>();
            if (items.Count == 0)
            {
                break;
            }

            foreach (var log in items)
            {
                if (string.IsNullOrWhiteSpace(log.MessageId))
                {
                    continue;
                }

                var key = BuildAccessKey(conversationId, log.MessageId);
                UpdateAccessStats(stats, key, log.CreatedTime);
            }

            if (!page.NextTime.HasValue || items.Count < pageSize)
            {
                break;
            }

            var nextStart = page.NextTime.Value.AddTicks(-1);
            if (lastStart.HasValue && nextStart >= lastStart.Value)
            {
                _logger.LogWarning("Conversation content log paging stopped early for {ConversationId}.", conversationId);
                break;
            }

            lastStart = nextStart;
            filter.StartTime = nextStart;
        }
    }

    private async Task UpdateAccessStatsFromStateLogs(
        Dictionary<string, MemoryAccessStats> stats,
        string conversationId,
        MemoryAnalysisSetting memorySettings)
    {
        var pageSize = memorySettings.LogPageSize > 0 ? memorySettings.LogPageSize : 200;
        var filter = new ConversationLogFilter
        {
            Size = pageSize,
            StartTime = DateTime.UtcNow
        };

        DateTime? lastStart = null;
        while (true)
        {
            var page = await _repository.GetConversationStateLogs(conversationId, filter);
            var items = page.Items?.ToList() ?? new List<ConversationStateLogModel>();
            if (items.Count == 0)
            {
                break;
            }

            foreach (var log in items)
            {
                if (string.IsNullOrWhiteSpace(log.MessageId))
                {
                    continue;
                }

                var key = BuildAccessKey(conversationId, log.MessageId);
                UpdateAccessStats(stats, key, log.CreatedTime);
            }

            if (!page.NextTime.HasValue || items.Count < pageSize)
            {
                break;
            }

            var nextStart = page.NextTime.Value.AddTicks(-1);
            if (lastStart.HasValue && nextStart >= lastStart.Value)
            {
                _logger.LogWarning("Conversation state log paging stopped early for {ConversationId}.", conversationId);
                break;
            }

            lastStart = nextStart;
            filter.StartTime = nextStart;
        }
    }

    private static void UpdateAccessStats(
        Dictionary<string, MemoryAccessStats> stats,
        string key,
        DateTime accessedTime)
    {
        if (!stats.TryGetValue(key, out var entry))
        {
            entry = new MemoryAccessStats();
            stats[key] = entry;
        }

        entry.AccessCount++;
        if (entry.LastAccessed == default || entry.LastAccessed < accessedTime)
        {
            entry.LastAccessed = accessedTime;
        }
    }

    private static string ResolveEntryType(DialogElement dialog)
    {
        var role = dialog.MetaData?.Role;
        var messageType = dialog.MetaData?.MessageType;

        if (messageType == MessageTypeName.Notification)
        {
            return MemoryEntryType.Notification;
        }

        if (messageType == MessageTypeName.FunctionCall)
        {
            return MemoryEntryType.ToolOutput;
        }

        return role switch
        {
            AgentRole.User => MemoryEntryType.UserInput,
            AgentRole.Function => MemoryEntryType.ToolOutput,
            AgentRole.System => MemoryEntryType.Step,
            AgentRole.Assistant => MemoryEntryType.AssistantResponse,
            AgentRole.Model => MemoryEntryType.AssistantResponse,
            _ => MemoryEntryType.Other
        };
    }

    private static int EstimateTokenCount(DialogElement dialog)
    {
        var text = ExtractText(dialog);
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        return TokenRegex.Matches(text).Count;
    }

    private static string ExtractText(DialogElement dialog)
    {
        var content = !string.IsNullOrWhiteSpace(dialog.SecondaryContent) ? dialog.SecondaryContent : dialog.Content;

        if (dialog.MetaData?.Role == AgentRole.User && !string.IsNullOrWhiteSpace(dialog.Payload))
        {
            content = dialog.Payload;
        }

        return content ?? string.Empty;
    }

    private static double ComputePriorityScore(
        DateTime analysisTime,
        DateTime lastAccessed,
        string entryType,
        int retrievalFrequency,
        MemoryPriorityWeightSetting weights)
    {
        var ageDays = Math.Max(0, (analysisTime - lastAccessed).TotalDays);
        var typeWeight = GetTypeWeight(entryType, weights.TypeWeights);
        var frequencyPenalty = Math.Log(retrievalFrequency + 1) * weights.Frequency;
        return ageDays * weights.AgeDays + typeWeight - frequencyPenalty;
    }

    private static float GetTypeWeight(string entryType, MemoryEntryTypeWeights weights)
    {
        return entryType switch
        {
            MemoryEntryType.UserInput => weights.UserInput,
            MemoryEntryType.ToolOutput => weights.ToolOutput,
            MemoryEntryType.Step => weights.Step,
            MemoryEntryType.AssistantResponse => weights.AssistantResponse,
            MemoryEntryType.Notification => weights.Notification,
            _ => weights.Other
        };
    }

    private static string BuildAccessKey(string conversationId, string messageId)
    {
        return $"{conversationId}:{messageId}";
    }

    private sealed class MemoryAccessStats
    {
        public int AccessCount { get; set; }
        public DateTime LastAccessed { get; set; }
    }
}
