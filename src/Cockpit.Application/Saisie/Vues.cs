using System.Globalization;
using Cockpit.Application.Import;
using Cockpit.Application.Ports;
using Cockpit.Application.TableauDeBord;
using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Commun;
using Cockpit.Domain.Import;
using Cockpit.Domain.Livraisons;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Sante;

namespace Cockpit.Application.Saisie;

// Miroir C# du contrat de l'interface (ui/src/pont/contrat.ts) pour la fiche projet et les réglages.

public sealed record SeuilsVue(int SeuilAlerte, int SeuilCritique, int JoursEcheanceProche, bool TachesEnRetard);

public sealed record JalonSaisiVue(
    string Id, string Libelle, string Date, string Type, bool Atteint, string? Module,
    bool Livrable, string? TypePv, string? TypePvChoisi, bool SansPv, bool Facturable, string? DevisId, string? DevisLibelle,
    string? PvEnvoyeLe, string? PvSigneLe, string? PvNumero, string? FacturationDemandeeLe, string EtatLivraison);

public sealed record LotVue(string Id, string Libelle, decimal Prevu, decimal Consomme, decimal ResteAFaire, string MajLe, string? Module, string Etape, string? Etiquette, int TicketsOuverts);

public sealed record AvenantVue(string Id, string Libelle, decimal Jours, bool Signe, string Nature, string? Numero, string? DateDevis, decimal? MontantEuros);

public sealed record TacheVue(string Id, string Titre, string? Echeance, string Priorite, bool Faite, string? Reference, string? Statut, string? Module);

public sealed record FicheProjetVue(
    string Id,
    string Nom,
    string ClientId,
    string Methode,
    string Mode,
    IReadOnlyList<string> Modules,
    string Statut,
    decimal BudgetInitial,
    IReadOnlyList<string> MotsCles,
    string? LienClaude,
    SeuilsVue Seuils,
    ProjetResumeVue Resume,
    IReadOnlyList<JalonSaisiVue> Jalons,
    IReadOnlyList<LotVue> Lots,
    IReadOnlyList<AvenantVue> Avenants,
    IReadOnlyList<TacheVue> Taches,
    IReadOnlyList<EchangeVue> Echanges);

public sealed record ClientVue(string Id, string Nom, IReadOnlyList<string> Domaines, int Poids, int DelaiRelance, int Projets);

public sealed record RegleVue(string Id, string Type, string Valeur, string ProjetId, string Projet, string Libelle);

public sealed record ImportVue(string Id, string Date, string NomFichier, string CompteRendu, bool Annule, bool Annulable);

public sealed record AbsenceVue(string Id, string Debut, string Fin, string Type, bool DebutApresMidi, bool FinMidi, string Libelle);

public sealed record ReglagesVue(string Nom, IReadOnlyList<string> Adresses, bool LundiPentecoteTravaille, bool FeriesAlsaceMoselle, IReadOnlyList<AbsenceVue> Absences, string NomFacturation);

public sealed record ProjetListeVue(string Id, string Nom, string Client, string Statut, string Mode);

public sealed record MethodeVue(string Nom, bool Disponible, string Precision);

public sealed record ReferentielVue(
    IReadOnlyList<ProjetListeVue> Projets,
    IReadOnlyList<ClientVue> Clients,
    IReadOnlyList<RegleVue> Regles,
    IReadOnlyList<ImportVue> Imports,
    ReglagesVue Reglages,
    IReadOnlyList<MethodeVue> Methodes);

public sealed record ResultatRechercheVue(string Id, string ProjetId, string Projet, string Titre, string Extrait, string? Date);

/// <summary>Vues de lecture des écrans de saisie : fiche projet, réglages, recherche plein texte.</summary>
public sealed class ServiceVues(IEntrepot entrepot, IHorloge horloge, ServiceTableauDeBord tableauDeBord)
{
    private static readonly StringComparer Alphabetique = StringComparer.Create(CultureInfo.GetCultureInfo("fr-FR"), ignoreCase: true);

