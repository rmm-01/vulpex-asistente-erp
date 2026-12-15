using System.Text.Json;

namespace VulpexAsistente.Api.Engine.Tools;

internal static class JsonUtils
{
    public static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static string Serializar(object valor) => JsonSerializer.Serialize(valor, Opciones);

    public static string? Texto(JsonElement argumentos, string nombre)
    {
        if (argumentos.ValueKind != JsonValueKind.Object) return null;
        return argumentos.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.String
            ? valor.GetString()
            : null;
    }

    public static bool Booleano(JsonElement argumentos, string nombre, bool porDefecto)
    {
        if (argumentos.ValueKind != JsonValueKind.Object) return porDefecto;
        if (!argumentos.TryGetProperty(nombre, out var valor)) return porDefecto;
        return valor.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => porDefecto,
        };
    }
}
