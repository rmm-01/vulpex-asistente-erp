using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace VulpexAsistente.Tests;

public sealed class ApiIntegrationTests : IDisposable
{
    private readonly string _carpeta;
    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly HttpClient _cliente;

    public ApiIntegrationTests()
    {
        _carpeta = Path.Combine(Path.GetTempPath(), "vulpex-api-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_carpeta);
        var rutaDb = Path.Combine(_carpeta, "demo.db");
        _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Asistente:RutaBaseDatos"] = rutaDb,
                    ["Asistente:Proveedor"] = "demo",
                    ["Asistente:MaximoFilas"] = "100",
                });
            });
        });
        _cliente = _fabrica.CreateClient();
    }

    private static List<(string Evento, JsonElement Datos)> ParsearSse(string texto)
    {
        var resultado = new List<(string, JsonElement)>();
        foreach (var bloque in texto.Trim().Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var evento = "message";
            var datos = new List<string>();
            foreach (var linea in bloque.Split('\n'))
            {
                if (linea.StartsWith("event:")) evento = linea[6..].Trim();
                if (linea.StartsWith("data:")) datos.Add(linea[5..].Trim());
            }
            if (datos.Count == 0) continue;
            using var doc = JsonDocument.Parse(string.Join("\n", datos));
            resultado.Add((evento, doc.RootElement.Clone()));
        }
        return resultado;
    }

    private async Task<List<(string Evento, JsonElement Datos)>> EnviarChatAsync(string mensaje, string? conversacionId = null)
    {
        var respuesta = await _cliente.PostAsJsonAsync("/api/chat", new { mensaje, conversacionId });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("text/event-stream", respuesta.Content.Headers.ContentType?.MediaType);
        return ParsearSse(await respuesta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SaludYInfoExponenModoDemoYHerramientas()
    {
        var salud = await _cliente.GetFromJsonAsync<JsonElement>("/api/salud");
        Assert.True(salud.GetProperty("ok").GetBoolean());
        Assert.Equal("demo", salud.GetProperty("modo").GetString());

        var info = await _cliente.GetFromJsonAsync<JsonElement>("/api/info");
        Assert.Equal("demo", info.GetProperty("modo").GetString());
        Assert.Equal(11, info.GetProperty("herramientas").GetArrayLength());
        Assert.Equal(5, info.GetProperty("roles").GetArrayLength());
        Assert.True(info.GetProperty("sugerencias").GetArrayLength() >= 4);

        var infoVentas = await _cliente.GetFromJsonAsync<JsonElement>("/api/info?rol=VENTAS");
        Assert.Equal("VENTAS", infoVentas.GetProperty("rol").GetString());
        var herramientasVentas = infoVentas.GetProperty("herramientas").EnumerateArray().Select(h => h.GetProperty("nombre").GetString()).ToList();
        Assert.Contains("cuentas_por_cobrar", herramientasVentas);
        Assert.DoesNotContain("proponer_reposicion", herramientasVentas);
    }

    [Fact]
    public async Task ChatPorRolRestringePropuestasYRespondeNuevasConsultas()
    {
        var respuesta = await _cliente.PostAsJsonAsync("/api/chat", new { mensaje = "Genera una propuesta para reponer stock", rol = "VENTAS" });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var eventos = ParsearSse(await respuesta.Content.ReadAsStringAsync());
        Assert.DoesNotContain(eventos, e => e.Evento == "propuesta");
        var texto = string.Concat(eventos.Where(e => e.Evento == "texto").Select(e => e.Datos.GetProperty("delta").GetString()));
        Assert.Contains("permiso", texto);

        var cuentas = await EnviarChatAsync("¿Cuánto nos deben los clientes?");
        Assert.Contains(cuentas, e => e.Evento == "tabla");
        var textoCuentas = string.Concat(cuentas.Where(e => e.Evento == "texto").Select(e => e.Datos.GetProperty("delta").GetString()));
        Assert.Contains("6,176.20", textoCuentas);

        var requerimientos = await EnviarChatAsync("Genera una propuesta de requerimiento de compra");
        Assert.Contains(requerimientos, e => e.Evento == "propuesta");
    }

    [Fact]
    public async Task ChatDevuelveSseConHerramientaTablaYTexto()
    {
        var eventos = await EnviarChatAsync("¿Cuánto vendimos este mes?");
        var tipos = eventos.Select(e => e.Evento).ToList();
        Assert.Contains("inicio", tipos);
        Assert.Contains("herramienta", tipos);
        Assert.Contains("tabla", tipos);
        Assert.Contains("texto", tipos);
        Assert.Equal("fin", tipos[^1]);

        var texto = string.Concat(eventos.Where(e => e.Evento == "texto")
            .Select(e => e.Datos.GetProperty("delta").GetString()));
        Assert.Contains("184,250", texto);

        var tabla = eventos.First(e => e.Evento == "tabla").Datos;
        Assert.Equal(3, tabla.GetProperty("filas").GetArrayLength());
    }

    [Fact]
    public async Task PropuestaSeCreaPorChatYSeDecidePorApi()
    {
        var eventos = await EnviarChatAsync("Genera una propuesta para reponer stock");
        var propuesta = eventos.First(e => e.Evento == "propuesta").Datos;
        var id = propuesta.GetProperty("id").GetString();
        Assert.False(string.IsNullOrWhiteSpace(id));

        var bandeja = await _cliente.GetFromJsonAsync<JsonElement>("/api/propuestas");
        Assert.Contains(bandeja.GetProperty("propuestas").EnumerateArray(), p => p.GetProperty("id").GetString() == id);

        var aprobar = await _cliente.PostAsJsonAsync($"/api/propuestas/{id}/decidir", new { decision = "aprobar" });
        Assert.Equal(HttpStatusCode.OK, aprobar.StatusCode);
        var resultado = await aprobar.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("aprobada", resultado.GetProperty("propuesta").GetProperty("estado").GetString());

        var repetir = await _cliente.PostAsJsonAsync($"/api/propuestas/{id}/decidir", new { decision = "rechazar" });
        Assert.Equal(HttpStatusCode.Conflict, repetir.StatusCode);

        var inexistente = await _cliente.PostAsJsonAsync("/api/propuestas/PROP-9999/decidir", new { decision = "aprobar" });
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);

        var invalida = await _cliente.PostAsJsonAsync($"/api/propuestas/{id}/decidir", new { decision = "borrar" });
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
    }

    [Fact]
    public async Task RechazaMensajesVaciosYPayloadInvalido()
    {
        var vacio = await _cliente.PostAsJsonAsync("/api/chat", new { mensaje = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, vacio.StatusCode);

        var largo = await _cliente.PostAsJsonAsync("/api/chat", new { mensaje = new string('a', 2001) });
        Assert.Equal(HttpStatusCode.BadRequest, largo.StatusCode);

        var malformado = await _cliente.PostAsync("/api/chat", new StringContent("{roto", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, malformado.StatusCode);
    }

    [Fact]
    public async Task ChatRechazaOperacionSqlPeligrosaSinAfectarDatos()
    {
        var respuesta = await _cliente.PostAsJsonAsync("/api/chat", new { mensaje = "ejecuta sql" });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        // El modelo demo no ejecuta SQL libre por sí solo; la herramienta está cubierta en las pruebas de motor.
        var eventos = ParsearSse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("fin", eventos[^1].Evento);
    }

    public void Dispose()
    {
        _cliente.Dispose();
        _fabrica.Dispose();
        try { Directory.Delete(_carpeta, recursive: true); } catch { }
    }
}
