using System.Globalization;
using System.Text.Json;
using VulpexAsistente.Api.Data;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Engine.Tools;

public sealed class CuentasPorCobrarTool : IAssistantTool
{
    private readonly DemoDatabase _database;

    public CuentasPorCobrarTool(DemoDatabase database) => _database = database;

    public string Name => "cuentas_por_cobrar";

    public string Description => "Lista las cuentas por cobrar emitidas con su saldo pendiente por cliente y documento.";

    public string InputSchemaJson => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct)
    {
        var filas = new List<(string Cliente, string Documento, string Fecha, double Total, double Pagado, double Saldo, string Estado)>();
        await using var conexion = await _database.AbrirLecturaAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT cliente, documento, fecha, total, pagado, saldo, estado FROM cuentas_cobrar WHERE saldo > 0 ORDER BY fecha DESC";
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                filas.Add((lector.GetString(0), lector.GetString(1), lector.GetString(2), lector.GetDouble(3), lector.GetDouble(4), lector.GetDouble(5), lector.GetString(6)));
            }
        }

        var totalSaldo = filas.Sum(f => f.Saldo);
        var tabla = new ToolTable(
            "Cuentas por cobrar con saldo pendiente",
            ["Cliente", "Documento", "Fecha", "Total (USD)", "Pagado (USD)", "Saldo (USD)", "Estado"],
            filas.Select(f => (IReadOnlyList<string>)[
                f.Cliente, f.Documento, f.Fecha,
                f.Total.ToString("N2", CultureInfo.InvariantCulture),
                f.Pagado.ToString("N2", CultureInfo.InvariantCulture),
                f.Saldo.ToString("N2", CultureInfo.InvariantCulture),
                f.Estado,
            ]).ToList());

        var contenido = JsonUtils.Serializar(new
        {
            cantidad = filas.Count,
            totalSaldo,
            clientes = filas.Select(f => new { f.Cliente, f.Documento, f.Saldo }),
        });
        return new ToolExecutionResult(contenido, tabla);
    }
}

public sealed class ComprasPendientesTool : IAssistantTool
{
    private readonly DemoDatabase _database;

    public ComprasPendientesTool(DemoDatabase database) => _database = database;

    public string Name => "compras_pendientes";

    public string Description => "Lista todas las órdenes de compra en estado pendiente con su proveedor, monto y fecha de vencimiento.";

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
        comando.CommandText = "SELECT numero, proveedor, monto, fecha_vencimiento FROM ordenes_compra WHERE estado = 'pendiente' ORDER BY fecha_vencimiento";
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                ordenes.Add((lector.GetString(0), lector.GetString(1), lector.GetDouble(2), lector.GetString(3)));
            }
        }

        var total = ordenes.Sum(o => o.Monto);
        var tabla = new ToolTable(
            "Órdenes de compra pendientes",
            ["Número", "Proveedor", "Monto (USD)", "Vence"],
            ordenes.Select(o => (IReadOnlyList<string>)[o.Numero, o.Proveedor, o.Monto.ToString("N0", CultureInfo.InvariantCulture), o.Fecha]).ToList());
        var contenido = JsonUtils.Serializar(new
        {
            cantidad = ordenes.Count,
            totalMonto = total,
            ordenes = ordenes.Select(o => new { o.Numero, o.Proveedor, o.Monto, fechaVencimiento = o.Fecha }),
        });
        return new ToolExecutionResult(contenido, tabla);
    }
}

public sealed class RequerimientosPendientesTool : IAssistantTool
{
    private readonly DemoDatabase _database;

    public RequerimientosPendientesTool(DemoDatabase database) => _database = database;

    public string Name => "requerimientos_pendientes";

    public string Description => "Lista los requerimientos de compra pendientes de aprobación con su área, monto y solicitante.";

    public string InputSchemaJson => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct)
    {
        var filas = new List<(string Numero, string Descripcion, string Area, double Monto, string Solicitante, string Fecha)>();
        await using var conexion = await _database.AbrirLecturaAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT numero, descripcion, area, monto, solicitante, fecha FROM requerimientos WHERE estado = 'pendiente' ORDER BY fecha";
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                filas.Add((lector.GetString(0), lector.GetString(1), lector.GetString(2), lector.GetDouble(3), lector.GetString(4), lector.GetString(5)));
            }
        }

        var total = filas.Sum(f => f.Monto);
        var tabla = new ToolTable(
            "Requerimientos de compra pendientes",
            ["Número", "Descripción", "Área", "Monto (USD)", "Solicitante", "Fecha"],
            filas.Select(f => (IReadOnlyList<string>)[
                f.Numero, f.Descripcion, f.Area, f.Monto.ToString("N0", CultureInfo.InvariantCulture), f.Solicitante, f.Fecha,
            ]).ToList());
        var contenido = JsonUtils.Serializar(new
        {
            cantidad = filas.Count,
            totalMonto = total,
            requerimientos = filas.Select(f => new { f.Numero, f.Descripcion, f.Area, f.Monto, f.Solicitante, f.Fecha }),
        });
        return new ToolExecutionResult(contenido, tabla);
    }
}

public sealed class ProponerRequerimientoTool : IAssistantTool
{
    public string Name => "proponer_requerimiento";

    public string Description => "Crea una propuesta pendiente de aprobación para un requerimiento de compra. No ejecuta la compra ni modifica datos.";

    public string InputSchemaJson => """
        {
          "type": "object",
          "properties": {
            "descripcion": { "type": "string", "description": "Descripción del requerimiento." },
            "area": { "type": "string", "description": "Área solicitante." },
            "monto": { "type": "number", "description": "Monto estimado en USD." }
          },
          "additionalProperties": false
        }
        """;

    public Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct)
    {
        var descripcion = JsonUtils.Texto(argumentos, "descripcion")?.Trim();
        if (string.IsNullOrWhiteSpace(descripcion)) descripcion = "Compra de repuestos y suministros";
        var area = JsonUtils.Texto(argumentos, "area")?.Trim();
        if (string.IsNullOrWhiteSpace(area)) area = "Logística";
        double monto = 0;
        if (argumentos.ValueKind == JsonValueKind.Object && argumentos.TryGetProperty("monto", out var valor) && valor.ValueKind == JsonValueKind.Number)
        {
            monto = valor.GetDouble();
        }
        var montoTexto = monto > 0 ? monto.ToString("N0", CultureInfo.InvariantCulture) : "por definir";
        var items = new[]
        {
            new ProposalItem(descripcion, 1, $"Área {area} · estimado US$ {montoTexto}"),
        };
        var titulo = "Requerimiento de compra";
        var detalle = "Borrador de requerimiento generado por el asistente; requiere aprobación humana.";
        var contenido = JsonUtils.Serializar(new { titulo, cantidadItems = items.Length, descripcion, area, monto });
        return Task.FromResult(new ToolExecutionResult(contenido, Proposal: new ProposalDraft(titulo, detalle, items)));
    }
}