    public FicheProjetVue Fiche(Guid projetId)
    {
        var projet = entrepot.Lire<Projet>(projetId)
            ?? throw new SaisieInvalideException("Ce projet n'existe plus. Revenir au tableau de bord.");
        var resume = tableauDeBord.Construire(projet.Id).Projets.First(p => p.Id == projet.Id.ToString());
        var aujourdhui = horloge.Aujourdhui;
        var avenants = entrepot.ListerParProjet<Avenant>(projetId);

        return new FicheProjetVue(
            projet.Id.ToString(),
            projet.Nom,
            projet.ClientId.ToString(),
            projet.Methode,
            Mode(projet.Mode),
            projet.Modules,
            Statut(projet.Statut),
            projet.BudgetInitial,
            projet.MotsCles,
            projet.LienClaude,
            new SeuilsVue(Formats.Pourcentage(projet.Seuils.BudgetAlerte), Formats.Pourcentage(projet.Seuils.BudgetCritique),
                projet.Seuils.JoursEcheanceProche, projet.Seuils.TachesEnRetard),
            resume,
            entrepot.ListerParProjet<Jalon>(projetId).OrderBy(j => j.Date)
                .Select(j => VueJalon(j, aujourdhui, avenants)).ToList(),
            entrepot.ListerParProjet<LigneBudgetaire>(projetId).OrderBy(l => l.Libelle, Alphabetique)
                .Select(l => new LotVue(l.Id.ToString(), l.Libelle, l.Prevu, l.Consomme, l.ResteAFaire, Iso(l.MajLe), l.Module, ServiceSaisie.IdEtape(l.Etape), l.Etiquette,
                    l.Etiquette is null ? 0 : entrepot.ListerParProjet<Tache>(projetId).Count(t => !t.Faite && t.Etiquettes.Any(e => string.Equals(e, l.Etiquette, StringComparison.OrdinalIgnoreCase))))).ToList(),
            entrepot.ListerParProjet<Avenant>(projetId).OrderBy(a => a.Libelle, Alphabetique)
                .Select(a => new AvenantVue(a.Id.ToString(), a.Libelle, a.Jours, a.Signe, a.Nature == NatureAvenant.Devis ? "devis" : "avenant", a.Numero, a.DateDevis is { } dd ? Iso(dd) : null, a.MontantEuros)).ToList(),
            entrepot.ListerParProjet<Tache>(projetId)
                .OrderBy(t => t.Faite).ThenBy(t => t.Priorite).ThenBy(t => t.Echeance ?? DateOnly.MaxValue)
                .Select(t => new TacheVue(t.Id.ToString(), t.Titre, t.Echeance is { } e ? Iso(e) : null, Priorite(t.Priorite), t.Faite, t.ReferenceExterne, t.StatutExterne, t.Module)).ToList(),
            entrepot.ListerParProjet<Echange>(projetId).OrderByDescending(e => e.Date)
                .Select(e => new EchangeVue(e.Date is { } d ? Iso(horloge.JourLocal(d)) : "", e.Sens == Sens.Envoye ? "Envoyé" : "Reçu", e.Objet,
                    e.Sens == Sens.Envoye ? $"Moi → {Nom(e.Destinataires.FirstOrDefault())}" : Nom(e.Expediteur))).ToList());
    }

