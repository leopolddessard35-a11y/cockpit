using System.Diagnostics;
using Cockpit.Application.Evenements;
using Cockpit.Application.Projets;
using Cockpit.Application.TableauDeBord;
using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Import;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Sante;
using Cockpit.Infrastructure.Tests.Outils;

namespace Cockpit.Application.Tests.TableauDeBord;

/// <summary>Instantané d'Aujourd'hui et du tableau de bord construit depuis la base (CDC §4, §5, §11).</summary>
public sealed class TableauDeBordTests : IDisposable
{
    private readonly BaseTemporaire _b = new();
    private readonly ServiceTableauDeBord _service;
    private readonly Client _cordier = new() { Nom = "Cordier Logistique", Domaines = ["cordier-logistique.example"] };
    private static DateOnly J(string iso) => DateOnly.Parse(iso);

    public TableauDeBordTests()
    {
        _service = new ServiceTableauDeBord(_b.Entrepot, _b.Horloge, () => new CalendrierTravail());
        _b.Entrepot.Enregistrer(_cordier);
    }

    public void Dispose() => _b.Dispose();

    private Projet Projet(string nom, decimal budget = 100)
    {
        var p = new Projet { Nom = nom, ClientId = _cordier.Id, BudgetInitial = budget };
        _b.Entrepot.Enregistrer(p);
        return p;
    }

    private void Ligne(Projet p, decimal prevu, decimal conso, decimal raf) =>
        _b.Entrepot.Enregistrer(new LigneBudgetaire { ProjetId = p.Id, Libelle = "Réalisation", Prevu = prevu, Consomme = conso, ResteAFaire = raf, MajLe = J("2026-11-27") });

    [Fact]
    public void Calcule_la_sante_et_trie_du_plus_urgent_au_plus_serein()
    {
        var serein = Projet("Planning ressources", 70);
        Ligne(serein, 70, 33, 32);
        var depasse = Projet("Portail Fournisseurs", 120);
        Ligne(depasse, 120, 125, 14);
        var proche = Projet("Référentiel produits", 90);
        Ligne(proche, 90, 61, 24);
        _b.Entrepot.Enregistrer(new Jalon { ProjetId = proche.Id, Libelle = "Spécification lot 3", Date = J("2026-12-07") });
        foreach (var titre in new[] { "Sections 4 à 6", "Classification", "Atelier" })
        {
            _b.Entrepot.Enregistrer(new Tache { ProjetId = proche.Id, Titre = titre, Echeance = J("2026-12-04") });
        }

        var vue = _service.Construire();

        Assert.Equal(["Portail Fournisseurs", "Référentiel produits", "Planning ressources"], vue.Projets.Select(p => p.Nom));
        var portail = vue.Projets[0];
        Assert.Equal("rouge", portail.Sante.Niveau);
        Assert.Equal("Budget consommé à 104 % du prévu (125 j sur 120 j).", portail.Sante.Raison);
        Assert.Equal(104, portail.Budget.Pourcentage);
        Assert.Equal(139m, portail.Budget.Projection);
        Assert.Equal(19m, portail.Budget.Ecart);
        Assert.Equal(16, portail.Budget.EcartPourcent);
        Assert.Equal("2026-11-27", portail.Budget.MajLe);
        Assert.Equal("Échéance du 07/12 sous 5 jours ouvrés, avec 3 tâches ouvertes.", vue.Projets[1].Sante.Raison);
        Assert.Equal("vert", vue.Projets[2].Sante.Niveau);
    }

    [Fact]
    public void Tient_compte_des_avenants_signes_seulement()
    {
        var p = Projet("Portail Fournisseurs", 120);
        Ligne(p, 120, 125, 14);
        _b.Entrepot.Enregistrer(new Avenant { ProjetId = p.Id, Libelle = "Lot Achats", Jours = 20, Signe = true });
        _b.Entrepot.Enregistrer(new Avenant { ProjetId = p.Id, Libelle = "DC-07", Jours = 12, Signe = false });

        var budget = _service.Construire().Projets[0].Budget;

        Assert.Equal(140m, budget.Prevu);
        Assert.Equal(89, budget.Pourcentage);
        Assert.Equal("1 signé (+20 j), 1 non signé", budget.Avenants);
    }

