using System.Text.Json;
using VulpexAsistente.Api.Engine;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Endpoints;

public static class ApiEndpoints
{
    private static readonly JsonSerializerOptions JsonOpciones = new(JsonSerializerDefaults.Web);

    public static void MapApiEndpoints(this WebApplication app)
    {
        app.MapGet("/api/salud", (IChatModel modelo, IConfiguration configuracion) => Results.Ok(new
        {
            ok = true,
            nombre = "Vulpex Asistente ERP",
            version = "1.0.0",
            modo = modelo is DemoChatModel ? "demo" : "anthropic",
        }));

        app.MapGet("/api/info", (ToolRegistry herramientas, IChatModel modelo, IConfiguration configuracion, string? rol) =>
        {
            var rolNormalizado = Permisos.Normalizar(rol);
            return Results.Ok(new
            {
                nombre = "Vulpex Asistente ERP",
                version = "1.0.0",
                modo = modelo is DemoChatModel ? "demo" : "anthropic",
                proveedor = modelo is DemoChatModel ? "demo" : "anthropic",
                modelo = modelo is DemoChatModel ? "demo-local" : configuracion["Asistente:Modelo"],
                rol = rolNormalizado,
                roles = Permisos.Roles,
                sugerencias = new[]
                {
                    "¿Cuánto vendimos este mes?",
                    "¿Qué productos tienen stock crítico?",
                    "¿Cuánto nos deben los clientes?",
                    "¿Qué órdenes de compra están pendientes?",
                    "¿Qué requerimientos están pendientes?",
                    "Genera una propuesta para reponer stock",
                    "Genera una propuesta de requerimiento de compra",
                },
                herramientas = herramientas.DefinicionesPara(rolNormalizado).Select(h => new { nombre = h.Name, descripcion = h.Description }),
            });
        });

        app.MapPost("/api/chat", async (HttpContext contexto, ChatRequestDto? peticion, AssistantOrchestrator orquestador) =>
        {
            var mensaje = peticion?.Mensaje?.Trim();
            if (string.IsNullOrWhiteSpace(mensaje) || mensaje.Length > 2000)
            {
                contexto.Response.StatusCode = StatusCodes.Status400BadRequest;
                await contexto.Response.WriteAsJsonAsync(new { error = "mensaje-requerido" });
                return;
            }

            contexto.Response.StatusCode = StatusCodes.Status200OK;
            contexto.Response.ContentType = "text/event-stream; charset=utf-8";
            contexto.Response.Headers.CacheControl = "no-cache";
            contexto.Response.Headers["X-Accel-Buffering"] = "no";
            var ct = contexto.RequestAborted;

            async Task EmitirAsync(AssistantEvent evento)
            {
                if (ct.IsCancellationRequested) return;
                var datos = JsonSerializer.Serialize(evento.Datos, JsonOpciones);
                await contexto.Response.WriteAsync($"event: {evento.Tipo}\ndata: {datos}\n\n", ct);
                await contexto.Response.Body.FlushAsync(ct);
            }

            try
            {
                await orquestador.EjecutarAsync(mensaje, peticion?.ConversacionId, EmitirAsync, ct, peticion?.Rol);
            }
            catch (OperationCanceledException)
            {
                // El cliente cerró la conexión.
            }
            catch (Exception)
            {
                // El orquestador ya emitió el evento "error"; la respuesta SSE se cierra igualmente.
            }
        });

        app.MapGet("/api/propuestas", (ProposalStore propuestas) => Results.Ok(new
        {
            propuestas = propuestas.Listar(),
        }));

        app.MapPost("/api/propuestas/{id}/decidir", (string id, DecisionDto? peticion, ProposalStore propuestas) =>
        {
            var (resultado, propuesta) = propuestas.Decidir(id, peticion?.Decision);
            return resultado switch
            {
                DecisionResultado.Ok => Results.Ok(new { ok = true, propuesta }),
                DecisionResultado.NoEncontrada => Results.NotFound(new { error = "propuesta-no-encontrada" }),
                DecisionResultado.YaDecidida => Results.Conflict(new { error = "propuesta-ya-decidida", propuesta }),
                _ => Results.BadRequest(new { error = "decision-invalida" }),
            };
        });
    }
}
