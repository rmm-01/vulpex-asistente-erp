using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Engine;

public enum DecisionResultado
{
    Ok,
    NoEncontrada,
    YaDecidida,
    DecisionInvalida,
}

public sealed class ProposalStore
{
    private readonly object _candado = new();
    private readonly Dictionary<string, Proposal> _propuestas = new(StringComparer.OrdinalIgnoreCase);
    private int _secuencia;

    public Proposal Crear(ProposalDraft draft)
    {
        lock (_candado)
        {
            _secuencia += 1;
            var propuesta = new Proposal(
                $"PROP-{_secuencia:0000}",
                draft.Titulo,
                draft.Detalle,
                draft.Items,
                "pendiente",
                DateTimeOffset.UtcNow);
            _propuestas[propuesta.Id] = propuesta;
            return propuesta;
        }
    }

    public IReadOnlyList<Proposal> Listar()
    {
        lock (_candado)
        {
            return _propuestas.Values.OrderByDescending(p => p.CreadaEn).ThenByDescending(p => p.Id).ToList();
        }
    }

    public (DecisionResultado Resultado, Proposal? Propuesta) Decidir(string id, string? decision)
    {
        var normalizada = decision?.Trim().ToLowerInvariant();
        if (normalizada is not ("aprobar" or "rechazar"))
        {
            return (DecisionResultado.DecisionInvalida, null);
        }

        lock (_candado)
        {
            if (!_propuestas.TryGetValue(id, out var propuesta))
            {
                return (DecisionResultado.NoEncontrada, null);
            }
            if (propuesta.Estado != "pendiente")
            {
                return (DecisionResultado.YaDecidida, propuesta);
            }
            var actualizada = propuesta with { Estado = normalizada == "aprobar" ? "aprobada" : "rechazada" };
            _propuestas[id] = actualizada;
            return (DecisionResultado.Ok, actualizada);
        }
    }
}
