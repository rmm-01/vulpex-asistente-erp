using System.Text.RegularExpressions;

namespace VulpexAsistente.Api.Engine;

public sealed record SqlValidationResult(bool EsValida, string? Error, string Sql);

/// <summary>
/// Valida SQL generado por el modelo antes de ejecutarlo. Es una capa adicional a la conexión
/// SQLite en modo ReadOnly: solo permite una sentencia SELECT/WITH sin comentarios ni comandos peligrosos.
/// </summary>
public sealed partial class SqlReadOnlyGuard
{
    [GeneratedRegex(@"^\s*(SELECT|WITH)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InicioLectura();

    [GeneratedRegex(@"\b(INSERT|UPDATE|DELETE|DROP|ALTER|CREATE|REPLACE|TRUNCATE|ATTACH|DETACH|PRAGMA|VACUUM|REINDEX|ANALYZE|BEGIN|COMMIT|ROLLBACK|SAVEPOINT|RELEASE|LOAD_EXTENSION)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PalabrasProhibidas();

    [GeneratedRegex(@"\bsqlite_(master|schema|temp_master|temp_schema)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TablasInternas();

    [GeneratedRegex(@"'(?:''|[^'])*'", RegexOptions.CultureInvariant)]
    private static partial Regex LiteralesTexto();

    [GeneratedRegex(@"""(?:""""|[^""])*""", RegexOptions.CultureInvariant)]
    private static partial Regex IdentificadoresDobles();

    [GeneratedRegex(@"\[[^\]]*\]", RegexOptions.CultureInvariant)]
    private static partial Regex IdentificadoresCorchetes();

    public SqlValidationResult Validar(string? sql)
    {
        if (string.IsNullOrWhiteSpace(sql)) return Invalida("La consulta está vacía.");
        var texto = sql.Trim();
        if (texto.Length > 4000) return Invalida("La consulta es demasiado larga.");

        if (texto.Contains("--", StringComparison.Ordinal) || texto.Contains("/*", StringComparison.Ordinal) || texto.Contains("*/", StringComparison.Ordinal))
        {
            return Invalida("No se permiten comentarios en el SQL.");
        }

        if (texto.EndsWith(';')) texto = texto[..^1].TrimEnd();
        if (texto.Contains(';')) return Invalida("Solo se permite una sentencia SQL.");

        var sinCadenas = LiteralesTexto().Replace(texto, "''");
        sinCadenas = IdentificadoresDobles().Replace(sinCadenas, "\"\"");
        sinCadenas = IdentificadoresCorchetes().Replace(sinCadenas, "[]");

        if (!InicioLectura().IsMatch(sinCadenas)) return Invalida("Solo se permiten consultas SELECT o WITH.");
        var prohibida = PalabrasProhibidas().Match(sinCadenas);
        if (prohibida.Success) return Invalida($"Operación no permitida: {prohibida.Value.ToUpperInvariant()}.");
        if (TablasInternas().IsMatch(sinCadenas)) return Invalida("No se permite leer el catálogo interno de SQLite.");

        return new SqlValidationResult(true, null, texto);
    }

    private static SqlValidationResult Invalida(string error) => new(false, error, string.Empty);
}
