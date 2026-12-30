namespace Pobratym.Team;

/// <summary>Faces and clothes of the starter squads, chosen so that each one is recognised from afar. The panel can change them.</summary>
internal static class StarterLooks
{
    private static readonly Dictionary<string, (string Upper, string Lower, string Head)> All = new()
    {
        // Vuk: red beard, grey hoodie, jeans
        ["50627261747900000000a001"] = ("5e9dcb9c86f7743e20652f25", "5d1f648e86f774301416302b", "5fdb5950f5264a66150d1c6e"),
        // Sokil: older, shaved, green jumper, woodland trousers
        ["50627261747900000000a002"] = ("5d4da10986f77450fc65edc3", "5d1f648a86f7744bcd135841", "619f9e338858a474c8685cc9"),
        // Bereza: brown hair, sand jacket, black trousers
        ["50627261747900000000a003"] = ("6038b24cd6505c1ec64a44a0", "5f5f471bdf4f3100376a815e", "5fdb4139e4ed5b5ea251e4ed"),
        // Kapral: camouflage parka and trousers
        ["50627261747900000000b001"] = ("5fd7910ae3bfcf6cab4c9f55", "5f5f65180bc58666c37e784a", "5cde9ff17d6c8b0474535daa"),
        // Zek: black bomber, scarred
        ["50627261747900000000b002"] = ("61a4a138ba63c0388e056140", "5f5f653179db6e3f0e19b762", "5f68c4c217d579077152a252"),
        // Batya: blue work jacket and rubber boots
        ["50627261747900000000b003"] = ("5df8e65d86f77412672a1e46", "5f5f64f947344c2e4f6c431e", "65749bcce32c4e3f7907bf44"),
        // Dok: yellow raincoat
        ["50627261747900000000b004"] = ("61a49f549128666d8302b5f1", "5df8e79286f7744a122d6836", "65749be133fdc9c0cf06d3c8"),
    };

    public static Outfit Of(string mate) => All.TryGetValue(mate, out var look) ? new Outfit { Upper = look.Upper, Lower = look.Lower, Head = look.Head } : new Outfit();
}

/// <summary>
/// Brings to a squad that is already saved what has changed in the starter ones. Each change is made once, and only where
/// the player has left what we had written.
/// </summary>
internal static class StarterUpdates
{
    public const int Latest = 1;

    public static void Apply(Squad squad)
    {
        if (squad.StarterEdition >= Latest)
        {
            return;
        }

        squad.StarterEdition = Latest;
        foreach (var mate in squad.Teammates.Concat(squad.Scavs))
        {
            // Without a choice the game gave everyone a random face, and too often the same
            var look = StarterLooks.Of(mate.Id);
            mate.Outfit ??= new Outfit();
            mate.Outfit.Upper ??= look.Upper;
            mate.Outfit.Lower ??= look.Lower;
            mate.Outfit.Head ??= look.Head;
        }

        if (squad.Teammates.FirstOrDefault(mate => mate.Id == Squad.OtherStarters[1]) is { } bereza)
        {
            MakeAMan(bereza);
        }
    }

    /// <summary>Bereza was a woman, but the game only has men's bodies.</summary>
    private static void MakeAMan(Teammate mate)
    {
        mate.Voice = mate.Voice == "if_sara" ? "pm_alex" : mate.Voice;
        mate.Nick = mate.Nick == "Bea" ? "Berry" : mate.Nick;
        if (mate.Dossier is not { } dossier)
        {
            return;
        }

        var now = StarterDossiers.Bereza();
        dossier.FullName = dossier.FullName == "Iryna Bondar" ? now.FullName : dossier.FullName;
        dossier.Build = dossier.Build == "1,70 m, 63 kg" ? now.Build : dossier.Build;
        dossier.Family = dossier.Family == now.Family.Replace("Celibe.", "Nubile.") ? now.Family : dossier.Family;
        dossier.Character = dossier.Character == now.Character.Replace("Pratico e diretto", "Pratica e diretta") ? now.Character : dossier.Character;
        dossier.Service = [.. (dossier.Service ?? []).Where(entry => entry is not null).Select(entry => entry.What switch
        {
            "Paramedica sulle ambulanze di Poltava." => entry with { What = now.Service[0].What },
            "Soccorritrice militare." => entry with { What = now.Service[1].What },
            "Contractor USEC. Ha chiesto lei di essere mandata a Tarkov." => entry with { What = now.Service[2].What },
            _ => entry,
        })];
    }
}
