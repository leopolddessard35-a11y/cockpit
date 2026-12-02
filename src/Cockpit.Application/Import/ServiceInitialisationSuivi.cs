using System.Globalization;
using Cockpit.Application.Evenements;
using Cockpit.Application.Ports;
using Cockpit.Domain.Commun;
using Cockpit.Domain.Import;
using Cockpit.Domain.Livraisons;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Sante;

namespace Cockpit.Application.Import;

// Miroir C# du contrat de l'interface (ui/src/pont/contrat.ts).

public sealed record ProjetSuiviVue(string Projet, bool ACreer, int Devis, int DevisSignes, int Pv);

public sealed record ApercuSuiviVue(
    string Fichier, string Depuis, IReadOnlyList<ProjetSuiviVue> Projets, int Devis, int Pv,
    int DejaPresents, int AvantLaDate, int Annules, int AutresClients, int Domaines, string Message);

public sealed record ResultatSuiviVue(string Message, int Devis, int Pv, int ProjetsCrees);

/// <summary>
/// Initialisation des devis et des PV depuis le fichier de suivi partagé (décision A53) : on lit, on montre ce qui sera repris
/// (projets à créer compris), puis on applique d'un coup, annulable. Rien n'est envoyé ni modifié dans le fichier.
/// </summary>
public sealed class ServiceInitialisationSuivi(IEntrepot entrepot, ILecteurClasseur lecteur, IHorloge horloge, BusEvenements bus)
{
    private byte[]? _octets;
    private string _nom = "";

    /// <summary>Date de départ proposée : août 2024, comme demandé.</summary>
    public static readonly DateOnly DepuisParDefaut = new(2024, 8, 1);

    public ApercuSuiviVue Analyser(string nomFichier, byte[] octets, DateOnly depuis)
    {
        ArgumentNullException.ThrowIfNull(octets);
        var plan = Planifier(octets, depuis);
        _octets = octets;
        _nom = nomFichier;
        return Apercu(nomFichier, plan, DomainesNouveaux(plan).Count, !(entrepot.Lire<Profil>(Profil.IdUnique)?.Adresses.Count > 0));
    }

