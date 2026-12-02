using System.Globalization;
using Cockpit.Application.Ports;
using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Commun;
using Cockpit.Domain.Import;
using Cockpit.Domain.Livraisons;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Recette;
using Cockpit.Domain.Sante;

namespace Cockpit.Application.TableauDeBord;

/// <summary>
/// Construit l'instantané affiché par Aujourd'hui et le tableau de bord (CDC §4, §5) à partir de la base :
/// santé calculée par le domaine, projets du plus urgent au plus serein, chiffres datés.
/// </summary>
public sealed class ServiceTableauDeBord(IEntrepot entrepot, IHorloge horloge, Func<CalendrierTravail> calendrier)
{
    private const int JoursFrise = 42;
    private const int JoursOuvresCharge = 6;
    private const int HorizonActionsJoursOuvres = 5;
    private const int JoursEcheancesProches = 7;
    private const int EchangesAffiches = 5;

    /// <param name="inclureProjet">Projet à inclure même s'il n'est pas actif (fiche d'un projet terminé ou archivé).</param>
    public InstantaneVue Construire(Guid? inclureProjet = null)
    {
        var aujourdhui = horloge.Aujourdhui;
        var cal = calendrier();
        var calcul = new CalculSante(cal);
        var clients = entrepot.Lister<Client>().ToDictionary(c => c.Id);
        var projets = entrepot.Lister<Projet>().Where(p => p.Statut == StatutProjet.Actif || p.Id == inclureProjet).ToList();
        var taches = entrepot.Lister<Tache>();
        var lundi = aujourdhui.AddDays(-(((int)aujourdhui.DayOfWeek + 6) % 7));
        var debutFrise = lundi;
        var finFrise = debutFrise.AddDays(JoursFrise - 1);

        var resumes = new List<(ProjetResumeVue Vue, NiveauSante Niveau, DateOnly? Echeance)>();
        var jalonsVue = new List<JalonVue>();
        var echeancesProches = new List<EcheanceProcheVue>();

        foreach (var projet in projets)
        {
            var client = clients.GetValueOrDefault(projet.ClientId);
            var jalons = entrepot.ListerParProjet<Jalon>(projet.Id);
            var tachesProjet = taches.Where(t => t.ProjetId == projet.Id).ToList();
            var ouvertes = tachesProjet.Where(t => !t.Faite).ToList();
            var attentes = entrepot.ListerParProjet<Attente>(projet.Id).Where(a => !a.Close).ToList();
            var echanges = entrepot.ListerParProjet<Echange>(projet.Id);
            var budget = Budget(projet);
            var testsKo = entrepot.ListerParProjet<TestRecette>(projet.Id).Where(t => t.Statut == StatutTest.Ko).ToList();

            var situation = new SituationProjet
            {
                // Un projet en build est estimé et vendu tel quel : aucun suivi de budget, donc aucune alerte budgétaire (décision A41).
                Budget = projet.Mode == ModeProjet.Build ? new BudgetProjet(0, 0, 0) : new BudgetProjet(budget.Prevu, 0, budget.Consomme),
                Echeances = jalons.Select(j => new EcheanceProjet(j.Libelle, j.Date, j.Type,
                    ouvertes.Count(t => t.Echeance is { } e && e <= j.Date), j.Atteint)).ToList(),
                Attentes = attentes.Select(a => new AttenteClient(a.Attendu, a.EnvoyeLe, client?.DelaiRelanceJoursOuvres ?? 3,
                    a.DerniereRelance, a.RepousseeJusquAu)).ToList(),
                Taches = ouvertes.Select(t => new TacheOuverte(t.Titre, t.Echeance, t.Priorite == Priorite.Haute)).ToList(),
                Seuils = projet.Seuils,
                // Une livraison à venir qui compte un test KO est bloquée, même si elle a été forcée (décision A12).
                LivraisonsBloquees = jalons.Where(j => Livrables.EstLivrable(j) && !j.Atteint)
                    .Select(j => new LivraisonBloquee(j.Libelle, testsKo.Where(t => t.LivraisonId == j.Id).Select(t => t.Titre).ToList()))
                    .Where(l => l.TestsKo.Count > 0).ToList(),
            };
            var sante = calcul.Evaluer(situation, aujourdhui);
            var prochaine = jalons.Where(j => !j.Atteint && j.Date >= aujourdhui).OrderBy(j => j.Date).FirstOrDefault();

            var vue = new ProjetResumeVue(
                projet.Id.ToString(),
                projet.Nom,
                client?.Nom ?? "",
                projet.Mode switch { ModeProjet.Run => "run", ModeProjet.Build => "build", _ => "" },
                projet.Modules,
                new SanteVue(sante.Niveau.ToString().ToLowerInvariant(), sante.Raison, sante.InfoBulle),
                prochaine is null ? null : new EcheanceVue(Iso(prochaine.Date), prochaine.Libelle),
                budget,
                projet.Mode != ModeProjet.Build,
                DepuisLundi(echanges, tachesProjet, lundi, horloge),
                Blocage(ouvertes, aujourdhui),
                "Aucune question ouverte.",
                Attente(attentes, aujourdhui, cal),
                [],
                echanges.OrderByDescending(e => e.Date).Take(EchangesAffiches).Select(e => EchangeVue(e, horloge)).ToList());
            resumes.Add((vue, sante.Niveau, prochaine?.Date));

            foreach (var j in jalons.Where(j => j.Date >= debutFrise && j.Date <= finFrise))
            {
                jalonsVue.Add(new JalonVue(projet.Id.ToString(), Iso(j.Date), j.Libelle, j.Type == TypeEcheance.Livraison ? "livraison" : "jalon"));
            }

            foreach (var j in jalons.Where(j => !j.Atteint && j.Date >= aujourdhui && j.Date <= aujourdhui.AddDays(JoursEcheancesProches)))
            {
                var n = ouvertes.Count(t => t.Echeance is { } e && e <= j.Date);
                echeancesProches.Add(new EcheanceProcheVue(Iso(j.Date), j.Libelle, projet.Id.ToString(),
                    n == 0 ? "" : $"{n} {Formats.Accorder(n, "tâche ouverte", "tâches ouvertes")}"));
            }
        }

        var ordonnes = resumes
            .OrderBy(r => r, Comparer<(ProjetResumeVue Vue, NiveauSante Niveau, DateOnly? Echeance)>.Create(
                (a, b) => OrdreUrgence.Comparer(a.Niveau, a.Echeance, b.Niveau, b.Echeance)))
            .Select(r => r.Vue)
            .ToList();

        var horizon = cal.AjouterJoursOuvres(aujourdhui, HorizonActionsJoursOuvres);
        var actifs = projets.Select(p => p.Id).ToHashSet();
        var actions = taches
            .Where(t => t.ProjetId is null || actifs.Contains(t.ProjetId.Value))
            .Where(t => (!t.Faite && (t.Echeance is null || t.Echeance <= horizon)) || (t.Faite && t.FaiteLe == aujourdhui))
            .OrderBy(t => t.Priorite)
            .ThenBy(t => t.Echeance ?? DateOnly.MaxValue)
            .Select(t => new ActionVue(t.Id.ToString(), t.ReferenceExterne is null ? t.Titre : $"{t.ReferenceExterne} · {t.Titre}", t.ProjetId?.ToString(), Libelle(t.Type),
                t.Echeance is { } e ? Iso(e) : null, t.Faite))
            .ToList();

        var joursOuvres = new List<string>();
        for (var jour = cal.PremierJourOuvre(aujourdhui); joursOuvres.Count < JoursOuvresCharge; jour = cal.AjouterJoursOuvres(jour, 1))
        {
            joursOuvres.Add(Iso(jour));
        }

        var feries = Enumerable.Range(debutFrise.Year, finFrise.Year - debutFrise.Year + 1)
            .SelectMany(a => JoursFeries.Lister(a, cal.Options))
            .Where(f => f.Date >= debutFrise && f.Date <= finFrise)
            .Select(f => new JourFerieVue(Iso(f.Date), f.Libelle))
            .ToList();

        return new InstantaneVue(
            Iso(aujourdhui),
            DernierImport(),
            ordonnes,
            actions,
            echeancesProches.OrderBy(e => e.Date, StringComparer.Ordinal).ToList(),
            jalonsVue,
            [],
            Livraisons(projets, cal, aujourdhui),
            joursOuvres,
            feries,
            Iso(debutFrise));
    }

