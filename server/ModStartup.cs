using Microsoft.Extensions.DependencyInjection;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Dialogue;

namespace Pobratym;

[Injectable(TypePriority = OnLoadOrder.PostLoad + 1)]
public sealed class ModStartup(ConfigStore configStore, ContactList contacts, ModelMemory memory, NpcSpeaker speaker, OpenMaps maps, RaidPopulation population, ISptLogger<ModStartup> logger) : IOnLoad, IOnDIConstruct
{
    private bool _off;

    public static Task OnDIConstructAsync(IServiceCollection services, CancellationToken cancellationToken)
    {
        services.AddSingleton<ConfigStore>();
        services.AddSingleton<AiClient>();
        services.AddSingleton<SpeechClient>();
        services.AddSingleton<VoiceClient>();
        services.AddSingleton<NpcSpeaker>();
        services.AddSingleton<ModelMemory>();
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
            // Before the settings, which are written if they aren't there: it tells an update from a new installation
            SquadProfiles.Difficulty.Prepare();
            logger.Info($"[Pobratym] Livello di difficoltà: {SquadProfiles.Difficulty.Current.Name}.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.Error($"[Pobratym] {DifficultyFile.Name} non si può scrivere: {e.Message}");
        }

        try
        {
            configStore.Load();
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] config.json non è leggibile, uso le impostazioni predefinite: {e.Message}");
        }

        FollowMaps();
        try
        {
            population.Start();
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] Non posso scegliere chi c'è in raid, resta come nel gioco: {e.Message}", e);
        }

        speaker.Failed += problem => logger.Warning($"[Pobratym] Voci online: {problem} Per un po' uso le voci sul PC.");

        // Whoever starts SPT again wants to play with the mod
        Power.TurnOn();
        contacts.Refresh();
        logger.Info($"[Pobratym] Pronto. AI: {configStore.Current.Provider}, modello {configStore.Current.Model}.");
        _ = FollowSettingsAsync(cancellationToken);
        return Task.CompletedTask;
    }

    /// <summary>The control panel is a separate program that writes config.json, even while the server runs.</summary>
    private async Task FollowSettingsAsync(CancellationToken cancellationToken)
    {
        ServerMemory? told = null;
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

            FollowMaps();
            try
            {
                told = await FollowPowerAsync(told);
            }
            catch (Exception e)
            {
                logger.Warning($"[Pobratym] Memoria: {e.Message}");
            }
        }
    }

    /// <summary>The game reads the maps when it starts and after each raid.</summary>
    private void FollowMaps()
    {
        try
        {
            if (maps.Apply(SquadProfiles.Difficulty.Current.Maps) is { } done)
            {
                logger.Info($"[Pobratym] {done}");
            }
        }
        catch (Exception e)
        {
            logger.Warning($"[Pobratym] Mappe: {e.Message}");
        }
    }

    /// <summary>Frees the models when the player turns Pobratym off, and tells the panel what is in memory.</summary>
    private async Task<ServerMemory> FollowPowerAsync(ServerMemory? told)
    {
        var now = memory.Measure();
        if (Power.Off && (now.Models.Count > 0 || told is null || !_off))
        {
            await memory.FreeAsync();
            now = memory.Measure();
            logger.Info("[Pobratym] Spento: modelli tolti dalla memoria.");
        }
        else if (!Power.Off && _off)
        {
            logger.Info("[Pobratym] Riacceso: i modelli si ricaricano quando servono.");
        }

        _off = Power.Off;
        if (told is null || !told.Models.SequenceEqual(now.Models) || Math.Abs(told.Bytes - now.Bytes) > 10_000_000)
        {
            Power.Write(now);
            return now;
        }

        return told;
    }
}
