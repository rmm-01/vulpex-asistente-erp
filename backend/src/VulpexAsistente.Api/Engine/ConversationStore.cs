using System.Text.RegularExpressions;
using VulpexAsistente.Api.Models;

namespace VulpexAsistente.Api.Engine;

public sealed class Conversation
{
    private readonly object _candado = new();
    private readonly List<ChatMessage> _mensajes = new();

    public Conversation(string id) => Id = id;

    public string Id { get; }

    public IReadOnlyList<ChatMessage> Mensajes
    {
        get
        {
            lock (_candado) return _mensajes.ToList();
        }
    }

    public void Agregar(ChatMessage mensaje)
    {
        lock (_candado)
        {
            _mensajes.Add(mensaje);
            if (_mensajes.Count > 120)
            {
                _mensajes.RemoveRange(0, _mensajes.Count - 120);
            }
        }
    }
}

public sealed partial class ConversationStore
{
    private readonly object _candado = new();
    private readonly Dictionary<string, Conversation> _conversaciones = new(StringComparer.Ordinal);
    private readonly int _maximoConversaciones = 100;

    [GeneratedRegex(@"^[a-zA-Z0-9-]{6,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdValido();

    public Conversation ObtenerOCrear(string? id)
    {
        lock (_candado)
        {
            var clave = !string.IsNullOrWhiteSpace(id) && IdValido().IsMatch(id) && _conversaciones.ContainsKey(id)
                ? id
                : Guid.NewGuid().ToString("N")[..12];

            if (!_conversaciones.TryGetValue(clave, out var conversacion))
            {
                if (_conversaciones.Count >= _maximoConversaciones)
                {
                    var masVieja = _conversaciones.Keys.First();
                    _conversaciones.Remove(masVieja);
                }
                conversacion = new Conversation(clave);
                _conversaciones[clave] = conversacion;
            }
            return conversacion;
        }
    }
}
