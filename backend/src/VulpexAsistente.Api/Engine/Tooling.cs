using System.Text.Json;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Engine;

public interface IAssistantTool
{
    string Name { get; }
    string Description { get; }
    string InputSchemaJson { get; }
    Task<ToolExecutionResult> ExecuteAsync(JsonElement argumentos, CancellationToken ct);
}

public sealed class ToolRegistry
{
    private readonly Dictionary<string, IAssistantTool> _tools;

    public ToolRegistry(IEnumerable<IAssistantTool> tools)
    {
        _tools = tools.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<ToolDefinition> Definiciones =>
        _tools.Values
            .Select(t => new ToolDefinition(t.Name, t.Description, t.InputSchemaJson))
            .ToList();

    public IReadOnlyList<ToolDefinition> DefinicionesPara(string? rol) =>
        _tools.Values
            .Where(t => Permisos.Permite(rol, t.Name))
            .Select(t => new ToolDefinition(t.Name, t.Description, t.InputSchemaJson))
            .ToList();

    public bool Permitida(string? rol, string nombre) => Permisos.Permite(rol, nombre) && _tools.ContainsKey(nombre);

    public async Task<ToolExecutionResult> EjecutarAsync(string nombre, string argumentosJson, CancellationToken ct)
    {
        if (!_tools.TryGetValue(nombre, out var tool))
        {
            throw new InvalidOperationException($"Herramienta desconocida: {nombre}");
        }

        JsonElement argumentos;
        try
        {
            using var documento = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentosJson) ? "{}" : argumentosJson);
            argumentos = documento.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new InvalidOperationException($"Argumentos inválidos para {nombre}.");
        }

        return await tool.ExecuteAsync(argumentos, ct);
    }
}
