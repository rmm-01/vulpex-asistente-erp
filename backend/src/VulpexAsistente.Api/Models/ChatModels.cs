namespace VulpexAsistente.Api.Models;

public sealed record ToolCall(string Id, string Name, string ArgumentsJson);

public sealed record ChatMessage(
    string Role,
    string Text,
    IReadOnlyList<ToolCall>? ToolCalls = null,
    string? ToolCallId = null,
    string? ToolName = null);

public sealed record ToolDefinition(string Name, string Description, string InputSchemaJson);

public sealed record ChatRequest(
    string SystemPrompt,
    IReadOnlyList<ChatMessage> Messages,
    IReadOnlyList<ToolDefinition> Tools);

public sealed record ModelTurn(
    string? Text,
    IReadOnlyList<ToolCall> ToolCalls,
    string StopReason);

public interface IChatModel
{
    Task<ModelTurn> GenerarAsync(ChatRequest request, CancellationToken ct);
}

public sealed record ToolTable(string Titulo, IReadOnlyList<string> Columnas, IReadOnlyList<IReadOnlyList<string>> Filas);

public sealed record ProposalItem(string Descripcion, int Cantidad, string Motivo);

public sealed record ProposalDraft(string Titulo, string Detalle, IReadOnlyList<ProposalItem> Items);

public sealed record Proposal(
    string Id,
    string Titulo,
    string Detalle,
    IReadOnlyList<ProposalItem> Items,
    string Estado,
    DateTimeOffset CreadaEn);

public sealed record ToolExecutionResult(
    string ContentJson,
    ToolTable? Tabla = null,
    ProposalDraft? Proposal = null,
    string? Error = null);

public sealed record AssistantEvent(string Tipo, object Datos);

public sealed record AssistantRunResult(
    string ConversacionId,
    string Texto,
    IReadOnlyList<string> HerramientasUsadas);

public sealed record ChatRequestDto(string? Mensaje, string? ConversacionId, string? Rol = null);

public sealed record DecisionDto(string? Decision);

public sealed record SqlQueryResult(
    IReadOnlyList<string> Columnas,
    IReadOnlyList<IReadOnlyList<string?>> Filas,
    bool Truncada);
