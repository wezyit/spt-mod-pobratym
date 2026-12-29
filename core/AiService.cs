namespace Pobratym;

/// <summary>A ready-made choice for the settings page. The same choices are in installer/installa.ps1.</summary>
/// <param name="KeyPage">Null when no key is needed.</param>
public sealed record AiService(string Name, AiProvider Provider, string Url, string Model, string? KeyPage)
{
    // Haiku is the quickest and cheapest Claude, which matters more than depth for a one-line reply in raid
    public static readonly AiService Claude = new(
        "Claude",
        AiProvider.Claude,
        "https://api.anthropic.com",
        "claude-haiku-5-5",
        "https://platform.claude.com/settings/keys"
    );

    // Flash-Lite, for the same reason. Google answers in OpenAI's format at this address.
    public static readonly AiService Gemini = new(
        "Gemini",
        AiProvider.OpenAiCompatible,
        "https://generativelanguage.googleapis.com/v1beta/openai",
        "gemini-3.5-flash-lite",
        "https://aistudio.google.com/apikey"
    );

    public static readonly AiService Groq = new(
        "Groq",
        AiProvider.OpenAiCompatible,
        "https://api.groq.com/openai/v1",
        "openai/gpt-oss-120b",
        "https://console.groq.com/keys"
    );

    public static readonly AiService OpenAi = new(
        "OpenAI",
        AiProvider.OpenAiCompatible,
        "https://api.openai.com/v1",
        "gpt-6-luna",
        "https://platform.openai.com/api-keys"
    );

    public static readonly AiService Ollama = new("Qwen sul tuo PC, con Ollama", AiProvider.Ollama, "http://127.0.0.1:11434", "qwen3.5:4b", null);

    public static readonly IReadOnlyList<AiService> All = [Claude, Gemini, OpenAi, Groq, Ollama];
}
