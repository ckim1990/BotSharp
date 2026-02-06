namespace BotSharp.Abstraction.Conversations;

public interface IConversationMemoryAnalysisService
{
    Task<ConversationMemoryReport> BuildReport(MemoryAnalysisRequest? request = null);
}
