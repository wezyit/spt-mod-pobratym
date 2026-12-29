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
        services.AddSingleton<ConfigStore>();
        services.AddSingleton<AiClient>();
        services.AddSingleton<SpeechClient>();
        services.AddSingleton<VoiceClient>();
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
        _ = FollowSettingsAsync(cancellationToken);
        return Task.CompletedTask;
    }

    /// <summary>The control panel is a separate program that writes config.json, even while the server runs.</summary>
    private async Task FollowSettingsAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None);
            try
            {
                if (configStore.ReloadIfChanged())
                {
                    contacts.Refresh();
                    logger.Info($"[Pobratym] Impostazioni aggiornate. AI: {configStore.Current.Provider}, modello {configStore.Current.Model}.");
                }
            }
            catch (Exception e)
            {
                logger.Warning($"[Pobratym] config.json non è leggibile, tengo le impostazioni di prima: {e.Message}");
            }
        }
    }
}
