namespace VulpexAsistente.Api.Engine;

public static class Permisos
{
    public static readonly string[] Roles = ["ADMINISTRADOR", "GERENCIA", "VENTAS", "ALMACEN", "LOGISTICA"];

    private static readonly IReadOnlyDictionary<string, HashSet<string>> PorRol = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["ADMINISTRADOR"] = [],
        ["GERENCIA"] = [],
        ["VENTAS"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "ventas_por_periodo", "cuentas_por_cobrar", "stock_critico", "describir_tablas", "consultar_sql",
        },
        ["ALMACEN"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "stock_critico", "equipos_taller", "ordenes_por_vencer", "compras_pendientes",
            "proponer_reposicion", "proponer_requerimiento", "describir_tablas", "consultar_sql",
        },
        ["LOGISTICA"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "stock_critico", "equipos_taller", "ordenes_por_vencer", "compras_pendientes", "requerimientos_pendientes",
            "proponer_reposicion", "proponer_requerimiento", "describir_tablas", "consultar_sql",
        },
    };

    public static string Normalizar(string? rol)
    {
        var clave = string.IsNullOrWhiteSpace(rol) ? "ADMINISTRADOR" : rol.Trim().ToUpperInvariant();
        return Roles.Contains(clave, StringComparer.OrdinalIgnoreCase) ? clave : "ADMINISTRADOR";
    }

    public static bool Permite(string? rol, string herramienta)
    {
        var normalizado = Normalizar(rol);
        if (normalizado is "ADMINISTRADOR" or "GERENCIA") return true;
        return PorRol.TryGetValue(normalizado, out var permitidas) && permitidas.Contains(herramienta);
    }
}
