using VulpexAsistente.Api.Engine;

namespace VulpexAsistente.Tests;

public sealed class SqlReadOnlyGuardTests
{
    private readonly SqlReadOnlyGuard _guard = new();

    [Theory]
    [InlineData("SELECT * FROM ventas")]
    [InlineData("select linea, sum(ingreso) from ventas group by linea")]
    [InlineData("WITH totales AS (SELECT linea, ingreso FROM ventas) SELECT * FROM totales")]
    [InlineData("SELECT 'DROP TABLE ventas' AS texto FROM ventas")]
    [InlineData("SELECT * FROM ventas;")]
    public void AceptaConsultasDeLectura(string sql)
    {
        var resultado = _guard.Validar(sql);
        Assert.True(resultado.EsValida, resultado.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("DELETE FROM ventas")]
    [InlineData("UPDATE inventario SET stock = 99")]
    [InlineData("INSERT INTO ventas (periodo) VALUES ('x')")]
    [InlineData("DROP TABLE ventas")]
    [InlineData("PRAGMA table_info(ventas)")]
    [InlineData("ATTACH DATABASE 'x.db' AS x")]
    [InlineData("SELECT * FROM ventas; DROP TABLE ventas")]
    [InlineData("WITH x AS (SELECT 1) DELETE FROM ventas")]
    [InlineData("SELECT * FROM ventas -- comentario")]
    [InlineData("SELECT * FROM sqlite_master")]
    [InlineData("SELECT load_extension('x')")]
    public void RechazaOperacionesNoPermitidas(string sql)
    {
        var resultado = _guard.Validar(sql);
        Assert.False(resultado.EsValida);
        Assert.False(string.IsNullOrWhiteSpace(resultado.Error));
    }
}
