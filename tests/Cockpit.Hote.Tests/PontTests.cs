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
        Assert.StartsWith("1 nouveau, 0 doublon", import["message"]!.GetValue<string>());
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

        Assert.StartsWith("1 nouveau, 0 doublon", premier["message"]!.GetValue<string>());
        Assert.StartsWith("0 nouveau, 1 doublon", second["message"]!.GetValue<string>());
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

        Assert.StartsWith("1 nouveau, 0 doublon", resultat["message"]!.GetValue<string>());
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

/// <summary>Import d'archives Outlook par le pont : seules les archives choisies par l'utilisateur peuvent être lues.</summary>
public sealed class ArchivePstPontTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    [Fact]
    public async Task Refuse_de_lire_un_chemin_que_l_utilisateur_n_a_pas_choisi()
    {
        var reponse = await _p.Appeler("analyserArchive", new { chemin = "/etc/hostname.pst" });

        Assert.Contains("n'a pas été choisie", reponse["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
        var import = await _p.Appeler("importerArchive", new { chemin = "C:\\Users\\autre\\mails.pst", dossiers = new[] { "Inbox" }, depuis = (string?)null, total = 0 });
        Assert.Contains("n'a pas été choisie", import["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sans_selecteur_de_fichier_le_choix_de_l_archive_est_explique()
    {
        var reponse = await _p.Appeler("choisirArchive");

        Assert.Contains("pas disponible", reponse["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Le_chemin_choisi_dans_le_selecteur_est_ensuite_autorise_et_une_archive_illisible_est_expliquee()
    {
        var archive = Path.Combine(_p.Dossier, "abimee.pst");
        File.WriteAllBytes(archive, new byte[2048]);
        using var pont = new Cockpit.Hote.Pont.RepartiteurPont(_p.Contexte, null, () => Task.FromResult<string?>(archive));

        var choix = JsonNode.Parse(await pont.TraiterAsync("{\"id\":1,\"methode\":\"choisirArchive\",\"parametres\":{}}"))!;
        Assert.Equal("abimee.pst", choix["resultat"]!["nom"]!.GetValue<string>());

        var analyse = JsonNode.Parse(await pont.TraiterAsync(new JsonObject { ["id"] = 2, ["methode"] = "analyserArchive", ["parametres"] = new JsonObject { ["chemin"] = archive } }.ToJsonString()))!;
        Assert.Contains("n'est pas une archive Outlook lisible", analyse["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Une_annulation_dans_le_selecteur_ne_renvoie_rien()
    {
        using var pont = new Cockpit.Hote.Pont.RepartiteurPont(_p.Contexte, null, () => Task.FromResult<string?>(null));

        var reponse = JsonNode.Parse(await pont.TraiterAsync("{\"id\":1,\"methode\":\"choisirArchive\",\"parametres\":{}}"))!;

        Assert.Null(reponse["erreur"]);
        Assert.Null(reponse["resultat"]);
    }
}

public sealed class ArchivePstReellePontTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    /// <summary>Parcours complet sur de vraies archives, si COCKPIT_PST_ECHANTILLONS désigne un dossier de test.</summary>
    [Fact]
    public async Task Choisit_analyse_et_importe_une_vraie_archive_puis_la_retrouve_dans_la_boite_d_entree()
    {
        if (Environment.GetEnvironmentVariable("COCKPIT_PST_ECHANTILLONS") is not { Length: > 0 } dossier)
        {
            return;
        }

        var archive = Directory.GetFiles(dossier, "*.ost").Concat(Directory.GetFiles(dossier, "*.pst"))
            .First(f => new Cockpit.Infrastructure.Lecture.LecteurPst().Analyser(f).TotalMessages > 0);
        using var pont = new Cockpit.Hote.Pont.RepartiteurPont(_p.Contexte, null, () => Task.FromResult<string?>(archive));
        var evenements = new List<string>();
        pont.Evenement += evenements.Add;
        async Task<JsonNode> Appel(string methode, object parametres) =>
            JsonNode.Parse(await pont.TraiterAsync(new JsonObject { ["id"] = 1, ["methode"] = methode, ["parametres"] = System.Text.Json.JsonSerializer.SerializeToNode(parametres) }.ToJsonString()))!;

        var choix = await Appel("choisirArchive", new { });
        var apercu = (await Appel("analyserArchive", new { chemin = choix["resultat"]!["chemin"]!.GetValue<string>() }))["resultat"]!;
        var dossiers = apercu["dossiers"]!.AsArray().Where(d => d!["messages"]!.GetValue<int>() > 0).Select(d => d!["chemin"]!.GetValue<string>()).ToArray();
        var total = apercu["totalMessages"]!.GetValue<int>();

        var import = (await Appel("importerArchive", new { chemin = archive, dossiers, depuis = (string?)null, total }))["resultat"]!;

        Assert.Equal(total, import["nouveaux"]!.GetValue<int>());
        var boite = (await Appel("boite", new { }))["resultat"]!;
        Assert.Equal(total, boite["elements"]!.AsArray().Count);
        Assert.Contains(evenements, e => e.Contains("import.termine", StringComparison.Ordinal));
        var rejoue = (await Appel("importerArchive", new { chemin = archive, dossiers, depuis = (string?)null, total }))["resultat"]!;
        Assert.Equal(total, rejoue["doublons"]!.GetValue<int>());
    }
}

public sealed class RangementPontTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    [Fact]
    public async Task Un_mail_dont_l_objet_nomme_le_projet_se_range_d_un_coup_et_l_annulation_le_remet_dans_la_boite()
    {
        var client = (await _p.Executer(new { type = "client.enregistrer", saisie = new { id = (string?)null, nom = "RSF", domaines = Array.Empty<string>(), poids = 3, delaiRelance = 3 } }))["resultat"]!["id"]!.GetValue<string>();
        await _p.Executer(new { type = "projet.enregistrer", saisie = new { id = (string?)null, nom = "RSF", clientId = client, methode = "Libre", mode = "run", modules = Array.Empty<string>(), statut = "actif", budgetInitial = 0, motsCles = Array.Empty<string>(), lienClaude = (string?)null, seuilAlerte = 85, seuilCritique = 100, joursEcheanceProche = 5, tachesEnRetard = true } });
        await _p.Executer(new { type = "reglages.enregistrer", saisie = new { nom = "Léopold", adresses = new[] { "moi@aidimpact.example" }, lundiPentecoteTravaille = false, feriesAlsaceMoselle = false, nomFacturation = "", rangementAuto = "aucun", ignorerReponsesAutomatiques = true } });
        var eml = "From: Contact <contact@rsf.example>\r\nTo: moi@aidimpact.example\r\nSubject: RE: [rsf] Point du lundi\r\nMessage-ID: <a1@rsf.example>\r\nDate: Mon, 30 Nov 2026 09:00:00 +0100\r\nContent-Type: text/plain; charset=utf-8\r\n\r\nBonjour, voici le point.\r\n";
        var depose = new[] { new { nom = "point.eml", contenuBase64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(eml)) } };
        await _p.Appeler("importerFichiers", new { fichiers = depose });

        var avant = (await _p.Appeler("boite"))["resultat"]!;
        Assert.Equal(1, avant["surs"]!.GetValue<int>());

        var rangement = (await _p.Appeler("rangerSurs"))["resultat"]!;
        Assert.Equal(1, rangement["ranges"]!.GetValue<int>());
        var apres = (await _p.Appeler("boite"))["resultat"]!;
        Assert.Empty(apres["elements"]!.AsArray());
        Assert.Equal(1, apres["rangesAutomatiquement"]!.GetValue<int>());

        var annule = (await _p.Appeler("annulerRangementAuto"))["resultat"]!;
        Assert.Equal("1 mail remis dans la boîte d'entrée.", annule["message"]!.GetValue<string>());
        Assert.Single((await _p.Appeler("boite"))["resultat"]!["elements"]!.AsArray());
    }
}

public sealed class RangementALImportTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    private static object Depose(string objet, string id, string de = "contact@rsf.example", string extra = "") => new
    {
        fichiers = new[] { new { nom = $"{id}.eml", contenuBase64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
            $"From: Contact <{de}>\r\nTo: moi@aidimpact.example\r\nSubject: {objet}\r\nMessage-ID: <{id}@x.example>\r\nDate: Mon, 30 Nov 2026 09:00:00 +0100\r\n{extra}Content-Type: text/plain; charset=utf-8\r\n\r\nBonjour.\r\n")) } },
    };

    [Fact]
    public async Task A_l_import_les_mails_surs_et_probables_sont_ranges_seuls_et_les_reponses_automatiques_ignorees()
    {
        var client = (await _p.Executer(new { type = "client.enregistrer", saisie = new { id = (string?)null, nom = "RSF", domaines = new[] { "rsf.example" }, poids = 3, delaiRelance = 3 } }))["resultat"]!["id"]!.GetValue<string>();
        await _p.Executer(new { type = "projet.enregistrer", saisie = new { id = (string?)null, nom = "RSF", clientId = client, methode = "Libre", mode = "run", modules = Array.Empty<string>(), statut = "actif", budgetInitial = 0, motsCles = Array.Empty<string>(), lienClaude = (string?)null, seuilAlerte = 85, seuilCritique = 100, joursEcheanceProche = 5, tachesEnRetard = true } });

        var sur = (await _p.Appeler("importerFichiers", Depose("[RSF] Point", "a1")))["resultat"]!;
        var probable = (await _p.Appeler("importerFichiers", Depose("Une question", "a2")))["resultat"]!;
        var inconnu = (await _p.Appeler("importerFichiers", Depose("Sans lien", "a3", de: "inconnu@autre.example")))["resultat"]!;
        var absence = (await _p.Appeler("importerFichiers", Depose("Absence du bureau", "a4", extra: "Auto-Submitted: auto-replied\r\n")))["resultat"]!;

        Assert.Contains("1 rangé automatiquement", sur["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("1 rangé automatiquement", probable["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.DoesNotContain("rangé", inconnu["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("réponse automatique ignorée", absence["message"]!.GetValue<string>(), StringComparison.Ordinal);
        var boite = (await _p.Appeler("boite"))["resultat"]!;
        Assert.Equal("Sans lien", Assert.Single(boite["elements"]!.AsArray())!["titre"]!.GetValue<string>());
        Assert.Equal(0, boite["classes"]!.GetValue<int>());
    }
}

public sealed class SuiviPontTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    [Fact]
    public async Task Un_fichier_qui_n_est_pas_un_classeur_est_refuse_sans_rien_creer()
    {
        var reponse = await _p.Appeler("analyserSuivi", new { nom = "faux.xlsx", contenuBase64 = Convert.ToBase64String(new byte[] { 1, 2, 3, 4 }), depuis = "2024-08-01" });

        Assert.Contains("n'a pas pu être lu", reponse["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
        var refus = await _p.Appeler("initialiserSuivi", new { depuis = "2024-08-01" });
        Assert.Contains("Aucun fichier de suivi", refus["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("Aucune initialisation à annuler.", (await _p.Appeler("annulerInitialisationSuivi"))["resultat"]!["message"]!.GetValue<string>());
    }
}

public sealed class LivraisonPontTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    [Fact]
    public async Task Une_livraison_passee_remonte_au_tableau_de_bord_puis_se_clot_par_le_pv_signe_et_la_facturation()
    {
        var client = (await _p.Executer(new { type = "client.enregistrer", saisie = new { id = (string?)null, nom = "RSF", domaines = Array.Empty<string>(), poids = 3, delaiRelance = 3 } }))["resultat"]!["id"]!.GetValue<string>();
        var projet = (await _p.Executer(new { type = "projet.enregistrer", saisie = new { id = (string?)null, nom = "RSF", clientId = client, methode = "Libre", mode = "run", modules = Array.Empty<string>(), statut = "actif", budgetInitial = 0, motsCles = Array.Empty<string>(), lienClaude = (string?)null, seuilAlerte = 85, seuilCritique = 100, joursEcheanceProche = 5, tachesEnRetard = true } }))["resultat"]!["id"]!.GetValue<string>();
        await _p.Executer(new { type = "reglages.enregistrer", saisie = new { nom = "Léopold", adresses = new[] { "moi@aidimpact.example" }, lundiPentecoteTravaille = false, feriesAlsaceMoselle = false, nomFacturation = "Julie" } });
        var jalon = (await _p.Executer(new { type = "jalon.enregistrer", saisie = new { id = (string?)null, projetId = projet, libelle = "Livraison lot 2", date = "2026-11-27", type = "jalon", atteint = false, confirmerJourNonOuvre = true, module = (string?)null, typePv = (string?)null, devisId = (string?)null, sansPv = false, facturable = true } }))["resultat"]!["id"]!.GetValue<string>();

        var avant = (await _p.Appeler("instantane"))["resultat"]!["livraisons"]!.AsArray();
        Assert.Equal("pv-a-emettre", Assert.Single(avant)!["etat"]!.GetValue<string>());

        await _p.Executer(new { type = "livraison.avancer", saisie = new { jalonId = jalon, etape = "pv-signe", date = (string?)null, numero = "PV-12" } });
        var rappel = Assert.Single((await _p.Appeler("instantane"))["resultat"]!["livraisons"]!.AsArray())!;
        Assert.Equal("facturation", rappel["etat"]!.GetValue<string>());
        Assert.Contains("dire à Julie de facturer", rappel["message"]!.GetValue<string>(), StringComparison.Ordinal);

        await _p.Executer(new { type = "livraison.avancer", saisie = new { jalonId = jalon, etape = "facturation-demandee", date = (string?)null, numero = (string?)null } });
        Assert.Empty((await _p.Appeler("instantane"))["resultat"]!["livraisons"]!.AsArray());
    }
}

public sealed class RecettePontTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    [Fact]
    public async Task La_recette_passe_par_le_pont_un_test_ko_verrouille_la_livraison_et_le_forcage_exige_un_motif()
    {
        var client = (await _p.Executer(new { type = "client.enregistrer", saisie = new { id = (string?)null, nom = "GARDP", domaines = Array.Empty<string>(), poids = 3, delaiRelance = 3 } }))["resultat"]!["id"]!.GetValue<string>();
        var projet = (await _p.Executer(new { type = "projet.enregistrer", saisie = new { id = (string?)null, nom = "GARDP", clientId = client, methode = "Libre", mode = "build", modules = Array.Empty<string>(), statut = "actif", budgetInitial = 0, motsCles = Array.Empty<string>(), lienClaude = (string?)null, seuilAlerte = 85, seuilCritique = 100, joursEcheanceProche = 5, tachesEnRetard = true } }))["resultat"]!["id"]!.GetValue<string>();
        var jalon = (await _p.Executer(new { type = "jalon.enregistrer", saisie = new { id = (string?)null, projetId = projet, libelle = "Livraison lot 2", date = "2026-12-10", type = "jalon", atteint = false, confirmerJourNonOuvre = true, module = (string?)null, typePv = (string?)null, devisId = (string?)null, sansPv = false, facturable = true } }))["resultat"]!["id"]!.GetValue<string>();
        var test = (await _p.Executer(new { type = "test.enregistrer", saisie = new { id = (string?)null, projetId = projet, livraisonId = jalon, titre = "Export", scenario = "", resultatAttendu = "", resultatObtenu = "", exigence = (string?)null, versionTestee = (string?)null } }))["resultat"]!["id"]!.GetValue<string>();

        foreach (var statut in new[] { "pret", "en-cours", "ko" })
        {
            Assert.Null((await _p.Executer(new { type = "test.statut", saisie = new { testId = test, statut, resultatObtenu = (string?)null, versionTestee = (string?)null } }))["erreur"]);
        }

        var refus = await _p.Executer(new { type = "livraison.prete", saisie = new { jalonId = jalon, forcer = false, motif = (string?)null, annuler = false } });
        Assert.Contains("ne peut pas être prête", refus["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
        var sansMotif = await _p.Executer(new { type = "livraison.prete", saisie = new { jalonId = jalon, forcer = true, motif = " ", annuler = false } });
        Assert.Equal("motif", sansMotif["champ"]!.GetValue<string>());

        var fiche = (await _p.Appeler("fiche", new { projetId = projet }))["resultat"]!;
        Assert.Equal("ko", fiche["tests"]![0]!["statut"]!.GetValue<string>());
        var livraison = Assert.Single((await _p.Appeler("livraisons"))["resultat"]!.AsArray())!;
        Assert.Equal("0 sur 1 tests OK", livraison["jauge"]!.GetValue<string>());
        var sante = (await _p.Appeler("instantane"))["resultat"]!["projets"]![0]!["sante"]!;
        Assert.Equal("rouge", sante["niveau"]!.GetValue<string>());
    }
}
