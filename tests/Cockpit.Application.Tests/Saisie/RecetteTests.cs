using Cockpit.Application.Evenements;
using Cockpit.Application.Projets;
using Cockpit.Application.Saisie;
using Cockpit.Application.TableauDeBord;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Recette;
using Cockpit.Infrastructure.Tests.Outils;

namespace Cockpit.Application.Tests.Saisie;

/// <summary>Recette (phase 2) : cycle de vie des tests, correction automatique, verrouillage et forçage des livraisons.</summary>
public sealed class RecetteTests : IDisposable
{
    private readonly BaseTemporaire _b = new();
    private readonly ServiceSaisie _saisie;
    private readonly ServiceRecette _recette;
    private readonly ServiceTaches _taches;
    private readonly ServiceVues _vues;
    private readonly ServiceTableauDeBord _tableau;
    private readonly Guid _projet;
    private readonly Guid _livraison;

    public RecetteTests()
    {
        var bus = new BusEvenements();
        _saisie = new ServiceSaisie(_b.Entrepot, _b.Horloge, bus);
        _recette = new ServiceRecette(_b.Entrepot, _b.Horloge, bus);
        _taches = new ServiceTaches(_b.Entrepot, _b.Horloge, bus, _recette.CorrectionFaite);
        _tableau = new ServiceTableauDeBord(_b.Entrepot, _b.Horloge, () => FournisseurCalendrier.Construire(_b.Entrepot));
        _vues = new ServiceVues(_b.Entrepot, _b.Horloge, _tableau);
        var client = Guid.Parse(_saisie.EnregistrerClient(new SaisieClient(null, "ACF", [], 3, 3)).Id!);
        _projet = Guid.Parse(_saisie.EnregistrerProjet(new SaisieProjet(null, "ACF", client, "Libre", "actif", 0, [], null, 85, 100, 5, true, "run")).Id!);
        _livraison = Guid.Parse(_saisie.EnregistrerJalon(new SaisieJalon(null, _projet, "Livraison lot 2", DateOnly.Parse("2026-12-10"), "jalon", false, true)).Id!);
    }

    public void Dispose() => _b.Dispose();

    private Guid Test(string titre, Guid? livraison = null) =>
        Guid.Parse(_recette.EnregistrerTest(new SaisieTest(null, _projet, livraison ?? _livraison, titre, "scénario", "attendu", "", null, null)).Id!);

    private void Passer(Guid test, params string[] statuts)
    {
        foreach (var s in statuts)
        {
            _recette.ChangerStatut(new SaisieStatutTest(test, s));
        }
    }

    private TestRecette Lire(Guid id) => _b.Entrepot.Lire<TestRecette>(id)!;

    [Fact]
    public void Un_test_suit_son_cycle_de_vie_jusqu_a_ok()
    {
        var t = Test("Export des engagements");

        Passer(t, "pret", "en-cours", "ok");

        Assert.Equal(StatutTest.Ok, Lire(t).Statut);
    }

    [Fact]
    public void Refuse_un_raccourci_avec_un_message_qui_dit_quoi_faire()
    {
        var t = Test("Export des engagements");

        var erreur = Assert.Throws<SaisieInvalideException>(() => Passer(t, "ok"));

        Assert.Contains("le marquer d'abord « Prêt »", erreur.Message, StringComparison.Ordinal);
        Assert.Equal("statut", erreur.Champ);
        Assert.Equal(StatutTest.APreparer, Lire(t).Statut);
    }

    [Fact]
    public void Un_test_ko_cree_une_tache_de_correction_prioritaire_liee_au_test()
    {
        var t = Test("Export des engagements");

        Passer(t, "pret", "en-cours");
        var resultat = _recette.ChangerStatut(new SaisieStatutTest(t, "ko", "Erreur 500 à l'export"));

        Assert.Contains("tâche de correction", resultat.Message, StringComparison.Ordinal);
        var test = Lire(t);
        Assert.Equal("Erreur 500 à l'export", test.ResultatObtenu);
        var tache = _b.Entrepot.Lire<Tache>(test.TacheCorrectionId!.Value)!;
        Assert.Equal("Corriger : Export des engagements", tache.Titre);
        Assert.Equal(Priorite.Haute, tache.Priorite);
        Assert.Equal(t, tache.TestId);
    }

    [Fact]
    public void Corriger_la_tache_fait_passer_le_test_en_revalidation_puis_il_peut_etre_rejoue()
    {
        var t = Test("Export des engagements");
        Passer(t, "pret", "en-cours", "ko");
        var tache = Lire(t).TacheCorrectionId!.Value;

        _taches.Marquer(tache, true);

        Assert.Equal(StatutTest.Revalidation, Lire(t).Statut);
        Passer(t, "ok");
        Assert.Equal(StatutTest.Ok, Lire(t).Statut);
    }

    [Fact]
    public void Un_test_en_revalidation_qui_echoue_cree_une_nouvelle_correction()
    {
        var t = Test("Export des engagements");
        Passer(t, "pret", "en-cours", "ko");
        _taches.Marquer(Lire(t).TacheCorrectionId!.Value, true);
        var premiere = Lire(t).TacheCorrectionId;

        Passer(t, "ko");

        Assert.NotEqual(premiere, Lire(t).TacheCorrectionId);
        Assert.Equal(2, _b.Entrepot.Lister<Tache>().Count(x => x.TestId == t));
    }

