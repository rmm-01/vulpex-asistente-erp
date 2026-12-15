using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using VulpexAsistente.Api.Data;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Engine.Tools;

public sealed class VentasPorPeriodoTool : IAssistantTool
{
    private readonly DemoDatabase _database;

    public VentasPorPeriodoTool(DemoDatabase database) => _database = database;

    public string Name => "ventas_por_periodo";

    public string Description => "Consulta las ventas agrupadas por línea y zona para un periodo. Si no se indica periodo, devuelve el periodo cargado.";

    public string InputSchemaJson => """
        {
          "type": "object",
          "properties": {
            "periodo": { "type": "string", "description": "Periodo a consultar, por ejemplo 'Noviembre 2026'." }
          },
          "additionalProperties": false
        }
        """;

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct)
    {
        var periodo = JsonUtils.Texto(argumentos, "periodo");
        await using var conexion = await _database.AbrirLecturaAsync(ct);
        await using var comando = conexion.CreateCommand();
        if (string.IsNullOrWhiteSpace(periodo))
        {
            comando.CommandText = "SELECT periodo, linea, zona, moneda, ingreso FROM ventas ORDER BY ingreso DESC";
        }
        else
        {
            comando.CommandText = "SELECT periodo, linea, zona, moneda, ingreso FROM ventas WHERE periodo = @periodo ORDER BY ingreso DESC";
            comando.Parameters.AddWithValue("@periodo", periodo.Trim());
        }

        var filas = new List<(string Periodo, string Linea, string Zona, string Moneda, double Ingreso)>();
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                filas.Add((
                    lector.GetString(0),
                    lector.GetString(1),
                    lector.GetString(2),
                    lector.GetString(3),
                    lector.GetDouble(4)));
            }
        }

        var periodoDetectado = filas.Count > 0 ? filas[0].Periodo : periodo ?? "sin datos";
        var moneda = filas.Count > 0 ? filas[0].Moneda : "USD";
        var total = filas.Sum(f => f.Ingreso);
        var tabla = new ToolTable(
            $"Ventas por línea · {periodoDetectado}",
            ["Línea", "Zona", $"Ingresos ({moneda})"],
            filas.Select(f => (IReadOnlyList<string>)[f.Linea, f.Zona, f.Ingreso.ToString("N0", CultureInfo.InvariantCulture)]).ToList());

        var contenido = JsonUtils.Serializar(new
        {
            periodo = periodoDetectado,
            moneda,
            total,
            cantidad = filas.Count,
        });
        return new ToolExecutionResult(contenido, tabla);
    }
}

public sealed class StockCriticoTool : IAssistantTool
{
    private readonly DemoDatabase _database;

    public StockCriticoTool(DemoDatabase database) => _database = database;

    public string Name => "stock_critico";

    public string Description => "Lista los productos cuyo stock actual está por debajo del mínimo configurado.";

    public string InputSchemaJson => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct)
    {
        var productos = await ConsultarAsync(_database, ct);
        var tabla = new ToolTable(
            "Productos con stock bajo el mínimo",
            ["Producto", "Almacén", "Stock", "Mínimo"],
            productos.Select(p => (IReadOnlyList<string>)[p.Producto, p.Almacen, p.Stock.ToString(CultureInfo.InvariantCulture), p.Minimo.ToString(CultureInfo.InvariantCulture)]).ToList());

        var contenido = JsonUtils.Serializar(new
        {
            cantidad = productos.Count,
            productos = productos.Select(p => new { p.Producto, p.Almacen, p.Stock, p.Minimo }),
        });
        return new ToolExecutionResult(contenido, tabla);
    }

    internal sealed record ProductoCritico(string Producto, string Almacen, int Stock, int Minimo);

    internal static async Task<List<ProductoCritico>> ConsultarAsync(DemoDatabase database, CancellationToken ct)
    {
        var lista = new List<ProductoCritico>();
        await using var conexion = await database.AbrirLecturaAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT producto, almacen, stock, minimo FROM inventario WHERE stock < minimo ORDER BY (minimo - stock) DESC";
        await using var lector = await comando.ExecuteReaderAsync(ct);
        while (await lector.ReadAsync(ct))
        {
            lista.Add(new ProductoCritico(lector.GetString(0), lector.GetString(1), lector.GetInt32(2), lector.GetInt32(3)));
        }
        return lista;
    }
}

public sealed class EquiposTool : IAssistantTool
{
    private readonly DemoDatabase _database;

    public EquiposTool(DemoDatabase database) => _database = database;

    public string Name => "equipos_taller";

    public string Description => "Lista equipos y su estado; por defecto solo los que están en taller. Usa soloTaller=false para ver toda la flota.";

