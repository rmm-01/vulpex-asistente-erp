using System.Net;
using System.Text;
using System.Text.Json;
using VulpexAsistente.Api.Engine;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Tests;

public sealed class AnthropicChatModelTests
{
    private sealed class ManejadorFalso(HttpStatusCode codigo, string cuerpo) : HttpMessageHandler
    {
        public HttpRequestMessage? UltimaPeticion { get; private set; }
        public string? UltimoCuerpo { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            UltimaPeticion = request;
            UltimoCuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(codigo)
            {
                Content = new StringContent(cuerpo, Encoding.UTF8, "application/json"),
            };
        }
    }

    [Fact]
    public async Task ConvierteRespuestaConTextoYToolUse()
    {
        const string cuerpo = """
            {
              "content": [
                { "type": "text", "text": "Voy a consultar." },
                { "type": "tool_use", "id": "toolu_1", "name": "ventas_por_periodo", "input": { "periodo": "Noviembre 2026" } }
              ],
              "stop_reason": "tool_use"
            }
            """;
        var manejador = new ManejadorFalso(HttpStatusCode.OK, cuerpo);
        var modelo = new AnthropicChatModel(new HttpClient(manejador), "clave-demo", "modelo-demo", "https://api.ejemplo/v1/messages");
        var solicitud = new ChatRequest(
            "Sistema",
            [new ChatMessage("user", "¿Cuánto vendimos?")],
            [new ToolDefinition("ventas_por_periodo", "Ventas", """{"type":"object"}""")]);

        var turno = await modelo.GenerarAsync(solicitud, CancellationToken.None);

        Assert.Equal("Voy a consultar.", turno.Text);
        var llamada = Assert.Single(turno.ToolCalls);
        Assert.Equal("ventas_por_periodo", llamada.Name);
        Assert.Equal("toolu_1", llamada.Id);
        Assert.Contains("Noviembre 2026", llamada.ArgumentsJson);

        Assert.Equal("https://api.ejemplo/v1/messages", manejador.UltimaPeticion!.RequestUri!.ToString());
        Assert.Equal("clave-demo", manejador.UltimaPeticion.Headers.GetValues("x-api-key").Single());
        Assert.Equal("2023-06-01", manejador.UltimaPeticion.Headers.GetValues("anthropic-version").Single());
        Assert.Contains("\"tools\"", manejador.UltimoCuerpo);
        Assert.Contains("ventas_por_periodo", manejador.UltimoCuerpo);
    }

    [Fact]
    public async Task ArmaHistorialConToolResultYFusionaRolesConsecutivos()
    {
        var manejador = new ManejadorFalso(HttpStatusCode.OK, """{"content":[{"type":"text","text":"Listo"}],"stop_reason":"end_turn"}""");
        var modelo = new AnthropicChatModel(new HttpClient(manejador), "clave-demo", "modelo-demo", "https://api.ejemplo/v1/messages");
        var mensajes = new List<ChatMessage>
        {
            new("user", "¿Cuánto vendimos?"),
            new("assistant", "", [new ToolCall("toolu_1", "ventas_por_periodo", "{}")]),
            new("tool", """{"total":184250}""", ToolCallId: "toolu_1", ToolName: "ventas_por_periodo"),
        };
        var solicitud = new ChatRequest("Sistema", mensajes, []);

        var turno = await modelo.GenerarAsync(solicitud, CancellationToken.None);

        Assert.Equal("Listo", turno.Text);
        Assert.Empty(turno.ToolCalls);
        using var doc = JsonDocument.Parse(manejador.UltimoCuerpo!);
        var raiz = doc.RootElement;
        Assert.Equal("Sistema", raiz.GetProperty("system").GetString());
        var mensajesJson = raiz.GetProperty("messages");
        Assert.Equal(3, mensajesJson.GetArrayLength());
        var asistente = mensajesJson[1];
        Assert.Equal("assistant", asistente.GetProperty("role").GetString());
        Assert.Equal("tool_use", asistente.GetProperty("content")[0].GetProperty("type").GetString());
        var resultado = mensajesJson[2];
        Assert.Equal("user", resultado.GetProperty("role").GetString());
        Assert.Equal("tool_result", resultado.GetProperty("content")[0].GetProperty("type").GetString());
        Assert.Equal("toolu_1", resultado.GetProperty("content")[0].GetProperty("tool_use_id").GetString());
    }

    [Fact]
    public async Task ErrorHttpSePropagaConDetalleRecortado()
    {
        var manejador = new ManejadorFalso(HttpStatusCode.Unauthorized, """{"error":{"message":"invalid api key"}}""");
        var modelo = new AnthropicChatModel(new HttpClient(manejador), "mala", "modelo-demo", "https://api.ejemplo/v1/messages");
        var solicitud = new ChatRequest("Sistema", [new ChatMessage("user", "hola")], []);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => modelo.GenerarAsync(solicitud, CancellationToken.None));
        Assert.Contains("401", error.Message);
        Assert.Contains("invalid api key", error.Message);
    }
}