    public ResultatSuiviVue Appliquer(DateOnly depuis)
    {
        var octets = _octets ?? throw new InvalidOperationException("Aucun fichier de suivi n'est chargé. Choisir de nouveau le fichier.");
        var resultat = new ResultatSuiviVue("", 0, 0, 0);
        entrepot.EnTransaction(() =>
        {
            var plan = Planifier(octets, depuis);
            var creations = new List<CreationSuivi>();
            var clients = entrepot.Lister<Client>().ToList();
            var projetParNom = new Dictionary<string, Guid>(StringComparer.Ordinal);
            var crees = 0;

            foreach (var a in plan.ProjetsACreer)
            {
                var client = clients.FirstOrDefault(c => string.Equals(Texte.Normaliser(c.Nom), Texte.Normaliser(a.NomClient), StringComparison.Ordinal));
                if (client is null)
                {
                    client = new Client { Nom = a.NomClient };
                    entrepot.Enregistrer(client);
                    creations.Add(new CreationSuivi(nameof(Client), client.Id));
                    clients.Add(client);
                }

                var projet = new Projet { Nom = a.NomProjet, ClientId = client.Id, Modules = a.Modules };
                entrepot.Enregistrer(projet);
                creations.Add(new CreationSuivi(nameof(Projet), projet.Id));
                projetParNom[a.NomProjet] = projet.Id;
                crees++;
            }

            Guid Projet(CibleSuivi c) => c.ProjetId ?? projetParNom[c.NomProjet];

            // Domaines de messagerie des clients, lus dans la colonne « Email » des PV : c'est ce qui fait reconnaître leurs mails.
            var ajoutes = 0;
            foreach (var (nomProjet, domaines) in DomainesNouveaux(plan).GroupBy(d => d.Projet).ToDictionary(g => g.Key, g => g.Select(x => x.Domaine).ToList()))
            {
                var cible = plan.Cibles[nomProjet];
                var projetId = cible.ProjetId ?? (projetParNom.TryGetValue(nomProjet, out var cree) ? cree : (Guid?)null);
                if (projetId is { } pid && entrepot.Lire<Projet>(pid) is { } projetCible && entrepot.Lire<Client>(projetCible.ClientId) is { } client)
                {
                    entrepot.Enregistrer(client with { Domaines = [.. client.Domaines, .. domaines.Where(d => !client.Domaines.Contains(d, StringComparer.OrdinalIgnoreCase))] });
                    ajoutes += domaines.Count;
                }
            }

            // Devis : un avenant de nature « devis » par ligne, retrouvable par son numéro.
            var devisParNumero = new Dictionary<(Guid, string), Avenant>();
            foreach (var existant in entrepot.Lister<Projet>().SelectMany(p => entrepot.ListerParProjet<Avenant>(p.Id)).Where(a => a.Numero is not null))
            {
                devisParNumero[(existant.ProjetId, existant.Numero!)] = existant;
            }

            foreach (var d in plan.Devis)
            {
                var avenant = new Avenant
                {
                    Nature = NatureAvenant.Devis,
                    ProjetId = Projet(d.Cible),
                    Libelle = d.Libelle,
                    Numero = d.Numero,
                    MontantEuros = d.Montant,
                    Signe = d.Signe,
                };
                entrepot.Enregistrer(avenant);
                creations.Add(new CreationSuivi(nameof(Avenant), avenant.Id));
                devisParNumero[(avenant.ProjetId, d.Numero)] = avenant;
            }

            var aujourdhui = horloge.Aujourdhui;
            var infosDevis = plan.Devis.ToDictionary(d => d.Numero);
            foreach (var p in plan.Pv)
            {
                var projetId = Projet(p.Cible);
                Avenant? devis = p.NumeroDevis is { } n && devisParNumero.TryGetValue((projetId, n), out var dv) ? dv : null;
                var envoye = p.Statut is "envoye" or "signe";
                var signe = p.Statut == "signe";
                DateOnly? signeLe = signe ? p.Signature ?? p.Livraison : null;
                DateOnly? facturation = null;
                if (signeLe is { } sl)
                {
                    var facture = p.NumeroDevis is { } nd && infosDevis.TryGetValue(nd, out var info)
                        && (info.Factures.Count > 0 || Texte.Normaliser(info.Statut) == "cloture");
                    var ancien = sl.AddDays(60) < aujourdhui && devis is null;
                    if (facture || ancien)
                    {
                        facturation = sl;
                    }
                }

                var jalon = new Jalon
                {
                    ProjetId = projetId,
                    Libelle = p.Libelle,
                    Date = p.Livraison,
                    Type = TypeEcheance.Livraison,
                    Atteint = true,
                    Module = p.Module,
                    TypePv = p.Type,
                    DevisId = devis?.Id,
                    PvNumero = p.Numero,
                    PvEnvoyeLe = envoye ? p.Livraison : null,
                    PvSigneLe = signeLe,
                    FacturationDemandeeLe = facturation,
                };
                entrepot.Enregistrer(jalon);
                creations.Add(new CreationSuivi(nameof(Jalon), jalon.Id));
            }

            entrepot.Enregistrer(new InitialisationSuivi { Date = horloge.Maintenant, Fichier = _nom, Creations = creations });
            resultat = new ResultatSuiviVue(
                $"Initialisation faite : {plan.Devis.Count} {Formats.Accorder(plan.Devis.Count, "devis", "devis")}, {plan.Pv.Count} PV" +
                (crees > 0 ? $", {crees} {Formats.Accorder(crees, "projet créé", "projets créés")}" : "") +
                (ajoutes > 0 ? $", {ajoutes} {Formats.Accorder(ajoutes, "domaine appris", "domaines appris")}" : "") + ". Annulable d'un geste.",
                plan.Devis.Count, plan.Pv.Count, crees);
        });

        bus.Publier(new DonneesProjetModifiees(null));
        return resultat;
    }

    /// <summary>Domaines à ajouter aux clients existants (ou à créer) : ni publics, ni les vôtres, ni déjà portés par un client.</summary>
    private List<(string Projet, string Domaine)> DomainesNouveaux(Domain.Livraisons.PlanSuivi plan)
    {
        var internes = (entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil()).Adresses.Select(a => new Adresse("", a).Domaine).ToHashSet();
        if (internes.Count == 0)
        {
            return [];   // sans vos adresses, on ne sait pas quel domaine est le vôtre : on n'apprend rien (voir le message de l'aperçu)
        }

        var clients = entrepot.Lister<Client>().ToList();
        var pris = clients.SelectMany(c => c.Domaines).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nouveaux = new List<(string, string)>();
        foreach (var (projet, domaines) in plan.DomainesParProjet)
        {
            var cible = plan.Cibles[projet];
            if (cible.ProjetId is null && !plan.ProjetsACreer.Any(a => a.NomProjet == projet))
            {
                continue;   // projet absent et sans devis ni PV à reprendre : on ne le crée pas pour ses seuls domaines
            }

            foreach (var d in domaines.Where(d => DomainesClients.EstApprenable(d, internes) && !pris.Contains(d)))
            {
                nouveaux.Add((projet, d));
                pris.Add(d);
            }
        }

        return nouveaux;
    }

    /// <summary>Retire tout ce que la dernière initialisation a créé (suppression logique, récupérable 30 jours).</summary>
    public ResultatTraitement AnnulerDerniere()
    {
        var retires = 0;
        entrepot.EnTransaction(() =>
        {
            var derniere = entrepot.Lister<InitialisationSuivi>().Where(i => !i.Annulee).OrderByDescending(i => i.Date).FirstOrDefault();
            if (derniere is null)
            {
                return;
            }

            foreach (var c in derniere.Creations.AsEnumerable().Reverse())
            {
                retires += Retirer(c) ? 1 : 0;
            }

            entrepot.Enregistrer(derniere with { Annulee = true });
        });

        if (retires > 0)
        {
            bus.Publier(new DonneesProjetModifiees(null));
        }

        return new ResultatTraitement(Guid.Empty, retires == 0
            ? "Aucune initialisation à annuler."
            : $"Initialisation annulée : {retires} {Formats.Accorder(retires, "élément retiré", "éléments retirés")}.");
    }

