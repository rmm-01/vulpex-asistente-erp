using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Engine;

/// <summary>
/// Adaptador real para la API de Messages de Anthropic. Solo se usa si Asistente:Proveedor=anthropic
/// y existe ANTHROPIC_API_KEY (o la clave en configuración). Por defecto la app corre con DemoChatModel.
/// </summary>
public sealed class AnthropicChatModel : IChatModel
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly string _modelo;
    private readonly string _url;
    private readonly int _maxTokens;

    public AnthropicChatModel(HttpClient http, string apiKey, string modelo, string url, int maxTokens = 1200)
    {
        _http = http;
        _apiKey = apiKey;
        _modelo = modelo;
        _url = url;
        _maxTokens = maxTokens;
    }

    public async Task<ModelTurn> GenerarAsync(ChatRequest request, CancellationToken ct)
    {
        var payload = new Dictionary<string, object?>
        {
            ["model"] = _modelo,
            ["max_tokens"] = _maxTokens,
            ["system"] = request.SystemPrompt,
            ["messages"] = ConstruirMensajes(request.Messages),
        };

        if (request.Tools.Count > 0)
        {
            payload["tools"] = request.Tools.Select(t => new Dictionary<string, object?>
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["input_schema"] = JsonSerializer.Deserialize<JsonElement>(t.InputSchemaJson),
            }).ToList();
        }

        using var mensaje = new HttpRequestMessage(HttpMethod.Post, _url)
        {
            Content = JsonContent.Create(payload),
        };
        mensaje.Headers.Add("x-api-key", _apiKey);
        mensaje.Headers.Add("anthropic-version", "2023-06-01");

        using var respuesta = await _http.SendAsync(mensaje, ct);
        var cuerpo = await respuesta.Content.ReadAsStringAsync(ct);
        if (!respuesta.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Anthropic respondió {(int)respuesta.StatusCode}: {Recortar(cuerpo, 300)}");
        }

        using var documento = JsonDocument.Parse(cuerpo);
        var raiz = documento.RootElement;
        var texto = new StringBuilder();
        var llamadas = new List<ToolCall>();

        if (raiz.TryGetProperty("content", out var contenido) && contenido.ValueKind == JsonValueKind.Array)
        {
            foreach (var bloque in contenido.EnumerateArray())
            {
                var tipo = bloque.TryGetProperty("type", out var t) ? t.GetString() : null;
                if (tipo == "text" && bloque.TryGetProperty("text", out var value) && value.ValueKind == JsonValueKind.String)
                {
                    texto.Append(value.GetString());
                }
                else if (tipo == "tool_use")
                {
                    var id = bloque.TryGetProperty("id", out var bid) ? bid.GetString() ?? string.Empty : string.Empty;
                    var nombre = bloque.TryGetProperty("name", out var bname) ? bname.GetString() ?? string.Empty : string.Empty;
                    var argumentos = bloque.TryGetProperty("input", out var input) ? input.GetRawText() : "{}";
                    if (!string.IsNullOrWhiteSpace(nombre)) llamadas.Add(new ToolCall(id, nombre, argumentos));
                }
            }
        }

        var stop = raiz.TryGetProperty("stop_reason", out var stopProp) && stopProp.ValueKind == JsonValueKind.String
            ? stopProp.GetString()!
            : "end_turn";
        return new ModelTurn(texto.Length > 0 ? texto.ToString().Trim() : null, llamadas, stop);
    }

    private static List<Dictionary<string, object?>> ConstruirMensajes(IReadOnlyList<ChatMessage> messages)
    {
        var salida = new List<(string Rol, List<object> Bloques)>();

        void AgregarBloque(string rol, object bloque)
        {
            if (salida.Count > 0 && salida[^1].Rol == rol)
            {
                salida[^1].Bloques.Add(bloque);
            }
            else
            {
                salida.Add((rol, [bloque]));
            }
        }

        foreach (var mensaje in messages)
        {
            if (mensaje.Role == "assistant")
            {
                var bloques = new List<object>();
                if (!string.IsNullOrWhiteSpace(mensaje.Text))
                {
                    bloques.Add(new Dictionary<string, object?> { ["type"] = "text", ["text"] = mensaje.Text });
                }
                if (mensaje.ToolCalls is not null)
                {
                    foreach (var llamada in mensaje.ToolCalls)
                    {
                        JsonElement entrada;
                        try
                        {
                            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(llamada.ArgumentsJson) ? "{}" : llamada.ArgumentsJson);
                            entrada = doc.RootElement.Clone();
                        }
                        catch (JsonException)
                        {
                            using var vacio = JsonDocument.Parse("{}");
                            entrada = vacio.RootElement.Clone();
                        }
                        bloques.Add(new Dictionary<string, object?>
                        {
                            ["type"] = "tool_use",
                            ["id"] = llamada.Id,
                            ["name"] = llamada.Name,
                            ["input"] = entrada,
                        });
                    }
                }
                if (bloques.Count == 0) continue;

                if (salida.Count > 0 && salida[^1].Rol == "assistant")
                {
                    salida[^1].Bloques.AddRange(bloques);
                }
                else
                {
                    salida.Add(("assistant", bloques));
                }
            }
            else if (mensaje.Role == "tool")
            {
                AgregarBloque("user", new Dictionary<string, object?>
                {
                    ["type"] = "tool_result",
                    ["tool_use_id"] = mensaje.ToolCallId ?? string.Empty,
                    ["content"] = mensaje.Text,
                });
            }
            else
            {
                AgregarBloque("user", new Dictionary<string, object?> { ["type"] = "text", ["text"] = mensaje.Text });
            }
        }

        return salida
            .Select(m => new Dictionary<string, object?> { ["role"] = m.Rol, ["content"] = m.Bloques })
            .ToList();
    }

    private static string Recortar(string texto, int maximo) =>
        string.IsNullOrEmpty(texto) ? string.Empty : texto.Length <= maximo ? texto : texto[..maximo] + "…";
}
