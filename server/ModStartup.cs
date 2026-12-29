using Microsoft.Extensions.DependencyInjection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Dialogue;

namespace Pobratym;

[Injectable(TypePriority = OnLoadOrder.PostLoad + 1)]
public sealed class ModStartup(ConfigStore configStore, ContactList contacts, ISptLogger<ModStartup> logger) : IOnLoad, IOnDIConstruct
{
    public static Task OnDIConstructAsync(IServiceCollection services, CancellationToken cancellationToken)
    {
        foreach (var persona in Personas.All)
        {
            services.AddTransient<IDialogueChatBot>(provider => ActivatorUtilities.CreateInstance<TraderChatBot>(provider, persona));
        }

        return Task.CompletedTask;
    }

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            configStore.Load();
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] config.json non è leggibile, uso le impostazioni predefinite: {e.Message}");
        }

        contacts.Refresh();
        logger.Info($"[Pobratym] Pronto. AI: {configStore.Current.Provider}, modello {configStore.Current.Model}.");
        return Task.CompletedTask;
    }
}
