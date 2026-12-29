using System.Text;
using System.Text.Json;

namespace Pobratym;

/// <summary>Reads a JSON object while the AI is still writing it: gives each of its fields as soon as it is complete.</summary>
public sealed class JsonFields
{
    private readonly StringBuilder _reply = new();
    private readonly StringBuilder _part = new();
    private string? _name;
    private int _depth;
    private int _read;
    private bool _inText;
    private bool _escaped;
    private bool _over;

    /// <summary>Everything received so far.</summary>
    public string Reply => _reply.ToString();

    /// <param name="piece">What the AI has just added.</param>
    /// <returns>The fields that this piece completes, in the order they were written.</returns>
    public IReadOnlyList<(string Name, JsonElement Value)> Add(string piece)
    {
        _reply.Append(piece);
        // A reasoning model may think aloud first, with braces of its own
        var ready = _depth == 0 && !_over ? SkipThoughts() : _read;
        var found = new List<(string, JsonElement)>();
        for (_read = ready; _read < _reply.Length && !_over; _read++)
        {
            Read(_reply[_read], found);
        }

        return found;
    }

    private int SkipThoughts()
    {
        const string open = "<think>";
        const string close = "</think>";
        var text = _reply.ToString();
        var start = text.TrimStart();
        if (start.Length < open.Length && open.StartsWith(start, StringComparison.Ordinal))
        {
            return text.Length;
        }

        if (!start.StartsWith(open, StringComparison.Ordinal))
        {
            return _read;
        }

        var end = text.IndexOf(close, StringComparison.Ordinal);
        return end < 0 ? text.Length : Math.Max(_read, end + close.Length);
    }

    private void Read(char c, List<(string, JsonElement)> found)
    {
        if (_depth == 0)
        {
            // Whatever comes before the object, such as ```json
            _depth = c == '{' ? 1 : 0;
            return;
        }

        if (_inText)
        {
            _part.Append(c);
            if (_escaped)
            {
                _escaped = false;
            }
            else if (c == '\\')
            {
                _escaped = true;
            }
            else if (c == '"')
            {
                _inText = false;
                if (_depth == 1 && _name != null)
                {
                    // A text is complete at its closing quote, without waiting for the comma
                    Complete(found);
                }
            }

            return;
        }

        switch (c)
        {
            case '"':
                _inText = true;
                break;
            case '{' or '[':
                _depth++;
                break;
            case ':' when _depth == 1 && _name == null:
                _name = Parse(_part.ToString())?.GetString();
                _part.Clear();
                return;
            case ',' when _depth == 1:
                Complete(found);
                _name = null;
                return;
            case '}' or ']':
                if (--_depth == 0)
                {
                    Complete(found);
                    _over = true;
                    return;
                }

                break;
        }

        _part.Append(c);
    }

    private void Complete(List<(string, JsonElement)> found)
    {
        if (_name != null && Parse(_part.ToString()) is { } value)
        {
            found.Add((_name, value));
        }

        _part.Clear();
    }

    private static JsonElement? Parse(string part)
    {
        try
        {
            return string.IsNullOrWhiteSpace(part) ? null : JsonElement.Parse(part);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