    [Fact]
    public void Une_livraison_ne_passe_pas_prete_tant_qu_un_test_est_ko_ou_non_joue()
    {
        var ok = Test("A");
        Passer(ok, "pret", "en-cours", "ok");
        var ko = Test("B");
        Passer(ko, "pret", "en-cours", "ko");
        Test("C");

        var erreur = Assert.Throws<SaisieInvalideException>(() => _recette.DeclarerPrete(new SaisieLivraisonPrete(_livraison)));

        Assert.Equal("« Livraison lot 2 » ne peut pas être prête : 1 test KO et 1 test non joué. Corriger et rejouer ces tests, ou forcer en indiquant un motif.", erreur.Message);
        Assert.Null(_b.Entrepot.Lire<Jalon>(_livraison)!.PretLe);
    }

    [Fact]
    public void Le_forcage_exige_un_motif_qui_est_consigne()
    {
        Test("A");

        var sansMotif = Assert.Throws<SaisieInvalideException>(() => _recette.DeclarerPrete(new SaisieLivraisonPrete(_livraison, Forcer: true, Motif: "  ")));
        Assert.Equal("motif", sansMotif.Champ);

        var resultat = _recette.DeclarerPrete(new SaisieLivraisonPrete(_livraison, Forcer: true, Motif: "accord du client pour livrer avec l'anomalie 4512"));

        Assert.Contains("par forçage", resultat.Message, StringComparison.Ordinal);
        var jalon = _b.Entrepot.Lire<Jalon>(_livraison)!;
        Assert.Equal(DateOnly.Parse("2026-12-01"), jalon.PretLe);
        Assert.Equal("accord du client pour livrer avec l'anomalie 4512", jalon.ForcageMotif);
    }

    [Fact]
    public void Une_livraison_dont_tous_les_tests_sont_ok_passe_prete_sans_motif()
    {
        Passer(Test("A"), "pret", "en-cours", "ok");

        var resultat = _recette.DeclarerPrete(new SaisieLivraisonPrete(_livraison));

        Assert.Contains("tous ses tests sont OK", resultat.Message, StringComparison.Ordinal);
        Assert.Null(_b.Entrepot.Lire<Jalon>(_livraison)!.ForcageMotif);
    }

    [Fact]
    public void Un_nouveau_test_ko_retire_l_etat_prete_d_une_livraison_non_forcee_mais_pas_d_une_forcee()
    {
        var a = Test("A");
        Passer(a, "pret", "en-cours", "ok");
        _recette.DeclarerPrete(new SaisieLivraisonPrete(_livraison));

        Passer(a, "en-cours");   // rejoué : plus OK
        Assert.Null(_b.Entrepot.Lire<Jalon>(_livraison)!.PretLe);

        Passer(a, "ko");
        _recette.DeclarerPrete(new SaisieLivraisonPrete(_livraison, Forcer: true, Motif: "accord du client"));
        Passer(a, "revalidation", "ko");
        Assert.NotNull(_b.Entrepot.Lire<Jalon>(_livraison)!.PretLe);   // forcée : le motif reste, la santé signale le blocage
    }

    [Fact]
    public void La_sante_du_projet_passe_au_rouge_tant_qu_une_livraison_a_venir_a_un_test_ko_meme_forcee()
    {
        var t = Test("Export des engagements");
        Passer(t, "pret", "en-cours", "ko");
        _recette.DeclarerPrete(new SaisieLivraisonPrete(_livraison, Forcer: true, Motif: "accord du client"));

        var sante = _tableau.Construire().Projets.Single().Sante;

        Assert.Equal("rouge", sante.Niveau);
        Assert.Contains("Livraison lot 2 bloquée : 1 test KO (Export des engagements)", sante.Raison, StringComparison.Ordinal);
    }

    [Fact]
    public void Montre_la_jauge_dans_la_fiche_et_dans_la_vue_des_livraisons_avec_un_brouillon_au_client()
    {
        Passer(Test("A"), "pret", "en-cours", "ok");
        Passer(Test("B"), "pret", "en-cours", "ok");
        Test("C");

        var jalon = _vues.Fiche(_projet).Jalons.Single();
        Assert.Equal(3, jalon.TestsPrevus);
        Assert.Equal(2, jalon.TestsOk);
        Assert.Contains("1 test non joué", jalon.ObstaclePret, StringComparison.Ordinal);
        Assert.Equal(3, _vues.Fiche(_projet).Tests.Count);

        var livraison = Assert.Single(_vues.Livraisons());
        Assert.Equal("2 sur 3 tests OK", livraison.Jauge);
        Assert.Contains("2 tests de recette sur 3 sont validés", livraison.Brouillon, StringComparison.Ordinal);
    }

    [Fact]
    public void Un_test_ne_peut_viser_qu_une_livraison_de_son_projet_et_titre_obligatoire()
    {
        var autre = Guid.Parse(_saisie.EnregistrerProjet(new SaisieProjet(null, "FHW", Guid.Parse(_saisie.EnregistrerClient(new SaisieClient(null, "FHW", [], 3, 3)).Id!), "Libre", "actif", 0, [], null, 85, 100, 5, true)).Id!);
        var jalonAutre = Guid.Parse(_saisie.EnregistrerJalon(new SaisieJalon(null, autre, "Livraison X", DateOnly.Parse("2026-12-12"), "jalon", false, true)).Id!);

        Assert.Equal("titre", Assert.Throws<SaisieInvalideException>(() => _recette.EnregistrerTest(new SaisieTest(null, _projet, null, " ", "", "", "", null, null))).Champ);
        Assert.Equal("livraisonId", Assert.Throws<SaisieInvalideException>(() => Test("B", jalonAutre)).Champ);
    }

    [Fact]
    public void Un_test_supprime_peut_etre_restaure()
    {
        var t = Test("A");

        _saisie.Supprimer("test", t);
        Assert.Empty(_vues.Fiche(_projet).Tests);
        _saisie.Restaurer("test", t);

        Assert.Single(_vues.Fiche(_projet).Tests);
    }
}
