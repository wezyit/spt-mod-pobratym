using System.Net;
using System.Text.Json;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Generators.Ragfair;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Ragfair;

namespace Pobratym;

/// <summary>
/// The flea market's prices of the real game, from tarkov.dev's free service, in place of the ones SPT comes with. They are written where the server
/// itself looks for them, so the game, the stash page and everything else agree. Only when the player asks for it: it is the only part of the
/// flea market that goes on the internet, and it sends nothing about the player.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class RealPrices(TemplateTable templates, RagfairOfferService offers, RagfairOfferGenerator generator, ISptLogger<RealPrices> logger)
{
    private const string Address = "https://json.tarkov.dev/regular/prices", Name = "prezzi-veri.json";
    private static readonly TimeSpan Fresh = TimeSpan.FromHours(1), Retry = TimeSpan.FromMinutes(10), Oldest = TimeSpan.FromDays(7);
    private static readonly HttpClient Http = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Saved(DateTimeOffset At, Dictionary<string, double> Prices);

    private Dictionary<MongoId, double>? _own;
    private Saved? _applied;
    private DateTimeOffset _tried;
    private readonly string _path = Path.Combine(ConfigStore.ModFolder, Name);

    /// <summary>When the ones in use were read. Null: SPT's own are in use.</summary>
    public DateTimeOffset? Since => _applied?.At;
    /// <summary>Why they are not the latest ones.</summary>
    public string? Problem { get; private set; }

    /// <summary>To call now and then: reads them when it is time, or puts SPT's own back.</summary>
    /// <returns>Whether the prices have changed.</returns>
    public async Task<bool> FollowAsync(bool wanted, CancellationToken cancellationToken)
    {
        if (!wanted)
        {
            Problem = null;
            _tried = default;
            if (_applied is null)
            {
                return false;
            }

            Use(null);
            return true;
        }

        var changed = false;
        if (_applied is null && Read() is { } kept && DateTimeOffset.Now - kept.At < Oldest)
        {
            Use(kept);
            changed = true;
        }

        if (DateTimeOffset.Now - (_applied?.At ?? default) < Fresh || DateTimeOffset.Now - _tried < Retry)
        {
            return changed;
        }

        _tried = DateTimeOffset.Now;
        try
        {
            var prices = await AskAsync(cancellationToken);
            var fresh = new Saved(DateTimeOffset.Now, prices);
            await File.WriteAllTextAsync(_path + ".tmp", JsonSerializer.Serialize(fresh, Json), cancellationToken);
            File.Move(_path + ".tmp", _path, true);
            Use(fresh);
            Problem = null;
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Problem = _applied is null ? "Non riesco a leggere i prezzi del gioco vero: uso quelli di SPT." : "Non riesco ad aggiornare i prezzi del gioco vero: uso gli ultimi letti.";
            logger.Warning($"[Pobratym] {Problem} {e.Message}");
            return changed;
        }
    }

    private static async Task<Dictionary<string, double>> AskAsync(CancellationToken cancellationToken)
    {
        // "regular" is the game with other players: PvE has a flea market of its own
        using var request = new HttpRequestMessage(HttpMethod.Get, Address);
        request.Headers.UserAgent.ParseAdd("flea-prices/1.0");
        using var answer = await Http.SendAsync(request, cancellationToken);
        answer.EnsureSuccessStatusCode();
        return Parse(await answer.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <exception cref="InvalidDataException">There is too little in it to be the whole list.</exception>
    internal static Dictionary<string, double> Parse(string text)
    {
        using var json = JsonDocument.Parse(text);
        var prices = new Dictionary<string, double>();
        if (json.RootElement.ValueKind == JsonValueKind.Object && Inside(Inside(json.RootElement, "data"), "prices") is { } list)
        {
            foreach (var item in list.EnumerateObject())
            {
                if (GameId.IsValid(item.Name) && Inside(item.Value, "RUB") is { } roubles && (Number(roubles, "avg24hPrice") ?? Number(roubles, "lastLowPrice")) is { } price)
                {
                    prices[item.Name] = price;
                }
            }
        }

        return prices.Count >= 500 ? prices : throw new InvalidDataException($"solo {prices.Count} prezzi nella risposta.");

        static JsonElement? Inside(JsonElement? from, string name) => from is { ValueKind: JsonValueKind.Object } all && all.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

        static double? Number(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.GetDouble() is > 0 and < 1e9 and var number ? number : null;
    }

    private Saved? Read()
    {
        try
        {
            return File.Exists(_path) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(_path), Json) is { Prices.Count: > 0 } saved ? saved : null;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
    }

    private void Use(Saved? saved)
    {
        _own ??= new(templates.Prices);
        foreach (var (item, own) in _own)
        {
            templates.Prices[item] = saved?.Prices.GetValueOrDefault(item.ToString()) is > 0 and var real ? real : own;
        }

        _applied = saved;
        // The offers of before have the old prices, and some last an hour. The players' own stay
        var old = offers.GetOffers().Where(offer => offer.IsFakePlayerOffer()).Select(offer => offer.Id).ToList();
        foreach (var offer in old)
        {
            offers.RemoveOfferById(offer);
        }

        generator.GenerateDynamicOffers();
        logger.Info(saved is null ? "[Pobratym] Mercatino: prezzi di SPT." : $"[Pobratym] Mercatino: {saved.Prices.Count} prezzi del gioco vero, letti alle {saved.At:HH:mm}.");
    }
}
