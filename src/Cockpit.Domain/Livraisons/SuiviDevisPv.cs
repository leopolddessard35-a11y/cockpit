using System.Globalization;
using System.Text.RegularExpressions;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Import;

namespace Cockpit.Domain.Livraisons;

/// <summary>Client de l'utilisateur et projet à créer s'il manque (décision A53).</summary>
/// <param name="Alias">Façons de nommer ce client dans le fichier de suivi (mots entiers, sans casse ni accents).</param>
/// <param name="Modules">Modules du projet : leur nom seul désigne ce projet (AMS, PIFI pour ACF).</param>
public sealed record ClientDeclare(string NomClient, string NomProjet, IReadOnlyList<string> Alias, IReadOnlyList<string> Modules);

/// <summary>Les clients AidPortfolio de l'utilisateur, tels qu'il les a énumérés (décisions A37 et A40).</summary>
public static class ClientsDeclares
{
    public static readonly IReadOnlyList<ClientDeclare> Tous =
    [
        new("Action contre la Faim", "ACF", ["ACF", "Action contre la Faim"], ["AMS", "PIFI"]),
        new("Global Antibiotic Research and Development Partnership", "GARDP", ["GARDP"], []),
        new("Institut Européen de Coopération et de Développement", "IECD", ["IECD"], []),
        new("Fondation Hans Wilsdorf", "FHW", ["FHW", "Hans Wilsdorf"], []),
        new("Jakob und Emma Windler-Stiftung", "Windler", ["Windler"], []),
        new("Agronutrition", "Agronutrition", ["Agronutrition"], []),
        new("Reporters sans frontières", "RSF", ["RSF", "Reporters sans frontières"], []),
        new("FAGI", "FAGI", ["FAGI"], []),
    ];
}

/// <summary>Projet déjà présent dans Cockpit, tel que le plan en a besoin pour s'y rattacher.</summary>
public sealed record ProjetPresent(Guid Id, string Nom, string NomClient, IReadOnlyList<string> Modules, IReadOnlyList<string> MotsCles);

/// <summary>Où ira une ligne du fichier : un projet existant, ou un projet à créer (désigné par son nom).</summary>
public sealed record CibleSuivi(Guid? ProjetId, string NomProjet, ClientDeclare? ACreer);

public sealed record DevisSuivi(
    string Numero, string Libelle, decimal? Montant, bool Signe, string Statut, IReadOnlyList<string> Factures, CibleSuivi Cible);

public sealed record PvSuivi(
    string Numero, string Libelle, DateOnly Livraison, DateOnly? Signature, string Statut, string? Module, string? NumeroDevis,
    TypePv Type, CibleSuivi Cible);

/// <summary>Plan d'initialisation : ce qui sera créé, et ce qui est laissé de côté avec la raison.</summary>
public sealed record PlanSuivi(
    IReadOnlyList<ClientDeclare> ProjetsACreer,
    IReadOnlyList<DevisSuivi> Devis,
    IReadOnlyList<PvSuivi> Pv,
    int DevisDejaPresents,
    int PvDejaPresents,
    int DevisAvantLaDate,
    int PvAvantLaDate,
    int DevisAnnulesOuPerdus,
    int PvAnnules,
    int AutresClients,
    DateOnly Depuis,
    int IdSeuil,
    IReadOnlyDictionary<string, IReadOnlyList<string>> DomainesParProjet,
    IReadOnlyDictionary<string, CibleSuivi> Cibles);

