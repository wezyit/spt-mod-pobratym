using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Spt.Config;

namespace Pobratym;

[Injectable]
public sealed class ContactList(ConfigStore configStore, CoreConfig coreConfig)
{
    /// <summary>Shows or hides each trader among the chat contacts, following the settings.</summary>
    public void Refresh()
    {
        foreach (var persona in Personas.All)
        {
            coreConfig.Features.ChatbotFeatures.EnabledBots[persona.ContactId] = !configStore.Current.DisabledTraders.Contains(persona.Name);
        }
    }
}