    private bool Retirer(CreationSuivi c)
    {
        switch (c.TypeEntite)
        {
            case nameof(Jalon): return Supprimer<Jalon>(c.Id);
            case nameof(Avenant): return Supprimer<Avenant>(c.Id);
            case nameof(Projet): return Supprimer<Projet>(c.Id);
            case nameof(Client): return Supprimer<Client>(c.Id);
            default: return false;
        }
    }

    private bool Supprimer<T>(Guid id) where T : class, IEntite
    {
        if (entrepot.Lire<T>(id) is null)
        {
            return false;
        }

        entrepot.Supprimer<T>(id);
        return true;
    }

    private Domain.Livraisons.PlanSuivi Planifier(byte[] octets, DateOnly depuis)
    {
        IReadOnlyList<Tableau> feuilles;
        try
        {
            feuilles = lecteur.LireFeuilles(octets);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new InvalidOperationException("Ce fichier n'a pas pu être lu : ce n'est pas un classeur Excel (.xlsx) lisible. Le fichier est resté intact.", e);
        }

        var reconnues = SuiviDevisPv.Reconnaitre(feuilles)
            ?? throw new InvalidOperationException(
                "Ce classeur n'est pas le fichier de suivi attendu : il lui faut une feuille « devis et propositions » (colonnes Organisation, Référence, Statut) " +
                "et une feuille « PV - Chronos » (colonnes Chrono PV, Client, Date de livraison). Choisir le bon fichier.");

        var clients = entrepot.Lister<Client>().ToDictionary(c => c.Id);
        var projets = entrepot.Lister<Projet>().Where(p => p.Statut == StatutProjet.Actif).ToList();
        var presents = projets.Select(p => new ProjetPresent(p.Id, p.Nom, clients.TryGetValue(p.ClientId, out var c) ? c.Nom : "", p.Modules, p.MotsCles)).ToList();
        var avenants = projets.SelectMany(p => entrepot.ListerParProjet<Avenant>(p.Id)).Where(a => a.Numero is not null).Select(a => a.Numero!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pv = projets.SelectMany(p => entrepot.ListerParProjet<Jalon>(p.Id)).Where(j => j.PvNumero is not null).Select(j => j.PvNumero!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return SuiviDevisPv.Planifier(reconnues.Devis, reconnues.Pv, presents, depuis, avenants, pv);
    }

    private static ApercuSuiviVue Apercu(string fichier, Domain.Livraisons.PlanSuivi plan, int domaines, bool sansAdresses)
    {
        var noms = plan.Devis.Select(d => d.Cible).Concat(plan.Pv.Select(p => p.Cible)).Select(c => c.NomProjet).Distinct().OrderBy(n => n, StringComparer.CurrentCulture);
        var lignes = noms.Select(n => new ProjetSuiviVue(
            n,
            plan.ProjetsACreer.Any(a => a.NomProjet == n),
            plan.Devis.Count(d => d.Cible.NomProjet == n),
            plan.Devis.Count(d => d.Cible.NomProjet == n && d.Signe),
            plan.Pv.Count(p => p.Cible.NomProjet == n))).ToList();
        var avant = plan.DevisAvantLaDate + plan.PvAvantLaDate;
        var present = plan.DevisDejaPresents + plan.PvDejaPresents;
        var message = lignes.Count == 0 && domaines == 0
            ? $"Rien à reprendre depuis le {plan.Depuis:dd/MM/yyyy} pour vos clients" + (present > 0 ? " : tout est déjà dans Cockpit." : ".")
            : $"{plan.Devis.Count} {Formats.Accorder(plan.Devis.Count, "devis", "devis")} et {plan.Pv.Count} PV à reprendre pour {lignes.Count} {Formats.Accorder(lignes.Count, "projet", "projets")}" +
              (plan.ProjetsACreer.Count > 0 ? $", dont {plan.ProjetsACreer.Count} à créer ({string.Join(", ", plan.ProjetsACreer.Select(a => a.NomProjet))})" : "") + ".";
        return new ApercuSuiviVue(fichier, plan.Depuis.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), lignes, plan.Devis.Count, plan.Pv.Count,
            present, avant, plan.DevisAnnulesOuPerdus + plan.PvAnnules, plan.AutresClients, domaines,
            message + (sansAdresses ? " Aucun domaine de messagerie ne sera appris tant que vos adresses ne sont pas renseignées (Réglages > Profil) : sans elles, votre propre domaine pourrait être pris pour celui d'un client." : "") + (domaines > 0 ? $" {domaines} {Formats.Accorder(domaines, "domaine de messagerie sera appris", "domaines de messagerie seront appris")} pour reconnaître les mails de vos clients." : ""));
    }
}