    [Fact]
    public void Signale_une_attente_client_en_retard()
    {
        var p = Projet("Gestion des sinistres");
        _b.Entrepot.Enregistrer(new Attente
        {
            ProjetId = p.Id, EchangeId = Guid.NewGuid(), Attendu = "Validation de la spécification Déclaration v1.2", EnvoyeLe = J("2026-11-23"),
        });

        var resume = _service.Construire().Projets[0];

        Assert.Equal("orange", resume.Sante.Niveau);
        Assert.Equal("Validation de la spécification Déclaration v1.2, demandée le 23/11 (6 jours ouvrés).", resume.Attente);
    }

    [Fact]
    public void Liste_les_actions_a_traiter_et_garde_visibles_celles_cochees_aujourd_hui()
    {
        var p = Projet("Gestion des commandes");
        var taches = new ServiceTaches(_b.Entrepot, _b.Horloge, new BusEvenements());
        var urgente = new Tache { ProjetId = p.Id, Titre = "Corriger T-14", Echeance = J("2026-12-02"), Priorite = Priorite.Haute };
        var enRetard = new Tache { ProjetId = p.Id, Titre = "Relancer le retest", Echeance = J("2026-11-27") };
        var lointaine = new Tache { ProjetId = p.Id, Titre = "Préparer janvier", Echeance = J("2027-01-15") };
        var faiteHier = new Tache { ProjetId = p.Id, Titre = "Déjà faite", Faite = true, FaiteLe = J("2026-11-30") };
        foreach (var t in new[] { urgente, enRetard, lointaine, faiteHier })
        {
            _b.Entrepot.Enregistrer(t);
        }

        var rapide = taches.SaisieRapide("Appeler Julien");
        taches.Marquer(enRetard.Id, faite: true);
        var vue = _service.Construire();

        Assert.Equal(["Corriger T-14", "Relancer le retest", "Appeler Julien"], vue.Actions.Select(a => a.Titre));
        Assert.True(vue.Actions[1].Faite);
        Assert.Null(vue.Actions.Single(a => a.Id == rapide.Id.ToString()).ProjetId);
    }

    [Fact]
    public void Decrit_les_taches_en_retard_et_l_activite_depuis_lundi()
    {
        var p = Projet("Gestion des commandes");
        _b.Entrepot.Enregistrer(new Tache { ProjetId = p.Id, Titre = "Relancer le retest", Echeance = J("2026-11-27") });
        _b.Entrepot.Enregistrer(new Tache { ProjetId = p.Id, Titre = "Recette", Faite = true, FaiteLe = J("2026-11-30") });

        var resume = _service.Construire().Projets[0];

        Assert.Equal("1 tâche en retard : « Relancer le retest ».", resume.Blocage);
        Assert.Equal("1 tâche terminée.", resume.DepuisLundi);
    }

    [Fact]
    public void Colore_un_projet_en_run_sans_jalon_d_apres_ses_taches_en_retard()
    {
        var run = Projet("Gestion documentaire (run)", 40);
        _b.Entrepot.Enregistrer(new Tache { ProjetId = run.Id, Titre = "Incident de connexion", Echeance = J("2026-11-30"), Priorite = Priorite.Haute });

        var resume = _service.Construire().Projets[0];

        Assert.Equal("rouge", resume.Sante.Niveau);
        Assert.Equal("Tâche prioritaire en retard : « Incident de connexion », prévue le 30/11.", resume.Sante.Raison);
    }

    [Fact]
    public void Donne_les_jours_ouvres_a_venir_la_frise_et_ses_feries()
    {
        var p = Projet("Espace clients");
        _b.Entrepot.Enregistrer(new Jalon { ProjetId = p.Id, Libelle = "Démonstration", Date = J("2026-12-15") });
        _b.Entrepot.Enregistrer(new Jalon { ProjetId = p.Id, Libelle = "Livraison v1", Date = J("2027-02-15"), Type = TypeEcheance.Livraison });

        var vue = _service.Construire();

        Assert.Equal("2026-12-01", vue.Aujourdhui);
        Assert.Equal("2026-11-30", vue.DebutFrise);
        Assert.Equal(["2026-12-01", "2026-12-02", "2026-12-03", "2026-12-04", "2026-12-07", "2026-12-08"], vue.JoursOuvresAVenir);
        Assert.Equal(["Noël", "Jour de l'an"], vue.Feries.Select(f => f.Libelle));
        Assert.Equal("Démonstration", Assert.Single(vue.Jalons).Libelle);
        Assert.Empty(vue.Echeances);
    }

