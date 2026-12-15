using System.Text.Json;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Engine;

public sealed class AssistantOrchestrator
{
    private const string PromptSistema = """
        Eres Vulpex, un asistente de gestión para un ERP de demostración. Responde en español, con claridad y brevedad.
        Usa las herramientas para consultar los datos antes de afirmar cifras y nunca inventes resultados.
        Las escrituras (por ejemplo una reposición de stock) solo se crean como propuesta pendiente de aprobación; nunca las ejecutes por tu cuenta.
        Si necesitas SQL libre usa consultar_sql, que solo permite SELECT/WITH de solo lectura sobre la base de demostración.
        """;

    private readonly IChatModel _modelo;
    private readonly ToolRegistry _herramientas;
    private readonly ProposalStore _propuestas;
    private readonly ConversationStore _conversaciones;
    private readonly int _maximoVueltas;
    private readonly ILogger<AssistantOrchestrator> _logger;

    public AssistantOrchestrator(
        IChatModel modelo,
        ToolRegistry herramientas,
        ProposalStore propuestas,
        ConversationStore conversaciones,
        IConfiguration configuration,
        ILogger<AssistantOrchestrator> logger)
    {
        _modelo = modelo;
        _herramientas = herramientas;
        _propuestas = propuestas;
        _conversaciones = conversaciones;
        _maximoVueltas = Math.Clamp(configuration.GetValue("Asistente:MaximoVueltas", 6), 1, 12);
        _logger = logger;
    }

    public async Task<AssistantRunResult> EjecutarAsync(
        string pregunta,
        string? conversacionId,
        Func<AssistantEvent, Task> emitir,
        CancellationToken ct,
        string? rol = null)
    {
        var conversacion = _conversaciones.ObtenerOCrear(conversacionId);
        var definiciones = _herramientas.DefinicionesPara(rol);
        await emitir(new AssistantEvent("inicio", new { conversacionId = conversacion.Id }));

        var historial = new List<ChatMessage>();
        historial.AddRange(conversacion.Mensajes);
        conversacion.Agregar(new ChatMessage("user", pregunta));
        historial.Add(new ChatMessage("user", pregunta));

        var respuesta = string.Empty;
        var usadas = new List<string>();
        var termino = false;

        try
        {
            for (var vuelta = 0; vuelta < _maximoVueltas; vuelta++)
            {
                var solicitud = new ChatRequest(PromptSistema, historial.ToList(), definiciones);
                var turno = await _modelo.GenerarAsync(solicitud, ct);

                if (!string.IsNullOrWhiteSpace(turno.Text))
                {
                    respuesta += turno.Text;
                    await emitir(new AssistantEvent("texto", new { delta = turno.Text }));
                }

                var mensajeAsistente = new ChatMessage("assistant", turno.Text ?? string.Empty, turno.ToolCalls);
                historial.Add(mensajeAsistente);
                conversacion.Agregar(mensajeAsistente);

                if (turno.ToolCalls.Count == 0)
                {
                    termino = true;
                    break;
                }

                foreach (var llamada in turno.ToolCalls)
                {
                    usadas.Add(llamada.Name);
                    await emitir(new AssistantEvent("herramienta", new { nombre = llamada.Name, estado = "ejecutando" }));

                    ToolExecutionResult resultado;
                    try
                    {
                        if (!_herramientas.Permitida(rol, llamada.Name))
                        {
                            throw new UnauthorizedAccessException($"El rol {Permisos.Normalizar(rol)} no tiene permiso para usar {llamada.Name}.");
                        }
                        resultado = await _herramientas.EjecutarAsync(llamada.Name, llamada.ArgumentsJson, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogWarning(ex, "Herramienta {Herramienta} falló", llamada.Name);
                        resultado = new ToolExecutionResult(
                            JsonSerializer.Serialize(new { error = ex.Message }),
                            Error: ex.Message);
                    }

                    if (resultado.Error is not null)
                    {
                        await emitir(new AssistantEvent("herramienta", new { nombre = llamada.Name, estado = "error", mensaje = resultado.Error }));
                    }
                    else
                    {
                        await emitir(new AssistantEvent("herramienta", new { nombre = llamada.Name, estado = "ok" }));
                    }

                    if (resultado.Tabla is not null)
                    {
                        await emitir(new AssistantEvent("tabla", resultado.Tabla));
                    }

                    if (resultado.Proposal is not null)
                    {
                        var propuesta = _propuestas.Crear(resultado.Proposal);
                        await emitir(new AssistantEvent("propuesta", propuesta));
                    }

                    var mensajeHerramienta = new ChatMessage(
                        "tool",
                        resultado.ContentJson,
                        ToolCallId: llamada.Id,
                        ToolName: llamada.Name);
                    historial.Add(mensajeHerramienta);
                    conversacion.Agregar(mensajeHerramienta);
                }
            }

            if (!termino)
            {
                const string limite = "Alcancé el límite de pasos para esta consulta. Intenta pedir algo más específico.";
                respuesta += limite;
                await emitir(new AssistantEvent("texto", new { delta = limite }));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error al generar la respuesta");
            await emitir(new AssistantEvent("error", new { mensaje = "No se pudo completar la respuesta del asistente." }));
            throw;
        }

        await emitir(new AssistantEvent("fin", new
        {
            conversacionId = conversacion.Id,
            texto = respuesta,
            herramientas = usadas,
        }));

        return new AssistantRunResult(conversacion.Id, respuesta, usadas);
    }
}