    public string InputSchemaJson => """
        {
          "type": "object",
          "properties": {
            "soloTaller": { "type": "boolean", "description": "true para ver solo equipos en taller; false para toda la flota." }
          },
          "additionalProperties": false
        }
        """;

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct)
    {
        var soloTaller = JsonUtils.Booleano(argumentos, "soloTaller", true);
        var todos = new List<(string Equipo, string Estado, int Dias, string Responsable)>();
        await using var conexion = await _database.AbrirLecturaAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT equipo, estado, dias_en_taller, responsable FROM equipos ORDER BY dias_en_taller DESC, equipo";
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                todos.Add((lector.GetString(0), lector.GetString(1), lector.GetInt32(2), lector.GetString(3)));
            }
        }

        var visibles = soloTaller ? todos.Where(e => e.Estado == "En taller").ToList() : todos;
        var tabla = new ToolTable(
            soloTaller ? "Equipos en taller" : "Estado de equipos",
            ["Equipo", "Estado", "Días en taller", "Responsable"],
            visibles.Select(e => (IReadOnlyList<string>)[e.Equipo, e.Estado, e.Dias.ToString(CultureInfo.InvariantCulture), e.Responsable]).ToList());

        var contenido = JsonUtils.Serializar(new
        {
            soloTaller,
            cantidad = visibles.Count,
            enTaller = todos.Count(e => e.Estado == "En taller"),
            operativos = todos.Count(e => e.Estado == "Operativo"),
            equipos = visibles.Select(e => new { e.Equipo, e.Estado, diasEnTaller = e.Dias, e.Responsable }),
        });
        return new ToolExecutionResult(contenido, tabla);
    }
}

public sealed class OrdenesPorVencerTool : IAssistantTool
{
    private readonly DemoDatabase _database;

    public OrdenesPorVencerTool(DemoDatabase database) => _database = database;

    public string Name => "ordenes_por_vencer";

    public string Description => "Lista órdenes de compra pendientes que vencen dentro de los próximos 7 días.";

    public string InputSchemaJson => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct)
    {
        var ordenes = new List<(string Numero, string Proveedor, double Monto, string Fecha)>();
        await using var conexion = await _database.AbrirLecturaAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = """
            SELECT numero, proveedor, monto, fecha_vencimiento
            FROM ordenes_compra
            WHERE estado = 'pendiente' AND date(fecha_vencimiento) <= date('now', '+7 days')
            ORDER BY fecha_vencimiento
            """;
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                ordenes.Add((lector.GetString(0), lector.GetString(1), lector.GetDouble(2), lector.GetString(3)));
            }
        }

        var tabla = new ToolTable(
            "Órdenes de compra por vencer",
            ["Número", "Proveedor", "Monto (USD)", "Vence"],
            ordenes.Select(o => (IReadOnlyList<string>)[o.Numero, o.Proveedor, o.Monto.ToString("N0", CultureInfo.InvariantCulture), o.Fecha]).ToList());

        var contenido = JsonUtils.Serializar(new
        {
            cantidad = ordenes.Count,
            ordenes = ordenes.Select(o => new { o.Numero, o.Proveedor, o.Monto, fechaVencimiento = o.Fecha }),
        });
        return new ToolExecutionResult(contenido, tabla);
    }
}

public sealed class ProponerReposicionTool : IAssistantTool
{
    private readonly DemoDatabase _database;

    public ProponerReposicionTool(DemoDatabase database) => _database = database;

    public string Name => "proponer_reposicion";

    public string Description => "Crea una propuesta pendiente de aprobación para reponer los productos con stock crítico. No ejecuta compras.";

    public string InputSchemaJson => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct)
    {
        var criticos = await StockCriticoTool.ConsultarAsync(_database, ct);
        var items = criticos.Take(3)
            .Select(p => new ProposalItem(
                p.Producto,
                Math.Max(p.Minimo - p.Stock, p.Minimo),
                $"Stock {p.Stock} / mínimo {p.Minimo}"))
            .ToList();

        var titulo = "Reposición de stock crítico";
        var detalle = "Borrador generado a partir de las alertas de almacén del periodo actual.";
        if (items.Count == 0)
        {
            return new ToolExecutionResult(JsonUtils.Serializar(new { titulo, cantidadItems = 0, totalCriticos = 0 }));
        }

        var contenido = JsonUtils.Serializar(new
        {
            titulo,
            cantidadItems = items.Count,
            totalCriticos = criticos.Count,
            productos = items.Select(i => i.Descripcion),
        });
        return new ToolExecutionResult(contenido, Proposal: new ProposalDraft(titulo, detalle, items));
    }
}