    /// <summary>PV à émettre et facturations à demander, des plus anciens aux plus récents (décision A49).</summary>
    private List<LivraisonVue> Livraisons(IReadOnlyList<Projet> projets, CalendrierTravail cal, DateOnly aujourdhui)
    {
        var profil = entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil();
        var nomsProjets = projets.ToDictionary(p => p.Id, p => p.Nom);
        var jalons = projets.SelectMany(p => entrepot.ListerParProjet<Jalon>(p.Id)).ToList();
        var devis = projets.SelectMany(p => entrepot.ListerParProjet<Avenant>(p.Id)).ToDictionary(a => a.Id);
        var salutation = string.IsNullOrWhiteSpace(profil.NomFacturation) ? "Bonjour," : $"Bonjour {profil.NomFacturation.Trim()},";
        return SuiviLivraisons.Rappels(jalons, aujourdhui, cal, profil.NomFacturation).Select(r =>
        {
            var jalon = jalons.First(j => j.Id == r.JalonId);
            var projet = nomsProjets[r.ProjetId];
            var ref_ = jalon.DevisId is { } d && devis.TryGetValue(d, out var dv)
                ? (string.IsNullOrWhiteSpace(dv.Numero) ? dv.Libelle : dv.Numero)
                : null;
            var pv = Livrables.LibellePv(Livrables.TypeDePv(jalon));
            var copie = r.Etat == EtatLivraison.FacturationADemander
                ? $"{salutation}\n\nLe {pv} de « {r.Libelle} » ({projet}) est signé{(jalon.PvSigneLe is { } s ? $" depuis le {s:dd/MM/yyyy}" : "")}{(ref_ is null ? "" : $", devis {ref_}")}. Peux-tu lancer la facturation ?\n\nMerci !"
                : "";
            return new LivraisonVue(r.JalonId.ToString(), r.ProjetId.ToString(), projet,
                r.Etat == EtatLivraison.PvAEmettre ? "pv-a-emettre" : "facturation", r.Libelle, r.Message, Iso(r.Depuis), r.JoursOuvres, ref_, copie);
        }).ToList();
    }

