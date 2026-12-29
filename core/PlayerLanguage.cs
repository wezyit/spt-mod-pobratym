using System.Globalization;

namespace Pobratym;

/// <summary>
/// The one language in which a player and the NPCs understand each other: AI answers, transcription, voices, trader chat.
/// Only languages that every part of the mod can handle are here; Kokoro's voices are the narrowest part.
/// </summary>
/// <param name="Code">Two letters, as saved in the settings.</param>
/// <param name="Name">In the language itself, for the player to choose.</param>
/// <param name="PromptName">In Italian, the language of the prompts.</param>
/// <param name="GameLocale">SPT's name for it.</param>
/// <param name="Sample">A line to try the voices with.</param>
public sealed record PlayerLanguage(string Code, string Name, string PromptName, string GameLocale, string Sample)
{
    public static readonly IReadOnlyList<PlayerLanguage> All =
    [
        new("it", "Italiano", "italiano", "it", "Fermo lì! Abbassa il fucile, amico. Non voglio spararti."),
        new("en", "English", "inglese", "en", "Stop right there! Lower the rifle, friend. I don't want to shoot you."),
        new("es", "Español", "spagnolo", "es", "¡Quieto ahí! Baja el fusil, amigo. No quiero dispararte."),
        new("fr", "Français", "francese", "fr", "Arrête-toi là ! Baisse ton fusil, mon ami. Je ne veux pas te tirer dessus."),
        new("pt", "Português", "portoghese brasiliano", "po", "Parado aí! Abaixa o fuzil, amigo. Não quero atirar em você."),
    ];

    /// <summary>What a new player starts with: the language of Windows if it is covered, otherwise English.</summary>
    public static PlayerLanguage OfThisPc => Find(CultureInfo.InstalledUICulture.TwoLetterISOLanguageName) ?? Find("en")!;

    public static PlayerLanguage? Find(string code) => All.FirstOrDefault(language => language.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
}
