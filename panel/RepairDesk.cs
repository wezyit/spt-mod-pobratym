using Pobratym.Team;

namespace Pobratym.Panel;

/// <summary>
/// Repairs through the traders of what a character has, without the page: it asks the server for the prices, writes the order and waits for the answer.
/// Prices and wear are the game's own, worked out by the server.
/// </summary>
public sealed class RepairDesk(GameItems items, Catalog catalog)
{
    /// <summary>How long the bench works before it says how it went.</summary>
    public const double WorkSeconds = 4.5;
    private const string RoublesId = "5449016a4bdc2d6f028b456f";

    private readonly StashOrderFile _orders = new(ConfigStore.ModFolder);
    private readonly StashQuotesFile _prices = new(ConfigStore.ModFolder);
    private readonly DeliveryLog _log = new(ConfigStore.ModFolder);
    private DateTime _written, _quotesRead, _asked, _started;
    private bool _looking;

    public string? Profile { get; private set; }
    public Stash? Stash { get; private set; }
    public StashQuotes? Quotes { get; private set; }
    /// <summary>Why there is nothing to show.</summary>
    public string? Problem { get; private set; }
    /// <summary>The order the server has not answered yet.</summary>
    public string? Waiting { get; private set; }
    public bool IsWorking => Waiting is not null && DateTime.UtcNow - _started < TimeSpan.FromSeconds(WorkSeconds);
    /// <summary>The server is off, or has something else to do.</summary>
    public bool IsLate => Quotes is null && _asked != default && DateTime.UtcNow - _asked > TimeSpan.FromSeconds(8);
    public double Roubles => Stash?.Things.Values.Where(thing => thing.Item == RoublesId).Sum(thing => (double)thing.Count) ?? 0;

    public async Task OpenAsync(string profile)
    {
        (Profile, Stash, Quotes, _asked) = (profile, null, null, default);
        await LoadAsync();
    }

    /// <summary>Those who can repair it, the cheapest first.</summary>
    public IReadOnlyList<RepairQuote> OffersFor(string id) => [.. (Quotes?.Things.GetValueOrDefault(id)?.Repairs ?? []).OrderBy(quote => quote.Cost)];

    public string TraderName(string id) => Quotes?.Find(id)?.Name ?? id;

    /// <summary>Null when the order is on its way, or why not.</summary>
    public string? Repair(IReadOnlyList<(string Id, RepairQuote Quote)> jobs)
    {
        if (Profile is null || Waiting is not null || jobs.Count == 0)
        {
            return "Non c'è niente da riparare adesso.";
        }

        if (_orders.Asked() is not null)
        {
            return "C'è già una richiesta per lo stash in attesa del server: aspetta che sia fatta, o annullala dalla pagina Stash.";
        }

        var order = new StashOrder(GameId.New(), Profile, [], [], [.. jobs.Select(job => new StashDeal(job.Id, job.Quote.Trader, true, 1, job.Quote.Cost))]);
        try
        {
            _orders.Ask(order);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"Non riesco a scrivere la richiesta: {e.Message}";
        }

        (Waiting, _started) = (order.Id, DateTime.UtcNow);
        return null;
    }

    public void GiveUp()
    {
        // The server may have just done it: then the log says so, and the profile is read again
        _orders.Forget();
        Waiting = null;
    }

    /// <summary>To call every second. Says whether something changed, and how a repair went.</summary>
    public async Task<(bool Changed, (string Text, bool Ok)? Done)> LookAsync()
    {
        if (_looking || Profile is null)
        {
            return (false, null);
        }

        _looking = true;
        try
        {
            var (changed, worked) = (FollowPrices(), IsWorking);
            if (Waiting is not null && !worked && _log.Load().FirstOrDefault(done => done.Id == Waiting) is { } done)
            {
                (Waiting, Quotes) = (null, null);
                await LoadAsync();
                return (true, (done.Message, done.Ok));
            }

            if (Waiting is null && File.GetLastWriteTimeUtc(PathOf(Profile)) != _written)
            {
                await LoadAsync();
                changed = true;
            }

            // While it waits the page counts the seconds
            return (changed || Waiting is not null, null);
        }
        catch (IOException)
        {
            // Being written
            return (false, null);
        }
        finally
        {
            _looking = false;
        }
    }

    private string PathOf(string profile) => Path.Combine(items.Folder, "user", "profiles", profile + ".json");

    private async Task LoadAsync()
    {
        var profile = Profile!;
        try
        {
            _written = File.GetLastWriteTimeUtc(PathOf(profile));
            Stash = await Task.Run(() => Team.Stash.Load(items.Folder, profile, catalog));
            Problem = null;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            // The server may be writing it: the next look tries again
            _written = default;
            Problem = Stash is null ? $"Non riesco a leggere il profilo: {e.Message}" : null;
        }
    }

    private bool FollowPrices()
    {
        var changed = false;
        var written = _prices.WrittenAt;
        if (written != _quotesRead && _prices.Load() is { } quotes)
        {
            _quotesRead = written;
            // Those from before the last raid know nothing of its wear
            if (quotes.Profile == Profile && DateTimeOffset.Now - quotes.At < TimeSpan.FromMinutes(10) && quotes.At.UtcDateTime >= _written)
            {
                (Quotes, changed) = (quotes, true);
            }
        }

        var old = Quotes is null || DateTimeOffset.Now - Quotes.At > TimeSpan.FromMinutes(5) || Quotes.At.UtcDateTime < _written;
        if (Waiting is null && old && _prices.Asked() != Profile && DateTime.UtcNow - _asked > TimeSpan.FromSeconds(20))
        {
            _prices.Ask(Profile!);
            _asked = DateTime.UtcNow;
        }

        if (Quotes is not null && DateTimeOffset.Now - Quotes.At > TimeSpan.FromMinutes(10) && Waiting is null)
        {
            (Quotes, changed) = (null, true);
        }

        return changed || (Quotes is null && _asked != default && DateTime.UtcNow - _asked is { TotalSeconds: > 8 and < 10 });
    }
}
