using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Engine;

/// <summary>
/// Modelo determinista para la demo local. No es un LLM: devuelve tool calls con el mismo
/// contrato que un proveedor real y luego redacta la respuesta a partir del resultado.
/// </summary>
public sealed partial class DemoChatModel : IChatModel
{
    public const string TextoAyuda =
        "Soy un asistente de demostración. Puedo consultar ventas del mes, cuentas por cobrar, stock crítico, equipos en taller, órdenes y requerimientos pendientes, describir tablas y preparar propuestas de reposición o de requerimiento de compra. Prueba con: «¿Cuánto vendimos este mes?»";

    public Task<ModelTurn> GenerarAsync(ChatRequest request, CancellationToken ct)
    {
        var ultimo = request.Messages.LastOrDefault();
        if (ultimo is null) return Respuesta(TextoAyuda);

        if (ultimo.Role == "tool" && ultimo.ToolName is not null)
        {
            return Respuesta(RedactarDesdeHerramienta(ultimo.ToolName, ultimo.Text, request.Messages));
        }

        if (ultimo.Role != "user")
        {
            return Respuesta(TextoAyuda);
        }

        var consulta = Normalizar(ultimo.Text);
        if (string.IsNullOrWhiteSpace(consulta) || Regex.IsMatch(consulta, @"^(hola|ayuda|que puedes|que sabes|buenas|buenos dias)"))
        {
            return Respuesta(TextoAyuda);
        }

        bool Tiene(string nombre) => request.Tools.Any(t => t.Name.Equals(nombre, StringComparison.OrdinalIgnoreCase));
        string? herramienta = null;
        object? argumentos = null;

        if (Regex.IsMatch(consulta, @"requerimiento|solicitud de compra"))
        {
            if (Regex.IsMatch(consulta, @"pendiente|por aprobar|cola"))
            {
                herramienta = "requerimientos_pendientes";
                argumentos = new { };
            }
            else if (Regex.IsMatch(consulta, @"propuesta|genera|generar|crea|crear|solicita|solicitar"))
            {
                herramienta = "proponer_requerimiento";
                argumentos = new { descripcion = "Compra de repuestos y suministros", area = "Logística", monto = 2500 };
            }
        }
        else if (Regex.IsMatch(consulta, @"cuentas?.{0,15}cobrar|cobranza|por cobrar|saldo pendiente|nos deben|deuda"))
        {
            herramienta = "cuentas_por_cobrar";
            argumentos = new { };
        }
        else if (Regex.IsMatch(consulta, @"compras?.{0,20}pendiente|ordenes?.{0,20}pendiente|por recibir"))
        {
            herramienta = "compras_pendientes";
            argumentos = new { };
        }
        else if (Regex.IsMatch(consulta, @"propuesta.{0,35}(reponer|reposicion|stock)|reponer|reposicion"))
        {
            herramienta = "proponer_reposicion";
            argumentos = new { };
        }
        else if (Regex.IsMatch(consulta, @"\b(orden|ordenes|oc-\d+|vence|vencen|vencimiento|por vencer)\b"))
        {
            herramienta = "ordenes_por_vencer";
            argumentos = new { };
        }
        else if (Regex.IsMatch(consulta, @"venta|vend|ingreso|factur"))
        {
            herramienta = "ventas_por_periodo";
            argumentos = new { periodo = consulta.Contains("noviembre") ? "Noviembre 2026" : (string?)null };
        }
        else if (Regex.IsMatch(consulta, @"stock|inventario|almacen|critico|minimo"))
        {
            herramienta = "stock_critico";
            argumentos = new { };
        }
        else if (Regex.IsMatch(consulta, @"equipo|taller|mantenimiento|reparacion|flota|vehiculo|averi"))
        {
            herramienta = "equipos_taller";
            argumentos = new { soloTaller = Regex.IsMatch(consulta, @"taller|mantenimiento|reparacion|averi") };
        }
        else if (Regex.IsMatch(consulta, @"tabla|esquema|estructura|columnas"))
        {
            herramienta = "describir_tablas";
            argumentos = new { };
        }

        if (herramienta is null) return Respuesta(TextoAyuda);
        if (!Tiene(herramienta)) return Respuesta("Tu rol no tiene permiso para esa consulta. Prueba con otra pregunta o cambia de rol en la demo.");

        var llamada = new ToolCall(
            $"demo_{request.Messages.Count}_{herramienta}",
            herramienta,
            JsonSerializer.Serialize(argumentos, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        return Task.FromResult(new ModelTurn(null, [llamada], "tool_use"));
    }

    private static Task<ModelTurn> Respuesta(string texto) =>
        Task.FromResult(new ModelTurn(texto, [], "end_turn"));

    private static string RedactarDesdeHerramienta(string herramienta, string contentJson, IReadOnlyList<ChatMessage> mensajes)
    {
        try
        {
            using var documento = JsonDocument.Parse(contentJson);
            var raiz = documento.RootElement;
            if (raiz.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
            {
                return $"No pude completar la operación: {error.GetString()}. Puedes reformular la consulta.";
            }

            return herramienta switch
            {
                "ventas_por_periodo" => RedactarVentas(raiz),
                "stock_critico" => RedactarStock(raiz),
                "equipos_taller" => RedactarEquipos(raiz),
                "ordenes_por_vencer" => RedactarOrdenes(raiz),
                "proponer_reposicion" => RedactarPropuesta(raiz),
                "cuentas_por_cobrar" => RedactarCuentas(raiz),
                "compras_pendientes" => RedactarComprasPendientes(raiz),
                "requerimientos_pendientes" => RedactarRequerimientos(raiz),
                "proponer_requerimiento" => RedactarPropuestaRequerimiento(raiz),
                "describir_tablas" => RedactarTablas(raiz),
                "consultar_sql" => RedactarSql(raiz),
                _ => "Obtuve el resultado de la consulta.",
            };
        }
        catch (JsonException)
        {
            return "La herramienta devolvió un resultado que no pude interpretar.";
        }
    }

    private static string RedactarVentas(JsonElement raiz)
    {
        var cantidad = Entero(raiz, "cantidad");
        if (cantidad == 0) return "No encontré ventas cargadas para ese periodo.";
        var periodo = Texto(raiz, "periodo") ?? "el periodo consultado";
        var moneda = Texto(raiz, "moneda") ?? "USD";
        var total = Numero(raiz, "total");
        return $"En {periodo} las ventas suman {total.ToString("N0", CultureInfo.InvariantCulture)} {moneda} en {cantidad} líneas.";
    }

    private static string RedactarStock(JsonElement raiz)
    {
        var cantidad = Entero(raiz, "cantidad");
        if (cantidad == 0) return "Todo el inventario está sobre el stock mínimo.";
        var nombres = new List<string>();
        if (raiz.TryGetProperty("productos", out var productos) && productos.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in productos.EnumerateArray())
            {
                var nombre = Texto(item, "producto");
                if (nombre is not null) nombres.Add(nombre);
            }
        }
        var urgencia = nombres.Count switch
        {
            0 => string.Empty,
            1 => $" El caso más urgente es {nombres[0]}.",
            _ => $" Los más urgentes son {nombres[0]} y {nombres[1]}.",
        };
        return $"Hay {cantidad} productos por debajo del stock mínimo.{urgencia}";
    }

    private static string RedactarEquipos(JsonElement raiz)
    {
        var soloTaller = raiz.TryGetProperty("soloTaller", out var st) && st.ValueKind == JsonValueKind.True;
        var cantidad = Entero(raiz, "cantidad");
        if (soloTaller)
        {
            if (cantidad == 0) return "No hay equipos en taller.";
            var detalle = string.Empty;
            if (raiz.TryGetProperty("equipos", out var equipos) && equipos.ValueKind == JsonValueKind.Array && equipos.GetArrayLength() > 0)
            {
                var primero = equipos[0];
                var equipo = Texto(primero, "equipo");
                var dias = Entero(primero, "diasEnTaller");
                if (equipo is not null) detalle = $" El de más días es {equipo} ({dias} días).";
            }
            return $"Hay {cantidad} equipos en taller.{detalle}";
        }
        var enTaller = Entero(raiz, "enTaller");
        var operativos = Entero(raiz, "operativos");
        return $"La flota tiene {cantidad} equipos visibles: {operativos} operativos y {enTaller} en taller.";
    }

    private static string RedactarOrdenes(JsonElement raiz)
    {
        var cantidad = Entero(raiz, "cantidad");
        if (cantidad == 0) return "No hay órdenes de compra pendientes que venzan en los próximos 7 días.";
        var referencias = new List<string>();
        if (raiz.TryGetProperty("ordenes", out var ordenes) && ordenes.ValueKind == JsonValueKind.Array)
        {
            foreach (var orden in ordenes.EnumerateArray())
            {
                var numero = Texto(orden, "numero") ?? "sin número";
                var proveedor = Texto(orden, "proveedor");
                referencias.Add(proveedor is null ? numero : $"{numero} ({proveedor})");
            }
        }
        var lista = referencias.Count > 0 ? $": {string.Join(", ", referencias)}" : string.Empty;
        return $"Hay {cantidad} órdenes de compra pendientes que vencen en los próximos 7 días{lista}.";
    }

    private static string RedactarPropuesta(JsonElement raiz)
    {
        var items = Entero(raiz, "cantidadItems");
        if (items == 0) return "No hay productos con stock crítico; no hace falta reponer.";
        var titulo = Texto(raiz, "titulo") ?? "Reposición de stock";
        return $"Preparé una propuesta de «{titulo}» con {items} productos. Queda pendiente de tu aprobación en la tarjeta.";
    }

    private static string RedactarCuentas(JsonElement raiz)
    {
        var cantidad = Entero(raiz, "cantidad");
        if (cantidad == 0) return "No hay cuentas por cobrar con saldo pendiente.";
        var total = Numero(raiz, "totalSaldo");
        return $"Hay {cantidad} comprobantes con saldo por cobrar por un total de {total.ToString("N2", CultureInfo.InvariantCulture)} USD.";
    }

    private static string RedactarComprasPendientes(JsonElement raiz)
    {
        var cantidad = Entero(raiz, "cantidad");
        if (cantidad == 0) return "No hay órdenes de compra pendientes.";
        var total = Numero(raiz, "totalMonto");
        return $"Hay {cantidad} órdenes de compra pendientes por un total de {total.ToString("N0", CultureInfo.InvariantCulture)} USD.";
    }

    private static string RedactarRequerimientos(JsonElement raiz)
    {
        var cantidad = Entero(raiz, "cantidad");
        if (cantidad == 0) return "No hay requerimientos de compra pendientes.";
        var total = Numero(raiz, "totalMonto");
        return $"Hay {cantidad} requerimientos de compra pendientes por un total de {total.ToString("N0", CultureInfo.InvariantCulture)} USD.";
    }

    private static string RedactarPropuestaRequerimiento(JsonElement raiz)
    {
        var items = Entero(raiz, "cantidadItems");
        var titulo = Texto(raiz, "titulo") ?? "Requerimiento de compra";
        return $"Preparé una propuesta de «{titulo}» con {items} ítem. Queda pendiente de tu aprobación en la tarjeta.";
    }

    private static string RedactarTablas(JsonElement raiz)
    {
        var cantidad = Entero(raiz, "cantidad");
        var nombres = new List<string>();
        if (raiz.TryGetProperty("tablas", out var tablas) && tablas.ValueKind == JsonValueKind.Array)
        {
            foreach (var tabla in tablas.EnumerateArray())
            {
                var nombre = Texto(tabla, "nombre");
                if (nombre is not null) nombres.Add(nombre);
            }
        }
        return $"La base de demostración tiene {cantidad} tablas: {string.Join(", ", nombres)}.";
    }

    private static string RedactarSql(JsonElement raiz)
    {
        var columnas = 0;
        if (raiz.TryGetProperty("columnas", out var cols) && cols.ValueKind == JsonValueKind.Array) columnas = cols.GetArrayLength();
        var filas = 0;
        if (raiz.TryGetProperty("filas", out var rows) && rows.ValueKind == JsonValueKind.Array) filas = rows.GetArrayLength();
        var truncada = raiz.TryGetProperty("truncada", out var t) && t.ValueKind == JsonValueKind.True;
        var sufijo = truncada ? " El resultado quedó truncado por el límite de filas." : string.Empty;
        return filas == 0
            ? $"La consulta no devolvió filas ({columnas} columnas).{sufijo}"
            : $"La consulta devolvió {filas} filas y {columnas} columnas.{sufijo}";
    }

    private static string Normalizar(string texto) =>
        Regex.Replace(
                texto.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD),
                @"\p{Mn}",
                string.Empty)
            .Trim();

    private static string? Texto(JsonElement raiz, string nombre) =>
        raiz.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    private static int Entero(JsonElement raiz, string nombre) =>
        raiz.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.Number && valor.TryGetInt32(out var n) ? n : 0;

    private static double Numero(JsonElement raiz, string nombre) =>
        raiz.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.Number ? valor.GetDouble() : 0;
}
