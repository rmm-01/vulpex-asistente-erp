using VulpexAsistente.Api.Data;
using VulpexAsistente.Api.Endpoints;
using VulpexAsistente.Api.Engine;
using VulpexAsistente.Api.Engine.Tools;
using VulpexAsistente.Api.Models;

var builder = WebApplication.CreateBuilder(args);

var origenes = builder.Configuration.GetSection("Asistente:OrigenesPermitidos").Get<string[]>()
    ?? ["http://localhost:4200", "http://127.0.0.1:4200"];
builder.Services.AddCors(opciones =>
{
    opciones.AddDefaultPolicy(politica => politica
        .WithOrigins(origenes)
        .AllowAnyHeader()
        .AllowAnyMethod());
});

builder.Services.AddSingleton(sp =>
{
    var entorno = sp.GetRequiredService<IHostEnvironment>();
    var configuracion = sp.GetRequiredService<IConfiguration>();
    var ruta = configuracion["Asistente:RutaBaseDatos"] ?? Path.Combine("data", "vulpex-demo.db");
    if (!Path.IsPathRooted(ruta)) ruta = Path.Combine(entorno.ContentRootPath, ruta);
    return new DemoDatabase(ruta);
});

builder.Services.AddSingleton<SqlReadOnlyGuard>();
builder.Services.AddSingleton<SqlReadOnlyExecutor>();

builder.Services.AddSingleton<IAssistantTool, VentasPorPeriodoTool>();
builder.Services.AddSingleton<IAssistantTool, StockCriticoTool>();
builder.Services.AddSingleton<IAssistantTool, EquiposTool>();
builder.Services.AddSingleton<IAssistantTool, OrdenesPorVencerTool>();
builder.Services.AddSingleton<IAssistantTool, ProponerReposicionTool>();
builder.Services.AddSingleton<IAssistantTool, CuentasPorCobrarTool>();
builder.Services.AddSingleton<IAssistantTool, ComprasPendientesTool>();
builder.Services.AddSingleton<IAssistantTool, RequerimientosPendientesTool>();
builder.Services.AddSingleton<IAssistantTool, ProponerRequerimientoTool>();
builder.Services.AddSingleton<IAssistantTool, DescribirTablasTool>();
builder.Services.AddSingleton<IAssistantTool, ConsultarSqlTool>();

builder.Services.AddSingleton<ToolRegistry>();
builder.Services.AddSingleton<ProposalStore>();
builder.Services.AddSingleton<ConversationStore>();
builder.Services.AddSingleton<DemoChatModel>();

builder.Services.AddSingleton<IChatModel>(sp =>
{
    var configuracion = sp.GetRequiredService<IConfiguration>();
    var proveedor = (configuracion["Asistente:Proveedor"] ?? "demo").Trim().ToLowerInvariant();
    var apiKey = configuracion["Asistente:AnthropicApiKey"] ?? Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") ?? string.Empty;

    if (proveedor == "anthropic" && !string.IsNullOrWhiteSpace(apiKey))
    {
        var modelo = configuracion["Asistente:Modelo"] ?? "claude-sonnet-4-5";
        var url = configuracion["Asistente:AnthropicUrl"] ?? "https://api.anthropic.com/v1/messages";
        var maxTokens = configuracion.GetValue("Asistente:MaxTokens", 1200);
        return new AnthropicChatModel(new HttpClient { Timeout = TimeSpan.FromSeconds(60) }, apiKey, modelo, url, maxTokens);
    }

    if (proveedor == "anthropic")
    {
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Asistente");
        logger.LogWarning("Proveedor 'anthropic' solicitado sin ANTHROPIC_API_KEY; se usará el motor de demo local.");
    }
    return sp.GetRequiredService<DemoChatModel>();
});

builder.Services.AddSingleton<AssistantOrchestrator>();

var app = builder.Build();

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapApiEndpoints();

var indexHtml = Path.Combine(app.Environment.ContentRootPath, "wwwroot", "index.html");
if (File.Exists(indexHtml))
{
    app.MapFallbackToFile("index.html");
}

app.Run();

public partial class Program;
