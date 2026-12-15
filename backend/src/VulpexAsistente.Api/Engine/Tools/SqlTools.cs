using System.Text.Json;
using VulpexAsistente.Api.Data;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Engine.Tools;

public sealed class DescribirTablasTool : IAssistantTool
{
    private readonly DemoDatabase _database;

    public DescribirTablasTool(DemoDatabase database) => _database = database;

    public string Name => "describir_tablas";

    public string Description => "Lista las tablas disponibles y sus columnas para armar consultas SQL de solo lectura.";

    public string InputSchemaJson => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct)
    {
        var tablas = new List<(string Nombre, List<string> Columnas)>();
        await using var conexion = await _database.AbrirLecturaAsync(ct);
        var nombres = new List<string>();
        await using (var comando = conexion.CreateCommand())
        {
            comando.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
            await using var lector = await comando.ExecuteReaderAsync(ct);
            while (await lector.ReadAsync(ct)) nombres.Add(lector.GetString(0));
        }

        foreach (var nombre in nombres)
        {
            var columnas = new List<string>();
            await using var comando = conexion.CreateCommand();
            comando.CommandText = $"PRAGMA table_info(\"{nombre.Replace("\"", "\"\"")}\")";
            await using var lector = await comando.ExecuteReaderAsync(ct);
            while (await lector.ReadAsync(ct)) columnas.Add($"{lector.GetString(1)} ({lector.GetString(2)})");
            tablas.Add((nombre, columnas));
        }

        var tabla = new ToolTable(
            "Tablas disponibles",
            ["Tabla", "Columnas"],
            tablas.Select(t => (IReadOnlyList<string>)[t.Nombre, string.Join(", ", t.Columnas)]).ToList());
        var contenido = JsonUtils.Serializar(new
        {
            cantidad = tablas.Count,
            tablas = tablas.Select(t => new { t.Nombre, t.Columnas }),
        });
        return new ToolExecutionResult(contenido, tabla);
    }
}

public sealed class ConsultarSqlTool : IAssistantTool
{
    private readonly SqlReadOnlyExecutor _executor;

    public ConsultarSqlTool(SqlReadOnlyExecutor executor) => _executor = executor;

    public string Name => "consultar_sql";

    public string Description => "Ejecuta una consulta SQL SELECT/WITH de solo lectura sobre la base de demostración. No permite escrituras ni múltiples sentencias.";

    public string InputSchemaJson => """
        {
          "type": "object",
          "properties": {
            "sql": { "type": "string", "description": "Consulta SELECT o WITH de solo lectura." }
          },
          "required": ["sql"],
          "additionalProperties": false
        }
        """;

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct)
    {
        var sql = JsonUtils.Texto(argumentos, "sql");
        try
        {
            var resultado = await _executor.EjecutarAsync(sql, ct);
            var tabla = new ToolTable(
                "Resultado SQL",
                resultado.Columnas.ToList(),
                resultado.Filas.Select(f => (IReadOnlyList<string>)f.Select(v => v ?? string.Empty).ToList()).ToList());
            var contenido = JsonUtils.Serializar(new
            {
                columnas = resultado.Columnas,
                filas = resultado.Filas,
                truncada = resultado.Truncada,
            });
            return new ToolExecutionResult(contenido, tabla);
        }
        catch (SqlReadOnlyException ex)
        {
            return new ToolExecutionResult(JsonUtils.Serializar(new { error = ex.Message }), Error: ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var mensaje = $"Error al ejecutar la consulta: {ex.Message}";
            return new ToolExecutionResult(JsonUtils.Serializar(new { error = mensaje }), Error: mensaje);
        }
    }
}