    [Fact]
    public void Date_le_dernier_import()
    {
        Assert.Equal("aucun import", _service.Construire().DernierImport);

        _b.Entrepot.Enregistrer(new Domain.Import.Import { Date = BaseTemporaire.T0.AddHours(-16), NomFichier = "x.eml", EmpreinteOriginal = "sha256:x" });

        Assert.Equal("hier 17 h", _service.Construire().DernierImport);
    }

    [Fact]
    public void Affiche_le_tableau_de_bord_en_moins_d_une_seconde_avec_8_projets_et_5000_elements()
    {
        var projets = Enumerable.Range(1, 8).Select(i => Projet($"Projet {i}")).ToList();
        _b.Entrepot.EnTransaction(() =>
        {
            for (var i = 0; i < 5000; i++)
            {
                var p = projets[i % 8];
                switch (i % 5)
                {
                    case 0: _b.Entrepot.Enregistrer(new Tache { ProjetId = p.Id, Titre = $"Tâche {i}", Echeance = J("2026-12-01").AddDays(i % 40) }); break;
                    case 1: _b.Entrepot.Enregistrer(new Jalon { ProjetId = p.Id, Libelle = $"Jalon {i}", Date = J("2026-12-01").AddDays(i % 60) }); break;
                    default:
                        _b.Entrepot.Enregistrer(new Echange
                        {
                            ProjetId = p.Id, Type = TypeEchange.Mail, Objet = $"Échange {i}", Texte = "Bonjour, voici le point.", Empreinte = $"mid:{i}",
                            FilId = Guid.NewGuid(), ImportId = Guid.NewGuid(), EmpreinteOriginal = "sha256:x", Date = BaseTemporaire.T0.AddDays(-(i % 30)),
                        });
                        break;
                }
            }
        });
        _service.Construire(); // préchauffage

        var chrono = Stopwatch.StartNew();
        var vue = _service.Construire();
        chrono.Stop();

        Assert.Equal(8, vue.Projets.Count);
        Assert.True(chrono.ElapsedMilliseconds < 1000, $"Tableau de bord construit en {chrono.ElapsedMilliseconds} ms (exigence : moins de 1 000 ms).");
    }

    [Fact]
    public void Un_projet_en_build_n_a_ni_suivi_d_enveloppe_ni_alerte_budgetaire()
    {
        var run = new Projet { Nom = "Run", ClientId = _cordier.Id, Mode = ModeProjet.Run, BudgetInitial = 10 };
        var build = new Projet { Nom = "Build", ClientId = _cordier.Id, Mode = ModeProjet.Build, BudgetInitial = 10 };
        _b.Entrepot.Enregistrer(run);
        _b.Entrepot.Enregistrer(build);
        foreach (var p in new[] { run, build })
        {
            Ligne(p, 10, 12, 0);   // 120 % consommé
        }

        var projets = _service.Construire().Projets.ToDictionary(p => p.Nom);

        Assert.True(projets["Run"].SuiviEnveloppe);
        Assert.Equal("rouge", projets["Run"].Sante.Niveau);
        Assert.False(projets["Build"].SuiviEnveloppe);
        Assert.Equal("vert", projets["Build"].Sante.Niveau);
    }

    [Fact]
    public void Seuls_les_lots_signes_comptent_dans_l_enveloppe()
    {
        var p = new Projet { Nom = "RSF", ClientId = _cordier.Id, Mode = ModeProjet.Run };
        _b.Entrepot.Enregistrer(p);
        Ligne(p, 30, 27, 6);
        _b.Entrepot.Enregistrer(new LigneBudgetaire { ProjetId = p.Id, Libelle = "Lot 2027-1", Prevu = 9, ResteAFaire = 9, MajLe = J("2026-11-27"), Etape = EtapeLot.EstimationAValider });

        var budget = _service.Construire().Projets.Single().Budget;

        Assert.Equal(30, budget.Prevu);
        Assert.Equal(27, budget.Consomme);
        Assert.Equal(90, budget.Pourcentage);
        Assert.Single(budget.Lignes);
    }
}
