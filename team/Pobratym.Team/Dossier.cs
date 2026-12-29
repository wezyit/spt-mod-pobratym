using System.Text;

namespace Pobratym.Team;

/// <summary>
/// A teammate's personal file. The panel shows it and the player can rewrite it; the AI reads it as that person's past.
/// Every text is free, in any language, and an empty one is simply not known.
/// </summary>
public sealed class Dossier
{
    /// <summary>Who has a long story would make every answer of the AI slower and dearer.</summary>
    private const int MostForTheAi = 2500;

    public string FullName { get; set; } = "";
    /// <summary>As written on the file, such as "14 marzo 1992".</summary>
    public string Born { get; set; } = "";
    public string Birthplace { get; set; } = "";
    public string BloodType { get; set; } = "";
    /// <summary>Such as "1,84 m, 88 kg".</summary>
    public string Build { get; set; } = "";
    /// <summary>Scars, tattoos.</summary>
    public string Marks { get; set; } = "";
    /// <summary>What they do in the team, such as "Assaltatore".</summary>
    public string Role { get; set; } = "";
    public string Family { get; set; } = "";
    public List<DossierEntry> Service { get; set; } = [];
    /// <summary>The criminal record. Empty is a clean one.</summary>
    public List<DossierEntry> Offences { get; set; } = [];
    /// <summary>How they talk and behave: what shapes their answers the most.</summary>
    public string Character { get; set; } = "";
    /// <summary>The commander's handwritten notes.</summary>
    public string Notes { get; set; } = "";
    /// <summary>Name of a picture in the "foto" folder, next to team.json. Null when there is none.</summary>
    public string? Photo { get; set; }

    /// <summary>What the AI gets: the body and the photo say nothing about how someone talks.</summary>
    public string ForTheAi()
    {
        var text = new StringBuilder();
        // The most useful first, in case it has to be cut
        Add("Character", Character);
        Add("Name", FullName);
        Add("Role", Role);
        Add("Born", string.Join(", ", new[] { Born, Birthplace }.Where(part => !string.IsNullOrWhiteSpace(part))));
        Add("Family", Family);
        Add("Service", string.Join("; ", Service.Select(entry => entry.ToString())));
        Add("Criminal record", string.Join("; ", Offences.Select(entry => entry.ToString())));
        Add("Commander's notes", Notes);
        return text.Length > MostForTheAi ? text.ToString(0, MostForTheAi) + "…" : text.ToString().TrimEnd();

        void Add(string title, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                text.Append(title).Append(": ").Append(value.ReplaceLineEndings(" ").Trim()).Append('\n');
            }
        }
    }

    internal static Dossier Mended(Dossier? dossier, string mate)
    {
        // Squads saved before there were files get the ones of the starter squad
        dossier ??= Squad.Starter().Teammates.Concat(StarterScavs.All()).FirstOrDefault(starter => starter.Id == mate)?.Dossier ?? new Dossier();
        dossier.FullName ??= "";
        dossier.Born ??= "";
        dossier.Birthplace ??= "";
        dossier.BloodType ??= "";
        dossier.Build ??= "";
        dossier.Marks ??= "";
        dossier.Role ??= "";
        dossier.Family ??= "";
        dossier.Service = [.. (dossier.Service ?? []).Where(entry => entry is not null)];
        dossier.Offences = [.. (dossier.Offences ?? []).Where(entry => entry is not null)];
        dossier.Character ??= "";
        dossier.Notes ??= "";
        // A picture is always in its own folder: a path would let a shared team.json show any file of the PC
        dossier.Photo = Path.GetFileName(dossier.Photo?.Replace('\\', '/')) is { Length: > 0 } photo ? photo : null;
        return dossier;
    }
}

/// <param name="When">Such as "2014-2018".</param>
public sealed record DossierEntry(string When, string What)
{
    public override string ToString() => string.IsNullOrWhiteSpace(When) ? What : $"{When}: {What}";
}

