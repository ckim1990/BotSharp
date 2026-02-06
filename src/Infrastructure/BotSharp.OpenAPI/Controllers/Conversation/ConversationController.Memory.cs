namespace BotSharp.OpenAPI.Controllers;

public partial class ConversationController
{
    [HttpGet("/conversation/memory/report")]
    public async Task<ConversationMemoryReport> GetConversationMemoryReport([FromQuery] MemoryAnalysisRequest? request)
    {
        var analyzer = _services.GetRequiredService<IConversationMemoryAnalysisService>();
        return await analyzer.BuildReport(request);
    }
}
