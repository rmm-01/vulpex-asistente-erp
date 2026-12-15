using System.Globalization;
using VulpexAsistente.Api.Data;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Engine;

public sealed class SqlReadOnlyExecutor
{
    private readonly DemoDatabase _database;
    private readonly SqlReadOnlyGuard _guard;
    private readonly int _maximoFilas;

    public SqlReadOnlyExecutor(DemoDatabase database, SqlReadOnlyGuard guard, IConfiguration configuration)
    {
        _database = database;
        _guard = guard;
        _maximoFilas = configuration.GetValue("Asistente:MaximoFilas", 100);
    }

    public async Task<SqlQueryResult> EjecutarAsync(string? sql, CancellationToken ct)
    {
        var validacion = _guard.Validar(sql);
        if (!validacion.EsValida) throw new SqlReadOnlyException(validacion.Error ?? "SQL no permitido.");

        await using var conexion = await _database.AbrirLecturaAsync(ct);
        await using var comando = conexion.CreateCommand();
        comando.CommandText = validacion.Sql;
        comando.CommandTimeout = 3;

        await using var lector = await comando.ExecuteReaderAsync(ct);
        var columnas = new List<string>();
        for (var i = 0; i < lector.FieldCount; i++) columnas.Add(lector.GetName(i));

        var filas = new List<IReadOnlyList<string?>>();
        var truncada = false;
        while (await lector.ReadAsync(ct))
        {
            if (filas.Count >= _maximoFilas)
            {
                truncada = true;
                break;
            }
            var fila = new string?[columnas.Count];
            for (var i = 0; i < columnas.Count; i++)
            {
                fila[i] = lector.IsDBNull(i)
                    ? null
                    : Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture);
            }
            filas.Add(fila);
        }

        return new SqlQueryResult(columnas, filas, truncada);
    }
}

public sealed class SqlReadOnlyException(string message) : Exception(message);