    public ReferentielVue Referentiel()
    {
        var projets = entrepot.Lister<Projet>();
        var clients = entrepot.Lister<Client>();
        var nomsProjets = projets.ToDictionary(p => p.Id, p => p.Nom);
        var profil = entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil();
        var calendrier = FournisseurCalendrier.Construire(entrepot);

        return new ReferentielVue(
            projets.OrderBy(p => p.Statut).ThenBy(p => p.Nom, Alphabetique)
                .Select(p => new ProjetListeVue(p.Id.ToString(), p.Nom, clients.FirstOrDefault(c => c.Id == p.ClientId)?.Nom ?? "", Statut(p.Statut), Mode(p.Mode))).ToList(),
            clients.OrderBy(c => c.Nom, Alphabetique)
                .Select(c => new ClientVue(c.Id.ToString(), c.Nom, c.Domaines, c.Poids, c.DelaiRelanceJoursOuvres, projets.Count(p => p.ClientId == c.Id))).ToList(),
            entrepot.Lister<RegleClassement>()
                .Select(r =>
                {
                    var projet = nomsProjets.GetValueOrDefault(r.ProjetId, "projet supprimé");
                    var (type, libelle) = r.Type switch
                    {
                        TypeCondition.Expediteur => ("expediteur", "Expéditeur"),
                        TypeCondition.Domaine => ("domaine", "Domaine"),
                        _ => ("motCle", "Mot-clé"),
                    };
                    return new RegleVue(r.Id.ToString(), type, r.Valeur, r.ProjetId.ToString(), projet, $"{libelle} {r.Valeur} → « {projet} »");
                })
                .OrderBy(r => r.Valeur, Alphabetique).ToList(),
            entrepot.Lister<Domain.Import.Import>().OrderByDescending(i => i.Date)
                .Select(i => new ImportVue(i.Id.ToString(), horloge.EnHeureLocale(i.Date).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture),
                    i.NomFichier, i.CompteRendu, i.Etat == EtatImport.Annule,
                    i.Etat == EtatImport.Actif && horloge.Maintenant - i.Date <= ServiceBoiteEntree.DureeAnnulationImport)).ToList(),
            new ReglagesVue(profil.Nom, profil.Adresses, profil.LundiPentecoteTravaille, profil.FeriesAlsaceMoselle,
                entrepot.Lister<Absence>().OrderBy(a => a.Debut).Select(a => Absence(a, calendrier)).ToList(), profil.NomFacturation),
            Methodes.Toutes.Select(m => new MethodeVue(m.Nom, m.Phase == 1, m.Phase == 1 ? "" : $"Disponible en phase {m.Phase}")).ToList());
    }

    /// <summary>Une livraison dans la fiche : PV attendu, devis lié, étape de facturation (décision A49).</summary>
    private static JalonSaisiVue VueJalon(Jalon j, DateOnly aujourdhui, IReadOnlyList<Avenant> devis)
    {
        var livrable = Livrables.PvAttendu(j);
        var lie = j.DevisId is { } d ? devis.FirstOrDefault(a => a.Id == d) : null;
        string? Type(TypePv t) => t == TypePv.Mep ? "mep" : "recette";
        return new JalonSaisiVue(
            j.Id.ToString(), j.Libelle, Iso(j.Date), j.Type == TypeEcheance.Livraison ? "livraison" : "jalon", j.Atteint, j.Module,
            livrable, livrable ? Type(Livrables.TypeDePv(j)) : null, j.TypePv is { } choisi ? Type(choisi) : null, j.SansPv, j.Facturable,
            j.DevisId?.ToString(), lie is null ? null : string.IsNullOrWhiteSpace(lie.Numero) ? lie.Libelle : $"{lie.Numero} · {lie.Libelle}",
            j.PvEnvoyeLe is { } e ? Iso(e) : null, j.PvSigneLe is { } s ? Iso(s) : null, j.PvNumero, j.FacturationDemandeeLe is { } f ? Iso(f) : null,
            EtatLivraisonId(Livrables.Etat(j, aujourdhui)));
    }

    public static string EtatLivraisonId(EtatLivraison etat) => etat switch
    {
        EtatLivraison.AVenir => "a-venir",
        EtatLivraison.PvAEmettre => "pv-a-emettre",
        EtatLivraison.PvAttendu => "pv-attendu",
        EtatLivraison.FacturationADemander => "facturation",
        EtatLivraison.Terminee => "terminee",
        _ => "non-concernee",
    };

    /// <summary>Recherche plein texte dans les échanges classés (mails, captures, textes collés), CDC §3.</summary>
    public IReadOnlyList<ResultatRechercheVue> Rechercher(string saisie)
    {
        var projets = entrepot.Lister<Projet>().ToDictionary(p => p.Id, p => p.Nom);
        var resultats = new List<ResultatRechercheVue>();
        foreach (var trouve in entrepot.Rechercher(saisie))
        {
            if (trouve.Entite != "echange" || entrepot.Lire<Echange>(trouve.Id) is not { } echange || !projets.TryGetValue(echange.ProjetId, out var projet))
            {
                continue;
            }

            resultats.Add(new ResultatRechercheVue(echange.Id.ToString(), echange.ProjetId.ToString(), projet,
                string.IsNullOrWhiteSpace(echange.Objet) ? echange.NomFichier ?? "Sans objet" : echange.Objet,
                trouve.Extrait, echange.Date is { } d ? Iso(horloge.JourLocal(d)) : null));
        }

        return resultats;
    }

    private static AbsenceVue Absence(Absence a, CalendrierTravail calendrier)
    {
        var type = a.Type switch { TypeAbsence.Conge => "conge", TypeAbsence.Rtt => "rtt", _ => "autre" };
        var nom = a.Type switch { TypeAbsence.Conge => "Congé", TypeAbsence.Rtt => "RTT", _ => "Absence" };
        var ouvres = new CalendrierTravail(calendrier.Options).Capacite(a.Debut, a.Fin).JoursOuvres
            - new CalendrierTravail(calendrier.Options, [a]).Capacite(a.Debut, a.Fin).Disponible;
        var periode = a.Debut == a.Fin
            ? $"le {Formats.JourMois(a.Debut)}{(a.DebutApresMidi ? " après-midi" : a.FinMidi ? " matin" : "")}"
            : $"du {Formats.JourMois(a.Debut)}{(a.DebutApresMidi ? " après-midi" : "")} au {Formats.JourMois(a.Fin)}{(a.FinMidi ? " midi" : "")}";
        return new AbsenceVue(a.Id.ToString(), Iso(a.Debut), Iso(a.Fin), type, a.DebutApresMidi, a.FinMidi,
            $"{nom} {periode} ({Formats.Nombre(ouvres)} {Formats.Accorder(ouvres, "jour ouvré", "jours ouvrés")})");
    }

    internal static string Mode(ModeProjet m) => m switch { ModeProjet.Run => "run", ModeProjet.Build => "build", _ => "" };

    private static string Statut(StatutProjet s) => s switch { StatutProjet.Termine => "termine", StatutProjet.Archive => "archive", _ => "actif" };

    private static string Priorite(Domain.Projets.Priorite p) => p switch { Domain.Projets.Priorite.Haute => "haute", Domain.Projets.Priorite.Basse => "basse", _ => "normale" };

    private static string Nom(Adresse? a) => a is null ? "inconnu" : string.IsNullOrWhiteSpace(a.Nom) ? a.Email : a.Nom;

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