    private BudgetVue Budget(Projet projet)
    {
        // Seuls les lots dont le devis est signé comptent dans l'enveloppe : un lot en estimation ou en attente de validation n'est pas encore acté (décision A41).
        var lignes = entrepot.ListerParProjet<LigneBudgetaire>(projet.Id).Where(l => l.Etape == EtapeLot.DevisSigne)
            .OrderBy(l => l.Libelle, StringComparer.CurrentCulture).ToList();
        var avenants = entrepot.ListerParProjet<Avenant>(projet.Id);
        var signes = avenants.Where(a => a.Signe).ToList();
        var initial = projet.BudgetInitial > 0 ? projet.BudgetInitial : lignes.Sum(l => l.Prevu);
        var prevu = initial + signes.Sum(a => a.Jours);
        var consomme = lignes.Sum(l => l.Consomme);
        var reste = lignes.Sum(l => l.ResteAFaire);
        var projection = consomme + reste;
        var ecart = projection - prevu;
        var enAttente = avenants.Count - signes.Count;
        var texteAvenants = avenants.Count == 0
            ? "aucun"
            : string.Join(", ", new[]
            {
                signes.Count > 0 ? $"{signes.Count} {Formats.Accorder(signes.Count, "signé", "signés")} (+{Formats.Nombre(signes.Sum(a => a.Jours))} j)" : null,
                enAttente > 0 ? $"{enAttente} non {Formats.Accorder(enAttente, "signé", "signés")}" : null,
            }.Where(t => t is not null));

        return new BudgetVue(
            prevu,
            consomme,
            reste,
            projection,
            ecart,
            prevu > 0 ? Formats.Pourcentage(ecart / prevu) : 0,
            prevu > 0 ? Formats.Pourcentage(consomme / prevu) : 0,
            texteAvenants,
            lignes.Count == 0 ? null : Iso(lignes.Max(l => l.MajLe)),
            lignes.Select(l => new LigneBudgetVue(l.Libelle, l.Prevu, l.Consomme, l.ResteAFaire)).ToList());
    }