/// <summary>
/// Initialisation des devis et des PV depuis le fichier de suivi partagé (feuilles « devis et propositions » et « PV - Chronos »).
/// Seuls les clients de l'utilisateur sont repris, et rien d'avant la date choisie. Aucune écriture ici : le plan se lit, puis s'applique.
/// </summary>
public static partial class SuiviDevisPv
{
    [GeneratedRegex(@"CO-(?<an>\d{4})-(?<n>\d{3,5})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Reference();

    // Numéros de facture : « 26-08-166 », « F-2026-10-204 » (année, mois, rang).
    [GeneratedRegex(@"(?<![\d])(?:F-)?(?<an>\d{2}|\d{4})-(?<mois>0[1-9]|1[0-2])-\d+", RegexOptions.CultureInvariant)]
    private static partial Regex Facture();

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Mot();

    [GeneratedRegex(@"\bsign[eé]s?\b|\bbdc\b|bon de commande", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IndiceSignature();

    [GeneratedRegex(@"\b(mep|production|prod)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotProd();

    /// <summary>Repère les deux feuilles par leurs en-têtes, quel que soit leur ordre dans le classeur.</summary>
    public static (Tableau Devis, Tableau Pv)? Reconnaitre(IEnumerable<Tableau> feuilles)
    {
        Tableau? devis = null, pv = null;
        foreach (var f in feuilles)
        {
            var colonnes = f.Colonnes.Select(c => Texte.Normaliser(c ?? "")).ToList();
            if (colonnes.Contains("organisation") && colonnes.Contains("reference") && colonnes.Contains("statut"))
            {
                devis ??= f;
            }
            else if (colonnes.Any(c => c.StartsWith("chrono pv", StringComparison.Ordinal)) && colonnes.Contains("client") && colonnes.Any(c => c.StartsWith("date de livraison", StringComparison.Ordinal)))
            {
                pv ??= f;
            }
        }

        return devis is not null && pv is not null ? (devis, pv) : null;
    }

    public static PlanSuivi Planifier(
        Tableau devis, Tableau pv, IReadOnlyList<ProjetPresent> projets, DateOnly depuis,
        ISet<string> numerosDevisPresents, ISet<string> numerosPvPresents)
    {
        ArgumentNullException.ThrowIfNull(devis);
        ArgumentNullException.ThrowIfNull(pv);
        ArgumentNullException.ThrowIfNull(projets);

        var cibles = ClientsDeclares.Tous.ToDictionary(c => c, c => Cible(c, projets));
        var lignesDevis = LireDevis(devis);
        var idSeuil = SeuilIdentifiant(lignesDevis, depuis);

        var retenus = new List<DevisSuivi>();
        int dejaD = 0, avantD = 0, annulesD = 0, autres = 0;
        foreach (var l in lignesDevis)
        {
            var client = Rattacher(l.Organisation);
            if (client is null)
            {
                autres++;
                continue;
            }

            if (l.Statut is "annule" or "perdu")
            {
                annulesD++;
                continue;
            }

            if (l.Annee < depuis.Year || (l.Annee == depuis.Year && l.Numero <= idSeuil))
            {
                avantD++;
                continue;
            }

            if (numerosDevisPresents.Contains(l.Reference))
            {
                dejaD++;
                continue;
            }

            var signe = l.Statut is "cloture" or "en cours" || IndiceSignature().IsMatch(l.Commentaires);
            retenus.Add(new DevisSuivi(l.Reference, l.Organisation, l.Montant, signe, l.StatutBrut, l.Factures, cibles[client]));
        }

        var retenusPv = new List<PvSuivi>();
        int dejaP = 0, avantP = 0, annulesP = 0;
        foreach (var l in LirePv(pv))
        {
            var client = Rattacher(l.Client);
            if (client is null)
            {
                autres++;
                continue;
            }

            if (l.Statut == "annule")
            {
                annulesP++;
                continue;
            }

            if (l.Livraison < depuis)
            {
                avantP++;
                continue;
            }

            if (numerosPvPresents.Contains(l.Chrono))
            {
                dejaP++;
                continue;
            }

            var module = client.Modules.FirstOrDefault(m => ContientMots(l.Client, m) || ContientMots(l.Libelle, m));
            var type = MotProd().IsMatch(l.Libelle) ? TypePv.Mep : TypePv.Recette;

            var numeroDevis = Reference().Match(l.Libelle) is { Success: true } m1 ? $"CO-{m1.Groups["an"].Value}-{m1.Groups["n"].Value}" : null;
            retenusPv.Add(new PvSuivi(l.Chrono, l.Libelle, l.Livraison, l.Signature, l.Statut, module, numeroDevis, type, cibles[client]));
        }

        // Les adresses de la colonne « Email » des PV disent quels domaines sont ceux de chaque client, quelle que soit la date.
        var domaines = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var l in LirePv(pv, tousLesPv: true))
        {
            if (Rattacher(l.Client) is { } c)
            {
                var liste = domaines.TryGetValue(c.NomProjet, out var existante) ? existante : domaines[c.NomProjet] = [];
                liste.AddRange(l.Domaines.Where(d => !liste.Contains(d)));
            }
        }

        // Un domaine cité chez plusieurs de vos clients est le vôtre (collègues en copie) ou un prestataire commun : jamais celui d'un client.
        foreach (var partage in domaines.SelectMany(x => x.Value.Distinct()).GroupBy(d => d).Where(g => g.Count() > 1).Select(g => g.Key).ToList())
        {
            foreach (var liste in domaines.Values)
            {
                liste.Remove(partage);
            }
        }

        var acreer = retenus.Select(d => d.Cible).Concat(retenusPv.Select(p => p.Cible))
            .Where(c => c.ACreer is not null).Select(c => c.ACreer!).Distinct().ToList();
        return new PlanSuivi(acreer, retenus, retenusPv, dejaD, dejaP, avantD, avantP, annulesD, annulesP, autres, depuis, idSeuil,
            domaines.ToDictionary(x => x.Key, x => (IReadOnlyList<string>)x.Value),
            cibles.ToDictionary(x => x.Key.NomProjet, x => x.Value));
    }

    // ---------------------------------------------------------------- lecture des feuilles

    private sealed record LigneDevis(int Annee, int Numero, string Reference, string Organisation, string Commentaires, decimal? Montant, string Statut, string StatutBrut, IReadOnlyList<string> Factures);

    private sealed record LignePv(string Chrono, string Client, DateOnly Livraison, DateOnly? Signature, string Libelle, string Statut, IReadOnlyList<string> Domaines);

    private static int Colonne(Tableau t, Func<string, bool> predicat)
    {
        for (var i = 0; i < t.Colonnes.Count; i++)
        {
            if (predicat(Texte.Normaliser(t.Colonnes[i] ?? "")))
            {
                return i;
            }
        }

        return -1;
    }

    private static string Cellule(IReadOnlyList<string> ligne, int i) => i >= 0 && i < ligne.Count ? (ligne[i] ?? "").Trim() : "";

    private static List<LigneDevis> LireDevis(Tableau t)
    {
        int org = Colonne(t, c => c == "organisation"), reference = Colonne(t, c => c == "reference"),
            comm = Colonne(t, c => c.StartsWith("commentaire", StringComparison.Ordinal)), montant = Colonne(t, c => c.StartsWith("montant", StringComparison.Ordinal)),
            statut = Colonne(t, c => c == "statut");
        var factures = Enumerable.Range(0, t.Colonnes.Count).Where(i => Texte.Normaliser(t.Colonnes[i] ?? "").Contains("facture", StringComparison.Ordinal)).ToList();
        var lignes = new List<LigneDevis>();
        foreach (var l in t.Lignes)
        {
            if (Reference().Match(Cellule(l, reference)) is not { Success: true } m || Cellule(l, org).Length == 0)
            {
                continue;
            }

            var brut = Cellule(l, statut);
            lignes.Add(new LigneDevis(
                int.Parse(m.Groups["an"].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture),
                m.Value.ToUpperInvariant(),
                Cellule(l, org),
                Cellule(l, comm),
                decimal.TryParse(Cellule(l, montant), NumberStyles.Number, CultureInfo.InvariantCulture, out var mt) ? mt : null,
                Texte.Normaliser(brut),
                brut,
                factures.Select(i => Cellule(l, i)).Where(f => f.Length > 0).ToList()));
        }

        return lignes;
    }

    private static List<LignePv> LirePv(Tableau t, bool tousLesPv = false)
    {
        int chrono = Colonne(t, c => c.StartsWith("chrono pv", StringComparison.Ordinal)), client = Colonne(t, c => c == "client"),
            livraison = Colonne(t, c => c.StartsWith("date de livraison", StringComparison.Ordinal)),
            signature = Colonne(t, c => c.StartsWith("date de signature", StringComparison.Ordinal)),
            libelle = Colonne(t, c => c.StartsWith("fin de vabf", StringComparison.Ordinal)), statut = Colonne(t, c => c == "statut"),
            email = Colonne(t, c => c == "email");
        var lignes = new List<LignePv>();
        foreach (var l in t.Lignes)
        {
            var numero = Cellule(l, chrono);
            var domaines = DomainesClients.Extraire(Cellule(l, email));
            if (tousLesPv && Cellule(l, client).Length > 0)
            {
                lignes.Add(new LignePv(numero, Cellule(l, client), default, null, "", "", domaines));
                continue;
            }

            if (numero.Length == 0 || !DateOnly.TryParse(Cellule(l, livraison), CultureInfo.InvariantCulture, out var date))
            {
                continue;
            }

            lignes.Add(new LignePv(numero, Cellule(l, client), date,
                DateOnly.TryParse(Cellule(l, signature), CultureInfo.InvariantCulture, out var sig) ? sig : null,
                Cellule(l, libelle) is { Length: > 0 } lib ? lib : $"Livraison du {date:dd/MM/yyyy}",
                Texte.Normaliser(Cellule(l, statut)), domaines));
        }

        return lignes;
    }

    // ---------------------------------------------------------------- date et rattachement

    /// <summary>
    /// Les devis ne portent pas de date. Pour ceux de l'année de départ, le numéro fait foi : on retient le plus grand numéro
    /// dont une facture est antérieure à la date de départ (tous clients confondus) ; tout numéro supérieur est postérieur.
    /// </summary>
    private static int SeuilIdentifiant(List<LigneDevis> devis, DateOnly depuis)
    {
        var seuil = 0;
        foreach (var d in devis.Where(d => d.Annee == depuis.Year))
        {
            foreach (var f in d.Factures)
            {
                if (Facture().Match(f) is { Success: true } m)
                {
                    var an = int.Parse(m.Groups["an"].Value, CultureInfo.InvariantCulture);
                    an = an < 100 ? 2000 + an : an;
                    var fin = new DateOnly(an, int.Parse(m.Groups["mois"].Value, CultureInfo.InvariantCulture), 1).AddMonths(1);
                    if (fin <= depuis)
                    {
                        seuil = Math.Max(seuil, d.Numero);
                    }
                }
            }
        }

        return seuil;
    }

    private static bool ContientMots(string texte, string mots)
    {
        var a = Mot().Matches(Texte.Normaliser(texte)).Select(m => m.Value).ToList();
        var b = Mot().Matches(Texte.Normaliser(mots)).Select(m => m.Value).ToList();
        if (b.Count == 0 || a.Count < b.Count)
        {
            return false;
        }

        for (var i = 0; i <= a.Count - b.Count; i++)
        {
            if (a.Skip(i).Take(b.Count).SequenceEqual(b))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Le client de l'utilisateur que désigne un texte ; <c>null</c> s'il n'en désigne aucun ou plusieurs.</summary>
    private static ClientDeclare? Rattacher(string texte)
    {
        var parNom = ClientsDeclares.Tous.Where(c => c.Alias.Any(a => ContientMots(texte, a))).ToList();
        if (parNom.Count == 1)
        {
            return parNom[0];
        }

        if (parNom.Count > 1)
        {
            return null;
        }

        var parModule = ClientsDeclares.Tous.Where(c => c.Modules.Any(m => ContientMots(texte, m))).ToList();
        return parModule.Count == 1 ? parModule[0] : null;
    }

    private static CibleSuivi Cible(ClientDeclare client, IReadOnlyList<ProjetPresent> projets)
    {
        foreach (var p in projets)
        {
            var noms = new[] { p.Nom, p.NomClient }.Concat(p.MotsCles);
            if (client.Alias.Any(a => noms.Any(n => ContientMots(n, a))))
            {
                return new CibleSuivi(p.Id, p.Nom, null);
            }
        }

        return new CibleSuivi(null, client.NomProjet, client);
    }
}

/// <summary>Ce qu'une initialisation a créé, pour pouvoir la défaire d'un coup (décision A53).</summary>
public sealed record CreationSuivi(string TypeEntite, Guid Id);

public sealed record InitialisationSuivi : IEntite
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required DateTimeOffset Date { get; init; }
    public required string Fichier { get; init; }
    public IReadOnlyList<CreationSuivi> Creations { get; init; } = [];
    public bool Annulee { get; init; }
}
