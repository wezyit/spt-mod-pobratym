using Pobratym.Client.Talks;

namespace Pobratym.Client.Raid;

/// <summary>What scavs say when there is no AI to write their lines.</summary>
internal static class Lines
{
    public static string For(Intent intent, bool agreed)
    {
        var italian = PanelSettings.Language == "it";
        var lines = (intent, agreed) switch
        {
            (Intent.Peace or Intent.Trade, true) => italian
                ? new[] { "Va bene, non sparo. Tu fai lo stesso.", "D'accordo, ognuno per la sua strada.", "Calma. Nessuno si fa male." }
                : ["Fine, I won't shoot. You do the same.", "Alright, we go our own way.", "Easy. Nobody gets hurt."],
            (Intent.Surrender, true) => italian
                ? ["Non sparare! Butto l'arma!", "Basta, mi arrendo!", "Ok, ok! Mani in alto!"]
                : ["Don't shoot! I'm dropping it!", "Enough, I surrender!", "Okay, okay! Hands up!"],
            (Intent.GiveLoot, true) => italian
                ? ["Prendi tutto, ma lasciami vivere.", "Tieni, è tutto quello che ho."]
                : ["Take it all, just let me live.", "Here, it's all I have."],
            (Intent.Gift, true) => ParleyLines.For(Remark.Gift, PanelSettings.Language),
            (Intent.Leave, true) => italian
                ? ["Me ne vado, me ne vado.", "Va bene, non mi hai mai visto."]
                : ["I'm going, I'm going.", "Alright, you never saw me."],
            (Intent.Insult, _) => italian ? ["Vieni a dirmelo in faccia!"] : ["Come say that to my face!"],
            _ => italian
                ? ["Scordatelo!", "Non mi fido di te.", "Vattene tu, finché puoi!"]
                : ["Forget it!", "I don't trust you.", "You leave, while you can!"],
        };
        return lines[Random.Shared.Next(lines.Length)];
    }
}
