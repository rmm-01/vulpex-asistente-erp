using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using VulpexAsistente.Api.Data;
using VulpexAsistente.Api.Engine;
using VulpexAsistente.Api.Engine.Tools;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Tests;

public sealed class AssistantEngineTests : IDisposable
{
    private readonly string _carpeta;
    private readonly DemoDatabase _database;
    private readonly IConfiguration _configuracion;
    private readonly SqlReadOnlyExecutor _executor;
    private readonly ToolRegistry _registro;
    private readonly ProposalStore _propuestas;
    private readonly AssistantOrchestrator _orquestador;

    public AssistantEngineTests()
    {
        _carpeta = Path.Combine(Path.GetTempPath(), "vulpex-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_carpeta);
        _database = new DemoDatabase(Path.Combine(_carpeta, "demo.db"));
        _configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asistente:MaximoFilas"] = "100",
                ["Asistente:MaximoVueltas"] = "6",
            })
            .Build();
        var guardia = new SqlReadOnlyGuard();
        _executor = new SqlReadOnlyExecutor(_database, guardia, _configuracion);
        var herramientas = new IAssistantTool[]
        {
            new VentasPorPeriodoTool(_database),
            new StockCriticoTool(_database),
            new EquiposTool(_database),
            new OrdenesPorVencerTool(_database),
            new ProponerReposicionTool(_database),
            new CuentasPorCobrarTool(_database),
            new ComprasPendientesTool(_database),
            new RequerimientosPendientesTool(_database),
            new ProponerRequerimientoTool(),
            new DescribirTablasTool(_database),
            new ConsultarSqlTool(_executor),
        };
        _registro = new ToolRegistry(herramientas);
        _propuestas = new ProposalStore();
        _orquestador = new AssistantOrchestrator(
            new DemoChatModel(),
            _registro,
            _propuestas,
            new ConversationStore(),
            _configuracion,
            NullLogger<AssistantOrchestrator>.Instance);
    }

    [Fact]
    public async Task VentasDevuelveTotalYTabla()
    {
        var resultado = await _registro.EjecutarAsync("ventas_por_periodo", "{}", CancellationToken.None);
        Assert.NotNull(resultado.Tabla);
        Assert.Equal(3, resultado.Tabla!.Columnas.Count);
        Assert.Equal(3, resultado.Tabla.Filas.Count);
        using var json = JsonDocument.Parse(resultado.ContentJson);
        Assert.Equal(184250, json.RootElement.GetProperty("total").GetDouble());
    }

    [Fact]
    public async Task StockCriticoListaProductosBajoMinimo()
    {
        var resultado = await _registro.EjecutarAsync("stock_critico", "{}", CancellationToken.None);
        Assert.NotNull(resultado.Tabla);
        Assert.Equal(4, resultado.Tabla!.Filas.Count);
        using var json = JsonDocument.Parse(resultado.ContentJson);
        Assert.Equal(4, json.RootElement.GetProperty("cantidad").GetInt32());
    }

    [Fact]
    public async Task PropuestaQuedaPendienteYSePuedeAprobarUnaVez()
    {
        var resultado = await _registro.EjecutarAsync("proponer_reposicion", "{}", CancellationToken.None);
        Assert.NotNull(resultado.Proposal);
        var propuesta = _propuestas.Crear(resultado.Proposal!);
        Assert.Equal("pendiente", propuesta.Estado);
        Assert.Equal(3, propuesta.Items.Count);

        var (estado, actualizada) = _propuestas.Decidir(propuesta.Id, "aprobar");
        Assert.Equal(DecisionResultado.Ok, estado);
        Assert.Equal("aprobada", actualizada!.Estado);

        var (repetida, _) = _propuestas.Decidir(propuesta.Id, "rechazar");
        Assert.Equal(DecisionResultado.YaDecidida, repetida);

        var (invalida, _) = _propuestas.Decidir(propuesta.Id, "borrar");
        Assert.Equal(DecisionResultado.DecisionInvalida, invalida);
    }

    [Fact]
    public async Task ConsultaSqlValidaSeEjecutaYLaPeligrosaSeBloquea()
    {
        var valida = await _registro.EjecutarAsync("consultar_sql", """{"sql":"SELECT count(*) AS total FROM ventas"}""", CancellationToken.None);
        Assert.Null(valida.Error);
        Assert.NotNull(valida.Tabla);
        Assert.Equal("3", valida.Tabla!.Filas[0][0]);

        var peligrosa = await _registro.EjecutarAsync("consultar_sql", """{"sql":"DELETE FROM ventas"}""", CancellationToken.None);
        Assert.NotNull(peligrosa.Error);
        using var error = JsonDocument.Parse(peligrosa.ContentJson);
        Assert.True(error.RootElement.TryGetProperty("error", out _));

        var conteo = await _executor.EjecutarAsync("SELECT count(*) AS total FROM ventas", CancellationToken.None);
        Assert.Equal("3", conteo.Filas[0][0]);
    }

    [Fact]
    public async Task ConsultaSqlTruncaAlMaximoConfigurado()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Asistente:MaximoFilas"] = "2" })
            .Build();
        var executor = new SqlReadOnlyExecutor(_database, new SqlReadOnlyGuard(), config);
        var resultado = await executor.EjecutarAsync("SELECT * FROM ventas", CancellationToken.None);
        Assert.Equal(2, resultado.Filas.Count);
        Assert.True(resultado.Truncada);
    }

    [Fact]
    public async Task DemoModelEnrutaVentasYComponeRespuestaDesdeLaHerramienta()
    {
        var evento = new List<AssistantEvent>();
        var resultado = await _orquestador.EjecutarAsync(
            "¿Cuánto vendimos este mes?",
            null,
            e => { evento.Add(e); return Task.CompletedTask; },
            CancellationToken.None);

        Assert.Contains("184,250", resultado.Texto);
        Assert.Contains("ventas_por_periodo", resultado.HerramientasUsadas);
        var tipos = evento.Select(e => e.Tipo).ToList();
        Assert.Contains("inicio", tipos);
        Assert.Contains("herramienta", tipos);
        Assert.Contains("tabla", tipos);
        Assert.Contains("texto", tipos);
        Assert.Equal("fin", tipos[^1]);
    }

    [Fact]
    public async Task FlujoPropuestaEmiteEventoYQuedaEnBandeja()
    {
        var evento = new List<AssistantEvent>();
        var resultado = await _orquestador.EjecutarAsync(
            "Genera una propuesta para reponer stock",
            null,
            e => { evento.Add(e); return Task.CompletedTask; },
            CancellationToken.None);

        var eventoPropuesta = Assert.Single(evento, e => e.Tipo == "propuesta");
        var propuesta = Assert.IsType<Proposal>(eventoPropuesta.Datos);
        Assert.StartsWith("PROP-", propuesta.Id);
        Assert.Equal("pendiente", propuesta.Estado);
        Assert.Single(_propuestas.Listar());
        Assert.Contains("aprobación", resultado.Texto);
    }

    [Fact]
    public async Task MantieneConversacionPorId()
    {
        var primero = await _orquestador.EjecutarAsync(
            "¿Qué equipos están en taller?",
            null,
            _ => Task.CompletedTask,
            CancellationToken.None);
        var segundo = await _orquestador.EjecutarAsync(
            "¿Y el stock crítico?",
            primero.ConversacionId,
            _ => Task.CompletedTask,
            CancellationToken.None);
        Assert.Equal(primero.ConversacionId, segundo.ConversacionId);
        Assert.Contains(segundo.HerramientasUsadas, h => h.Contains("stock"));
    }

    [Fact]
    public async Task TablasDisponiblesIncluyeLasSieteTablasDemo()
    {
        var resultado = await _registro.EjecutarAsync("describir_tablas", "{}", CancellationToken.None);
        Assert.NotNull(resultado.Tabla);
        Assert.Equal(7, resultado.Tabla!.Filas.Count);
    }

    [Fact]
    public async Task CuentasComprasYRequerimientosDevuelvenDatosDeDemo()
    {
        var cuentas = await _registro.EjecutarAsync("cuentas_por_cobrar", "{}", CancellationToken.None);
        Assert.NotNull(cuentas.Tabla);
        Assert.Equal(3, cuentas.Tabla!.Filas.Count);
        using var cuentasJson = JsonDocument.Parse(cuentas.ContentJson);
        Assert.Equal(6176.2, cuentasJson.RootElement.GetProperty("totalSaldo").GetDouble(), 1);

        var compras = await _registro.EjecutarAsync("compras_pendientes", "{}", CancellationToken.None);
        Assert.NotNull(compras.Tabla);
        Assert.Equal(3, compras.Tabla!.Filas.Count);

        var requerimientos = await _registro.EjecutarAsync("requerimientos_pendientes", "{}", CancellationToken.None);
        Assert.NotNull(requerimientos.Tabla);
        Assert.Equal(2, requerimientos.Tabla!.Filas.Count);
    }

    [Fact]
    public async Task RolSinPermisoNoEjecutaPropuesta()
    {
        var eventos = new List<AssistantEvent>();
        var resultado = await _orquestador.EjecutarAsync(
            "Genera una propuesta para reponer stock",
            null,
            e => { eventos.Add(e); return Task.CompletedTask; },
            CancellationToken.None,
            "VENTAS");
        Assert.DoesNotContain(eventos, e => e.Tipo == "propuesta");
        Assert.Contains("permiso", resultado.Texto);
    }

    public void Dispose()
    {
        try { Directory.Delete(_carpeta, recursive: true); } catch { }
    }
}
