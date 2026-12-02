using Cockpit.Application.Evenements;
using Cockpit.Application.Ports;
using Cockpit.Application.Saisie;
using Cockpit.Domain.Livraisons;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Recette;

namespace Cockpit.Application.Projets;

/// <summary>
/// Recette (phase 2, décision A51) : tests de recette, cycle de vie, tâche de correction automatique d'un test KO,
/// et verrouillage de la livraison (prête seulement si tous ses tests sont OK, ou forcée avec un motif consigné).
/// </summary>
public sealed class ServiceRecette(IEntrepot entrepot, IHorloge horloge, BusEvenements bus)
{
    public static string IdStatut(StatutTest s) => s switch
    {
        StatutTest.APreparer => "a-preparer",
        StatutTest.Pret => "pret",
        StatutTest.EnCours => "en-cours",
        StatutTest.Ok => "ok",
        StatutTest.Ko => "ko",
        _ => "revalidation",
    };

    private static StatutTest Statut(string id) => id switch
    {
        "a-preparer" => StatutTest.APreparer,
        "pret" => StatutTest.Pret,
        "en-cours" => StatutTest.EnCours,
        "ok" => StatutTest.Ok,
        "ko" => StatutTest.Ko,
        "revalidation" => StatutTest.Revalidation,
        _ => throw new SaisieInvalideException("Choisir un statut dans la liste.", "statut"),
    };

    public ResultatSaisie EnregistrerTest(SaisieTest s)
    {
        var projet = entrepot.Lire<Projet>(s.ProjetId) ?? throw new SaisieInvalideException("Ce projet n'existe plus. Revenir au tableau de bord.");
        var titre = (s.Titre ?? "").Trim();
        if (titre.Length == 0)
        {
            throw new SaisieInvalideException("Le titre du test est vide. Saisir par exemple « Export des engagements PIFI multi-bailleurs ».", "titre");
        }

        if (s.LivraisonId is { } l && entrepot.Lire<Jalon>(l) is not { } liv)
        {
            throw new SaisieInvalideException("Cette livraison n'existe plus. Choisir une autre livraison, ou aucune.", "livraisonId");
        }
        else if (s.LivraisonId is { } l2 && entrepot.Lire<Jalon>(l2)!.ProjetId != projet.Id)
        {
            throw new SaisieInvalideException("Cette livraison appartient à un autre projet. Choisir une livraison de ce projet.", "livraisonId");
        }

        var existant = s.Id is { } id ? entrepot.Lire<TestRecette>(id) : null;
        var test = (existant ?? new TestRecette { ProjetId = projet.Id, Titre = titre }) with
        {
            Titre = titre,
            LivraisonId = s.LivraisonId,
            Scenario = (s.Scenario ?? "").Trim(),
            ResultatAttendu = (s.ResultatAttendu ?? "").Trim(),
            ResultatObtenu = (s.ResultatObtenu ?? "").Trim(),
            Exigence = string.IsNullOrWhiteSpace(s.Exigence) ? null : s.Exigence.Trim(),
            VersionTestee = string.IsNullOrWhiteSpace(s.VersionTestee) ? null : s.VersionTestee.Trim(),
            MajLe = horloge.Aujourdhui,
        };
        entrepot.Enregistrer(test);
        ReverrouillerLivraison(test.LivraisonId);
        bus.Publier(new DonneesProjetModifiees(projet.Id));
        return new ResultatSaisie($"Test « {titre} » {(existant is null ? "ajouté" : "enregistré")}.", test.Id.ToString());
    }

