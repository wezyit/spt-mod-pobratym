using System.Diagnostics;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils;

namespace Pobratym;

/// <summary>Saves the items the server really has for the panel. It runs last, when the other mods have added theirs.</summary>
[Injectable(TypePriority = int.MaxValue)]
public sealed class CatalogWriter(TemplateTable templates, GlobalTable globals, LocaleService locales, JsonUtil json, ISptLogger<CatalogWriter> logger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var watch = Stopwatch.StartNew();
            Catalog.Save(
                ConfigStore.ModFolder,
                json.Serialize(templates.Items)!,
                json.Serialize(globals.ItemPresets)!,
                json.Serialize(templates.Handbook)!,
                json.Serialize(templates.Customization)!,
                new[] { "it", "en" }.ToDictionary(language => language, language => locales.GetLocaleDb(language)));
            logger.Info($"[Pobratym] Elenco di {templates.Items.Count} oggetti salvato per il pannello in {watch.ElapsedMilliseconds} ms.");
        }
        catch (Exception e)
        {
            // The game works the same: the panel uses the last list, or the one in SPT_Data
            logger.Warning($"[Pobratym] Non ho potuto salvare l'elenco degli oggetti per il pannello: {e.Message}");
        }

        return Task.CompletedTask;
    }
}