/// <summary>The people of the starter squad. They are all invented.</summary>
internal static class StarterDossiers
{
    public static Dossier Vuk() => new()
    {
        FullName = "Andrij Kovalenko", Born = "14 marzo 1991", Birthplace = "Zaporižžja, Ucraina", BloodType = "0+",
        Build = "1,84 m, 91 kg", Marks = "Cicatrice sul sopracciglio destro. Lupo tatuato sull'avambraccio.", Role = "Assaltatore",
        Family = "Sposato con Oksana, una figlia di sei anni, Zlata. La nonna materna era serba: il soprannome, \"lupo\", viene da lei.",
        Service =
        [
            new("2009-2012", "Saldatore in acciaieria, poi volontario nell'esercito."),
            new("2012-2019", "Fanteria d'assalto. Promosso sergente due volte, degradato una."),
            new("2019-oggi", "Contractor USEC. Primo a entrare in ogni edificio, di solito senza aspettare l'ordine."),
        ],
        Offences =
        [
            new("2011", "Rissa in un bar, tre feriti. Pena sospesa."),
            new("2018", "Ha colpito un superiore che aveva lasciato indietro un ferito. Congedo anticipato."),
        ],
        Character = "Generoso e rumoroso, si scalda in un attimo e si calma altrettanto in fretta. Non sopporta chi tratta col nemico. Frasi corte, molte battute, parla spesso della figlia.",
        Notes = "Il migliore da avere davanti in un corridoio. Il peggiore da portare a una trattativa.",
    };

    public static Dossier Sokil() => new()
    {
        FullName = "Taras Melnyk", Born = "2 novembre 1984", Birthplace = "Verchovyna, Carpazi, Ucraina", BloodType = "A-",
        Build = "1,78 m, 72 kg", Marks = "Gli manca l'ultima falange del mignolo sinistro, per congelamento.", Role = "Tiratore scelto",
        Family = "Divorziato, un figlio di quindici anni che sente ogni domenica. Il padre faceva il guardaboschi, come lui.",
        Service =
        [
            new("2002-2008", "Squadra giovanile di biathlon, poi guardaboschi."),
            new("2008-2017", "Tiratore scelto, infine istruttore di tiro in montagna."),
            new("2017-oggi", "Contractor USEC, osservazione e tiro a lunga distanza."),
        ],
        Offences = [new("2006", "Bracconaggio: un cervo, in un inverno difficile. Multa pagata.")],
        Character = "Parla poco e piano, pensa prima di rispondere. Ironia asciutta. Preferisce aspettare un'ora che sparare un colpo di troppo, e approva chi risolve le cose a parole.",
        Notes = "Se dice che qualcosa non va, fermarsi. Finora ha sempre avuto ragione.",
    };

    public static Dossier Bereza() => new()
    {
        FullName = "Iryna Bondar", Born = "27 maggio 1995", Birthplace = "Poltava, Ucraina", BloodType = "0-",
        Build = "1,70 m, 63 kg", Marks = "Bruciatura sul dorso della mano destra. Betulla tatuata dietro la spalla.", Role = "Supporto e soccorso",
        Family = "Nubile. Il fratello minore, Danylo, lavorava per una ditta di Tarkov: nessuna notizia da quando la città è stata chiusa.",
        Service =
        [
            new("2014-2018", "Paramedica sulle ambulanze di Poltava."),
            new("2018-2021", "Soccorritrice militare."),
            new("2021-oggi", "Contractor USEC. Ha chiesto lei di essere mandata a Tarkov."),
        ],
        Offences = [new("2017", "Furto di medicinali da un deposito, finiti a un ambulatorio gratuito. Sei mesi, pena sospesa.")],
        Character = "Pratica e diretta, tiene insieme la squadra. Rimprovera chi rischia per niente e cura anche chi ha appena insultato. Chiede del fratello a chiunque sembri conoscere la città.",
        Notes = "Sta cercando il fratello. Tenerne conto quando si sceglie la zona.",
    };
}
