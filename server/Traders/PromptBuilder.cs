using System.Text;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;

namespace Pobratym;

[Injectable]
public sealed class PromptBuilder(ProfileHelper profileHelper, TemplateTable templates, LocaleService locales)
{
    private const int MaxQuests = 8;

    public string Build(Persona persona, MongoId sessionId, PlayerLanguage language)
    {
        var text = new StringBuilder();
        text.AppendLine($"Interpreti {persona.Name}, un commerciante di Tarkov, la città russa isolata dalla guerra di Escape from Tarkov.");
        text.AppendLine(persona.Character);
        text.AppendLine();
        text.AppendLine("Stai chattando per messaggi con un mercenario (PMC) tuo cliente.");
        text.AppendLine($"- Rispondi sempre in {language.PromptName}, in 1-4 frasi, come in una chat. Niente elenchi, niente Markdown, niente azioni tra asterischi.");
        text.AppendLine("- Resta sempre nel personaggio. Usa ciò che vi siete detti prima.");
        text.AppendLine("- Da questa chat non puoi consegnare oggetti, fare sconti o assegnare missioni: se te li chiede, rifiuta o rimandalo al negozio, con una scusa da personaggio.");
        text.AppendLine("- Se non conosci un dettaglio del gioco, non inventarlo: resta sul vago.");
        AppendPlayer(text, persona, sessionId, language);
        return text.ToString();
    }

    private void AppendPlayer(StringBuilder text, Persona persona, MongoId sessionId, PlayerLanguage language)
    {
        var pmc = profileHelper.GetPmcProfile(sessionId);
        if (pmc?.Info is null)
        {
            return;
        }

        text.AppendLine();
        text.AppendLine("Cosa sai del cliente:");
        text.AppendLine($"- Si chiama {pmc.Info.Nickname}, fazione {pmc.Info.Side}, livello {pmc.Info.Level}.");

        if (pmc.TradersInfo?.TryGetValue(persona.TraderId, out var relation) == true)
        {
            text.AppendLine(
                FormattableString.Invariant(
                    $"- Livello di fiducia con te: {relation.LoyaltyLevel ?? 1} su 4. Reputazione con te: {relation.Standing ?? 0:0.00} (negativa = ti ha deluso, sopra 0.20 = ti fidi)."
                )
            );
        }

        var names = locales.GetLocaleDb(language.GameLocale);
        var active = new List<string>();
        var finished = 0;
        foreach (var quest in pmc.Quests ?? [])
        {
            if (!templates.Quests.TryGetValue(quest.QId, out var template) || template.TraderId != persona.TraderId)
            {
                continue;
            }

            if (quest.Status == QuestStatusEnum.Success)
            {
                finished++;
            }
            else if (quest.Status is QuestStatusEnum.Started or QuestStatusEnum.AvailableForFinish)
            {
                active.Add(names.GetValueOrDefault($"{quest.QId} name", "senza nome"));
            }
        }

        text.AppendLine($"- Missioni completate per te: {finished}.");
        if (active.Count > 0)
        {
            text.AppendLine($"- Missioni che gli hai affidato e sono ancora in corso: {string.Join(", ", active.Take(MaxQuests))}.");
        }
    }
}