    /// <summary>Fait avancer un test dans son cycle de vie. KO : une tâche de correction est créée et liée au test.</summary>
    public ResultatSaisie ChangerStatut(SaisieStatutTest s)
    {
        var test = entrepot.Lire<TestRecette>(s.TestId) ?? throw new SaisieInvalideException("Ce test n'existe plus. Actualiser la fiche du projet.");
        var vers = Statut(s.Statut);
        if (!CycleTest.Autorisee(test.Statut, vers))
        {
            throw new SaisieInvalideException(CycleTest.Refus(test.Statut, vers), "statut");
        }

        var apres = test with
        {
            Statut = vers,
            ResultatObtenu = string.IsNullOrWhiteSpace(s.ResultatObtenu) ? test.ResultatObtenu : s.ResultatObtenu.Trim(),
            VersionTestee = string.IsNullOrWhiteSpace(s.VersionTestee) ? test.VersionTestee : s.VersionTestee.Trim(),
            MajLe = horloge.Aujourdhui,
        };
        var message = $"Test « {test.Titre} » : {CycleTest.Libelle(vers)}.";
        if (vers == StatutTest.Ko && test.Statut != StatutTest.Ko)
        {
            var correction = new Tache
            {
                ProjetId = test.ProjetId,
                Titre = $"Corriger : {test.Titre}",
                Priorite = Priorite.Haute,
                TestId = test.Id,
            };
            entrepot.Enregistrer(correction);
            apres = apres with { TacheCorrectionId = correction.Id };
            message += " Une tâche de correction est créée ; une fois faite, le test passera en revalidation.";
        }

        entrepot.Enregistrer(apres);
        ReverrouillerLivraison(test.LivraisonId);
        bus.Publier(new DonneesProjetModifiees(test.ProjetId));
        return new ResultatSaisie(message, test.Id.ToString());
    }

    /// <summary>La correction d'un test KO est faite : le test passe en revalidation (appelé quand la tâche est cochée).</summary>
    public void CorrectionFaite(Guid testId)
    {
        if (entrepot.Lire<TestRecette>(testId) is { Statut: StatutTest.Ko } test)
        {
            entrepot.Enregistrer(test with { Statut = StatutTest.Revalidation, MajLe = horloge.Aujourdhui });
            ReverrouillerLivraison(test.LivraisonId);
        }
    }

    /// <summary>Un test redevenu KO ou non joué retire l'état « prête » d'une livraison qui n'avait pas été forcée.</summary>
    private void ReverrouillerLivraison(Guid? livraisonId)
    {
        if (livraisonId is not { } id || entrepot.Lire<Jalon>(id) is not { PretLe: not null } jalon || jalon.ForcageMotif is not null)
        {
            return;
        }

        if (!Preparation.De(TestsDe(id)).SansObstacle)
        {
            entrepot.Enregistrer(jalon with { PretLe = null });
        }
    }

    private IReadOnlyList<TestRecette> TestsDe(Guid livraisonId) =>
        entrepot.Lister<TestRecette>().Where(t => t.LivraisonId == livraisonId).ToList();

    /// <summary>Déclare la livraison prête, ou retire cet état. Forcer exige un motif, consigné avec la date.</summary>
    public ResultatSaisie DeclarerPrete(SaisieLivraisonPrete s)
    {
        var jalon = entrepot.Lire<Jalon>(s.JalonId) ?? throw new SaisieInvalideException("Cette livraison n'existe plus. Actualiser la fiche du projet.");
        if (s.Annuler)
        {
            entrepot.Enregistrer(jalon with { PretLe = null, ForcageMotif = null });
            bus.Publier(new DonneesProjetModifiees(jalon.ProjetId));
            return new ResultatSaisie($"« {jalon.Libelle} » n'est plus déclarée prête.", jalon.Id.ToString());
        }

        var obstacle = Preparation.De(TestsDe(jalon.Id)).Obstacle(jalon.Libelle);
        string? motif = null;
        if (obstacle is not null)
        {
            if (!s.Forcer)
            {
                throw new SaisieInvalideException(obstacle, "livraison");
            }

            motif = (s.Motif ?? "").Trim();
            if (motif.Length == 0)
            {
                throw new SaisieInvalideException("Indiquer le motif du forçage : il est consigné avec la livraison (par exemple « accord du client pour livrer avec l'anomalie 4512 »).", "motif");
            }
        }

        entrepot.Enregistrer(jalon with { PretLe = horloge.Aujourdhui, ForcageMotif = motif });
        bus.Publier(new DonneesProjetModifiees(jalon.ProjetId));
        return new ResultatSaisie(motif is null ? $"« {jalon.Libelle} » est prête : tous ses tests sont OK." : $"« {jalon.Libelle} » déclarée prête par forçage. Motif consigné : {motif}", jalon.Id.ToString());
    }
}