    private static string DepuisLundi(IReadOnlyList<Echange> echanges, IReadOnlyList<Tache> taches, DateOnly lundi, IHorloge horloge)
    {
        var mails = echanges.Count(e => e.Date is { } d && horloge.JourLocal(d) >= lundi);
        var terminees = taches.Count(t => t.Faite && t.FaiteLe >= lundi);
        var parties = new List<string>();
        if (mails > 0)
        {
            parties.Add($"{mails} {Formats.Accorder(mails, "échange importé", "échanges importés")}");
        }

        if (terminees > 0)
        {
            parties.Add($"{terminees} {Formats.Accorder(terminees, "tâche terminée", "tâches terminées")}");
        }

        return parties.Count == 0 ? "Aucune activité depuis lundi." : string.Join(", ", parties) + ".";
    }

    private static string Blocage(IReadOnlyList<Tache> ouvertes, DateOnly aujourdhui)
    {
        var retard = ouvertes.Where(t => t.Echeance is { } e && e < aujourdhui).OrderBy(t => t.Echeance).ToList();
        if (retard.Count == 0)
        {
            return "Aucun.";
        }

        var noms = string.Join(", ", retard.Take(3).Select(t => $"« {t.Titre} »"));
        return $"{retard.Count} {Formats.Accorder(retard.Count, "tâche en retard", "tâches en retard")} : {noms}{(retard.Count > 3 ? "…" : "")}.";
    }

    private static string Attente(IReadOnlyList<Attente> attentes, DateOnly aujourdhui, CalendrierTravail cal)
    {
        if (attentes.Count == 0)
        {
            return "Aucune attente client.";
        }

        var plusAncienne = attentes.OrderBy(a => a.EnvoyeLe).First();
        var jours = cal.JoursOuvresEntre(plusAncienne.EnvoyeLe, aujourdhui, Decompte.Ouvre);
        var autres = attentes.Count > 1 ? $" (et {attentes.Count - 1} autre{(attentes.Count > 2 ? "s" : "")})" : "";
        return $"{plusAncienne.Attendu}, demandée le {Formats.JourMois(plusAncienne.EnvoyeLe)} ({jours} {Formats.Accorder(jours, "jour ouvré", "jours ouvrés")}){autres}.";
    }

    private static EchangeVue EchangeVue(Echange e, IHorloge horloge)
    {
        var contact = e.Sens == Sens.Envoye
            ? $"Moi → {Nom(e.Destinataires.FirstOrDefault())}"
            : Nom(e.Expediteur);
        var date = e.Date is { } d ? Iso(horloge.JourLocal(d)) : "";
        return new EchangeVue(date, e.Sens == Sens.Envoye ? "Envoyé" : "Reçu", e.Objet, contact, e.Nature ?? "", e.Tickets);
    }

    private static string Nom(Adresse? a) => a is null ? "inconnu" : string.IsNullOrWhiteSpace(a.Nom) ? a.Email : a.Nom;

    private string DernierImport()
    {
        var dernier = entrepot.Lister<Domain.Import.Import>().Where(i => i.Etat == EtatImport.Actif).MaxBy(i => i.Date);
        if (dernier is null)
        {
            return "aucun import";
        }

        var local = horloge.EnHeureLocale(dernier.Date);
        var jour = DateOnly.FromDateTime(local.DateTime);
        var heure = local.Minute == 0 ? $"{local.Hour} h" : $"{local.Hour} h {local.Minute:00}";
        var aujourdhui = horloge.Aujourdhui;
        return jour == aujourdhui ? $"aujourd'hui {heure}"
            : jour == aujourdhui.AddDays(-1) ? $"hier {heure}"
            : $"le {Formats.JourMois(jour)} à {heure}";
    }

    private static string Libelle(TypeElement type) => type switch
    {
        TypeElement.Test => "Test",
        TypeElement.Livraison => "Livraison",
        _ => "Tâche",
    };

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
