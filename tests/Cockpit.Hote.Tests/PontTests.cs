using System.Text;
using System.Text.Json.Nodes;

namespace Cockpit.Hote.Tests;

/// <summary>
/// Le pont de l'application, de bout en bout : requêtes JSON de l'interface, services d'application,
/// vraie base chiffrée. C'est ce que la fenêtre Windows relaie, sans rien y ajouter.
/// </summary>
public sealed class PontTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    private async Task<(string client, string projet)> CreerClientEtProjet(string nomClient = "Reporters sans frontières", string nomProjet = "RSF", string mode = "run")
    {
        var client = await _p.Executer(new { type = "client.enregistrer", saisie = new { id = (string?)null, nom = nomClient, domaines = new[] { "rsf.example" }, poids = 3, delaiRelance = 3 } });
        Assert.True(client["erreur"] is null, client.ToJsonString());
        var clientId = client["resultat"]!["id"]!.GetValue<string>();
        var projet = await _p.Executer(new
        {
            type = "projet.enregistrer",
            saisie = new { id = (string?)null, nom = nomProjet, clientId, methode = "Libre", mode, modules = Array.Empty<string>(), statut = "actif", budgetInitial = 0, motsCles = Array.Empty<string>(), lienClaude = (string?)null, seuilAlerte = 85, seuilCritique = 100, joursEcheanceProche = 5, tachesEnRetard = true },
        });
        Assert.True(projet["erreur"] is null, projet.ToJsonString());
        return (clientId, projet["resultat"]!["id"]!.GetValue<string>());
    }

    [Fact]
    public async Task Une_base_neuve_donne_un_tableau_de_bord_vide_sans_erreur()
    {
        var reponse = await _p.Appeler("instantane");

        Assert.Null(reponse["erreur"]);
        Assert.Empty(reponse["resultat"]!["projets"]!.AsArray());
        Assert.Equal("2026-12-01", reponse["resultat"]!["aujourdhui"]!.GetValue<string>());
    }

    [Fact]
    public async Task Cree_un_client_et_un_projet_puis_les_montre_au_tableau_de_bord()
    {
        var (_, projet) = await CreerClientEtProjet();

        var instantane = (await _p.Appeler("instantane"))["resultat"]!;
        var resume = Assert.Single(instantane["projets"]!.AsArray())!;
        Assert.Equal("RSF", resume["nom"]!.GetValue<string>());
        Assert.Equal(projet, resume["id"]!.GetValue<string>());
        Assert.True(resume["suiviEnveloppe"]!.GetValue<bool>());
        var fiche = (await _p.Appeler("fiche", new { projetId = projet }))["resultat"]!;
        Assert.Equal("RSF", fiche["nom"]!.GetValue<string>());
        var referentiel = (await _p.Appeler("referentiel"))["resultat"]!;
        Assert.Single(referentiel["clients"]!.AsArray());
    }

    [Fact]
    public async Task Renvoie_l_erreur_de_saisie_avec_son_champ()
    {
        var (_, projet) = await CreerClientEtProjet();

        var reponse = await _p.Executer(new { type = "lot.enregistrer", saisie = new { id = (string?)null, projetId = projet, libelle = "", prevu = 0, consomme = 0, resteAFaire = 0, module = (string?)null, etape = "souhaits" } });

        Assert.Equal("libelle", reponse["champ"]!.GetValue<string>());
        Assert.Contains("libellé est vide", reponse["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null(reponse["resultat"]);
    }

    [Fact]
    public async Task Enregistre_un_lot_a_son_etape_et_ne_le_compte_qu_une_fois_signe()
    {
        var (_, projet) = await CreerClientEtProjet();
        var lot = new { id = (string?)null, projetId = projet, libelle = "Lot 2027-1", prevu = 10, consomme = 0, resteAFaire = 10, module = (string?)null, etape = "validation" };
        var reponse = await _p.Executer(new { type = "lot.enregistrer", saisie = lot });
        var id = reponse["resultat"]!["id"]!.GetValue<string>();

        var avant = (await _p.Appeler("instantane"))["resultat"]!["projets"]![0]!["budget"]!["prevu"]!.GetValue<decimal>();
        await _p.Executer(new { type = "lot.enregistrer", saisie = lot with { id = id, etape = "signe" } });
        var apres = (await _p.Appeler("instantane"))["resultat"]!["projets"]![0]!["budget"]!["prevu"]!.GetValue<decimal>();

        Assert.Equal(0, avant);
        Assert.Equal(10, apres);
    }

    [Fact]
    public async Task Importe_un_texte_colle_le_classe_et_le_retrouve_par_la_recherche()
    {
        var (_, projet) = await CreerClientEtProjet();

        var import = (await _p.Appeler("importerTexte", new { texte = "Bonjour, pouvez-vous valider le cahier de paramétrage avant le 10/12 ? Cordialement" }))["resultat"]!;
        Assert.Equal("1 nouveau, 0 doublon", import["message"]!.GetValue<string>());
        var boite = (await _p.Appeler("boite"))["resultat"]!;
        var element = Assert.Single(boite["elements"]!.AsArray())!;
        Assert.Equal(projet, boite["projets"]![0]!["id"]!.GetValue<string>());

        var classe = await _p.Appeler("validerElement", new { id = element["id"]!.GetValue<string>(), projetId = projet, attente = false });
        Assert.Contains("Classé dans RSF", classe["resultat"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);

        var trouves = (await _p.Appeler("rechercher", new { texte = "paramétrage" }))["resultat"]!.AsArray();
        Assert.NotEmpty(trouves);
        Assert.Empty((await _p.Appeler("boite"))["resultat"]!["elements"]!.AsArray());
    }

    [Fact]
    public async Task Annonce_les_doublons_au_reimport_d_un_meme_fichier()
    {
        await CreerClientEtProjet();
        var csv = Convert.ToBase64String(Encoding.UTF8.GetBytes("Libellé;Prévu;Consommé\nLot 1;10;4\n"));
        var fichier = new[] { new { nom = "budget.csv", contenuBase64 = csv } };

        var premier = (await _p.Appeler("importerFichiers", new { fichiers = fichier }))["resultat"]!;
        var second = (await _p.Appeler("importerFichiers", new { fichiers = fichier }))["resultat"]!;

        Assert.Equal("1 nouveau, 0 doublon", premier["message"]!.GetValue<string>());
        Assert.Equal("0 nouveau, 1 doublon", second["message"]!.GetValue<string>());
        Assert.Equal(1, premier["nouveaux"]!.GetValue<int>());   // l'interface additionne les lots d'un gros import
        Assert.Equal(1, second["doublons"]!.GetValue<int>());
    }

    [Fact]
    public async Task Un_fichier_illisible_est_signale_sans_arreter_les_autres()
    {
        await CreerClientEtProjet();
        var bon = Convert.ToBase64String(Encoding.UTF8.GetBytes("Libellé;Prévu\nLot 1;10\n"));
        var mauvais = Convert.ToBase64String([1, 2, 3, 4]);

        var resultat = (await _p.Appeler("importerFichiers", new { fichiers = new[] { new { nom = "ok.csv", contenuBase64 = bon }, new { nom = "bizarre.xyz", contenuBase64 = mauvais } } }))["resultat"]!;

        Assert.Equal("1 nouveau, 0 doublon", resultat["message"]!.GetValue<string>());
        var erreur = Assert.Single(resultat["erreurs"]!.AsArray())!.GetValue<string>();
        Assert.Contains("bizarre.xyz", erreur, StringComparison.Ordinal);
        Assert.Contains("Le fichier est resté intact", erreur, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pousse_les_evenements_du_bus_vers_l_interface()
    {
        _p.Evenements.Clear();

        await CreerClientEtProjet();

        Assert.Contains(_p.Evenements, e => e["evenement"]!["type"]!.GetValue<string>() == "donnees.modifiees");
    }

    [Fact]
    public async Task Les_relances_ne_sont_pas_encore_disponibles_et_le_disent_clairement()
    {
        var reponse = await _p.Appeler("reporterRelance", new { id = "x", joursOuvres = 3 });

        Assert.Contains("phase 3", reponse["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Une_action_inconnue_ou_une_erreur_interne_ne_fait_pas_tomber_le_pont()
    {
        var inconnue = await _p.Appeler("nimporte");
        Assert.Contains("inconnue", inconnue["erreur"]!.GetValue<string>(), StringComparison.Ordinal);

        var abimee = JsonNode.Parse(await _p.Pont.TraiterAsync("pas du json"))!;
        Assert.Contains("erreur imprévue", abimee["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null((await _p.Appeler("instantane"))["erreur"]);
    }

    [Fact]
    public async Task Les_donnees_survivent_a_la_fermeture_et_ne_sont_pas_lisibles_en_clair()
    {
        await CreerClientEtProjet("Fondation Hans Wilsdorf", "FHW", "build");
        _p.Fermer();

        var octets = File.ReadAllBytes(_p.Emplacements.Base);
        Assert.DoesNotContain("Wilsdorf", Encoding.Latin1.GetString(octets), StringComparison.Ordinal);

        _p.Ouvrir();
        var projets = (await _p.Appeler("instantane"))["resultat"]!["projets"]!.AsArray();
        Assert.Equal("FHW", Assert.Single(projets)!["nom"]!.GetValue<string>());
        Assert.False(projets[0]!["suiviEnveloppe"]!.GetValue<bool>());   // projet en build : aucune enveloppe
    }

    [Fact]
    public async Task Fait_une_sauvegarde_chiffree_par_jour_et_une_seule()
    {
        await CreerClientEtProjet();

        var premiere = _p.Contexte.SauvegarderSiNecessaire();
        var seconde = _p.Contexte.SauvegarderSiNecessaire();

        Assert.NotNull(premiere);
        Assert.Null(seconde);
        Assert.Single(_p.Contexte.Sauvegardes.Lister());
    }
}

/// <summary>Rappel d'import : 9 h un jour ouvré, une seule fois, sauf si un import a déjà eu lieu (décision A43).</summary>
public sealed class RappelImportTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    private static DateTimeOffset A(string jourHeure) => DateTimeOffset.Parse(jourHeure + "+01:00", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Se_declenche_a_9_h_et_pas_a_8_h_45()
    {
        _p.Horloge.Maintenant = A("2026-12-02T08:45:00");
        Assert.False(await _p.Pont.VerifierRappelAsync());

        _p.Horloge.Maintenant = A("2026-12-02T08:59:59");
        Assert.False(await _p.Pont.VerifierRappelAsync());

        _p.Horloge.Maintenant = A("2026-12-02T09:00:00");
        Assert.True(await _p.Pont.VerifierRappelAsync());
        Assert.Contains(_p.Evenements, e => e["evenement"]!["type"]!.GetValue<string>() == "rappel.import");
    }

    [Fact]
    public async Task Ne_se_repete_pas_dans_la_journee()
    {
        _p.Horloge.Maintenant = A("2026-12-02T09:00:00");
        Assert.True(await _p.Pont.VerifierRappelAsync());

        _p.Horloge.Maintenant = A("2026-12-02T09:01:00");
        Assert.False(await _p.Pont.VerifierRappelAsync());
        _p.Horloge.Maintenant = A("2026-12-02T14:00:00");
        Assert.False(await _p.Pont.VerifierRappelAsync());
    }

    [Theory]
    [InlineData("2026-12-05T09:30:00")]   // samedi
    [InlineData("2026-12-25T09:30:00")]   // Noël
    public async Task Ne_se_declenche_ni_le_week_end_ni_un_jour_ferie(string quand)
    {
        _p.Horloge.Maintenant = A(quand);

        Assert.False(await _p.Pont.VerifierRappelAsync());
    }

    [Fact]
    public async Task Ne_se_declenche_pas_si_un_import_a_deja_eu_lieu_aujourd_hui()
    {
        _p.Horloge.Maintenant = A("2026-12-02T08:30:00");
        await _p.Appeler("importerTexte", new { texte = "Bonjour, un petit message." });

        _p.Horloge.Maintenant = A("2026-12-02T09:05:00");

        Assert.False(await _p.Pont.VerifierRappelAsync());
    }
}
