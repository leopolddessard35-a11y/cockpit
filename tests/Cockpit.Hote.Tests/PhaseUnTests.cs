using Cockpit.Domain.Projets;
using Cockpit.Hote;

namespace Cockpit.Hote.Tests;

/// <summary>Fin de la phase 1 : restauration guidée, dossier de dépôt surveillé, export de fichier.</summary>
public sealed class PhaseUnTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    private IEnumerable<string> Clients() => _p.Contexte.Entrepot.Lister<Client>().Select(c => c.Nom).Order();

    [Fact]
    public void La_restauration_programmee_est_appliquee_au_demarrage_et_garde_l_ancienne_base_a_cote()
    {
        _p.Contexte.Entrepot.Enregistrer(new Client { Nom = "Avant" });
        var sauvegarde = _p.Contexte.Sauvegardes.Sauvegarder(_p.Contexte.Base, _p.Contexte.Coffre);
        _p.Contexte.Entrepot.Enregistrer(new Client { Nom = "Apres" });
        Assert.Equal(["Apres", "Avant"], Clients());

        RestaurationEnAttente.Planifier(_p.Emplacements, _p.Contexte.Sauvegardes, Path.GetFileName(sauvegarde.Chemin));
        Assert.True(RestaurationEnAttente.EstPlanifiee(_p.Emplacements));
        _p.Fermer();
        var message = RestaurationEnAttente.AppliquerSiDemandee(_p.Emplacements, _p.Cle, _p.Horloge);
        _p.Ouvrir();

        Assert.Contains("a été restaurée", message);
        Assert.Equal(["Avant"], Clients());
        Assert.False(RestaurationEnAttente.EstPlanifiee(_p.Emplacements));
        Assert.Single(Directory.EnumerateFiles(_p.Dossier, "cockpit.db.avant-restauration-*"));
    }

    [Fact]
    public void Refuse_une_sauvegarde_inconnue_et_ne_fait_rien_sans_demande()
    {
        var erreur = Assert.Throws<InvalidOperationException>(() => RestaurationEnAttente.Planifier(_p.Emplacements, _p.Contexte.Sauvegardes, "..\\autre"));
        Assert.Contains("n'existe plus", erreur.Message);
        Assert.Null(RestaurationEnAttente.AppliquerSiDemandee(_p.Emplacements, _p.Cle, _p.Horloge));
    }

    [Fact]
    public async Task Le_pont_liste_les_sauvegardes_programme_puis_annule_la_restauration()
    {
        var sauvegarde = _p.Contexte.Sauvegardes.Sauvegarder(_p.Contexte.Base, _p.Contexte.Coffre);
        var nom = Path.GetFileName(sauvegarde.Chemin);

        var liste = (await _p.Appeler("sauvegardes"))["resultat"]!;
        Assert.Equal(nom, Assert.Single(liste["sauvegardes"]!.AsArray())!["nom"]!.GetValue<string>());
        Assert.False(liste["restaurationProgrammee"]!.GetValue<bool>());

        var programme = (await _p.Appeler("restaurerSauvegarde", new { nom }))["resultat"]!;
        Assert.Contains("prochaine ouverture", programme["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.True((await _p.Appeler("sauvegardes"))["resultat"]!["restaurationProgrammee"]!.GetValue<bool>());

        await _p.Appeler("annulerRestauration");
        Assert.False((await _p.Appeler("sauvegardes"))["resultat"]!["restaurationProgrammee"]!.GetValue<bool>());
        var inconnue = await _p.Appeler("restaurerSauvegarde", new { nom = "n-importe-quoi" });
        Assert.Contains("n'existe plus", inconnue["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task L_export_refuse_tout_ce_qui_n_est_pas_un_csv()
    {
        var reponse = await _p.Appeler("exporterFichier", new { nom = "..\\..\\evil.exe", contenu = "x" });

        Assert.Contains("Seul un export au format .csv", reponse["erreur"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    private string Deposer(string nom, byte[] octets, bool ancien = true)
    {
        var chemin = Path.Combine(_p.Emplacements.Depot, nom);
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        File.WriteAllBytes(chemin, octets);
        if (ancien)
        {
            File.SetLastWriteTimeUtc(chemin, DateTime.UtcNow.AddMinutes(-5));
        }

        return chemin;
    }

    [Fact]
    public async Task Le_depot_importe_les_fichiers_les_range_dans_importes_et_met_les_illisibles_de_cote()
    {
        var eml = "From: Contact <contact@rsf.example>\r\nTo: moi@aidimpact.example\r\nSubject: Point\r\nMessage-ID: <d1@rsf.example>\r\nDate: Mon, 30 Nov 2026 09:00:00 +0100\r\nContent-Type: text/plain; charset=utf-8\r\n\r\nBonjour.\r\n";
        var bon = Deposer("point.eml", System.Text.Encoding.UTF8.GetBytes(eml));
        var abime = Deposer("abime.xlsx", [1, 2, 3, 4]);
        var autre = Deposer("notes.txt", [65]);                          // format non lu : laissé en place
        var encoreEcrit = Deposer("recent.eml", System.Text.Encoding.UTF8.GetBytes(eml), ancien: false);

        var passage = await new DepotSurveille(_p.Contexte).PasserAsync();

        Assert.Equal((1, 1), (passage.Importes, passage.Illisibles));
        Assert.Contains("1 fichier reçu", passage.Message);
        Assert.True(File.Exists(Path.Combine(_p.Emplacements.Depot, "Importés", "point.eml")));
        Assert.True(File.Exists(Path.Combine(_p.Emplacements.Depot, "Illisibles", "abime.xlsx")));
        Assert.True(File.Exists(autre));
        Assert.True(File.Exists(encoreEcrit));      // pas fini d'être écrit : au prochain passage
        Assert.False(File.Exists(bon) || File.Exists(abime));

        var second = await new DepotSurveille(_p.Contexte).PasserAsync();
        Assert.Equal(0, second.Importes);
        Assert.Null(second.Message);
    }

    [Fact]
    public async Task Le_pont_previent_l_interface_quand_le_depot_a_importe_quelque_chose()
    {
        var eml = "From: Contact <contact@rsf.example>\r\nTo: moi@aidimpact.example\r\nSubject: Point\r\nMessage-ID: <d2@rsf.example>\r\nDate: Mon, 30 Nov 2026 09:00:00 +0100\r\nContent-Type: text/plain; charset=utf-8\r\n\r\nBonjour.\r\n";
        Deposer("point.eml", System.Text.Encoding.UTF8.GetBytes(eml));

        Assert.True(await _p.Pont.ScannerDepotAsync());

        Assert.Contains(_p.Evenements, e => e["evenement"]?["type"]?.GetValue<string>() == "depot.importe");
        Assert.False(await _p.Pont.ScannerDepotAsync());
    }

    private static byte[] Eml(string id, string objet, string corps = "Bonjour.", string de = "contact@rsf.example") =>
        System.Text.Encoding.UTF8.GetBytes($"From: Contact <{de}>\r\nTo: moi@aidimpact.example\r\nSubject: {objet}\r\nMessage-ID: <{id}@x.example>\r\nDate: Mon, 30 Nov 2026 09:00:00 +0100\r\nContent-Type: text/plain; charset=utf-8\r\n\r\n{corps}\r\n");

    [Fact]
    public async Task Un_passage_du_depot_est_un_seul_import_annulable_et_garde_l_original_dans_le_coffre()
    {
        Deposer("a.eml", Eml("l1", "[RSF] Point"));
        Deposer("b.eml", Eml("l2", "[RSF] Planning"));

        var passage = await new DepotSurveille(_p.Contexte).PasserAsync();

        Assert.Equal(2, passage.Importes);
        var imports = _p.Contexte.Entrepot.Lister<Cockpit.Domain.Import.Import>();
        var import = Assert.Single(imports);
        Assert.StartsWith("Outlook (2 fichiers)", import.NomFichier);
        Assert.Equal(2, import.Nouveaux);
        Assert.True(_p.Contexte.Coffre.Lister().Count() >= 2);       // un original par mail, dans le coffre chiffré
    }

    [Fact]
    public async Task La_synchronisation_forcee_prend_un_fichier_ecrit_a_l_instant_et_reclasse_les_mails_en_attente()
    {
        var client = (await _p.Executer(new { type = "client.enregistrer", saisie = new { id = (string?)null, nom = "RSF", domaines = Array.Empty<string>(), poids = 3, delaiRelance = 3 } }))["resultat"]!["id"]!.GetValue<string>();
        await _p.Executer(new { type = "projet.enregistrer", saisie = new { id = (string?)null, nom = "RSF", clientId = client, methode = "Libre", mode = "run", modules = Array.Empty<string>(), statut = "actif", budgetInitial = 0, motsCles = Array.Empty<string>(), lienClaude = (string?)null, seuilAlerte = 85, seuilCritique = 100, joursEcheanceProche = 5, tachesEnRetard = true } });
        await _p.Executer(new { type = "reglages.enregistrer", saisie = new { nom = "Léopold", adresses = new[] { "moi@aidimpact.example" }, lundiPentecoteTravaille = false, feriesAlsaceMoselle = false, nomFacturation = "", rangementAuto = "probables", ignorerReponsesAutomatiques = true } });
        Deposer("recent.eml", Eml("s1", "[RSF] Point", de: "a@rsf-asso.example"), ancien: false);

        var attente = await _p.Appeler("etatOutlook");
        Assert.Equal(1, attente["resultat"]!["enAttente"]!.GetValue<int>());
        Assert.False(attente["resultat"]!["macroDetectee"]!.GetValue<bool>());
        Assert.False(await _p.Pont.ScannerDepotAsync());                   // passage normal : trop récent
        var synchro = (await _p.Appeler("synchroniser"))["resultat"]!;

        Assert.Equal(1, synchro["recus"]!.GetValue<int>());
        Assert.Equal(1, synchro["ranges"]!.GetValue<int>());
        Assert.Contains("Synchronisé", synchro["message"]!.GetValue<string>(), StringComparison.Ordinal);
        var apres = (await _p.Appeler("etatOutlook"))["resultat"]!;
        Assert.Equal(0, apres["enAttente"]!.GetValue<int>());
        Assert.True(apres["macroDetectee"]!.GetValue<bool>());
        Assert.NotNull(apres["dernierRecu"]);
        Assert.Contains("rsf-asso.example", _p.Contexte.Entrepot.Lister<Cockpit.Domain.Projets.Client>().Single().Domaines);   // domaine appris
    }

    [Fact]
    public async Task La_macro_depose_les_mails_recus_et_envoyes_sans_chemin_fige_ni_acces_reseau()
    {
        var macro = (await _p.Appeler("macroOutlook"))["resultat"]!["texte"]!.GetValue<string>();

        Assert.Contains("Application_NewMailEx", macro, StringComparison.Ordinal);
        Assert.Contains("EnvoyesItems_ItemAdd", macro, StringComparison.Ordinal);
        Assert.Contains("Environ(\"USERPROFILE\") & \"\\Cockpit\\\"", macro, StringComparison.Ordinal);
        Assert.Contains("ChrW(244)", macro, StringComparison.Ordinal);          // « Dépôt » écrit sans dépendre de l'encodage
        Assert.Contains("CockpitRattraper", macro, StringComparison.Ordinal);
        Assert.Contains(".part", macro, StringComparison.Ordinal);               // écrit sous un nom provisoire, renommé une fois complet
        Assert.DoesNotContain("http", macro, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CreateObject", macro, StringComparison.OrdinalIgnoreCase);
        Assert.All(macro.Split("\r\n"), l => Assert.True(l.Length < 200));
    }

    [Fact]
    public async Task Le_sous_dossier_du_depot_designe_le_projet_et_apprend_le_domaine_mais_pas_celui_de_jira()
    {
        var client = (await _p.Executer(new { type = "client.enregistrer", saisie = new { id = (string?)null, nom = "Action contre la Faim", domaines = Array.Empty<string>(), poids = 3, delaiRelance = 3 } }))["resultat"]!["id"]!.GetValue<string>();
        await _p.Executer(new { type = "projet.enregistrer", saisie = new { id = (string?)null, nom = "ACF", clientId = client, methode = "Libre", mode = "run", modules = new[] { "AMS", "PIFI" }, statut = "actif", budgetInitial = 0, motsCles = Array.Empty<string>(), lienClaude = (string?)null, seuilAlerte = 85, seuilCritique = 100, joursEcheanceProche = 5, tachesEnRetard = true } });
        await _p.Executer(new { type = "reglages.enregistrer", saisie = new { nom = "Léopold", adresses = new[] { "moi@aidimpact.example" }, lundiPentecoteTravaille = false, feriesAlsaceMoselle = false, nomFacturation = "", rangementAuto = "probables", ignorerReponsesAutomatiques = true } });
        var prepare = (await _p.Appeler("preparerDepot"))["resultat"]!;
        Assert.Equal("ACF", Assert.Single(prepare["projets"]!.AsArray())!.GetValue<string>());
        Assert.True(Directory.Exists(Path.Combine(_p.Emplacements.Depot, "ACF")));

        Deposer(Path.Combine("ACF", "client.eml"), Eml("d1", "Question sur le planning", de: "marie@actioncontrelafaim.example"));
        Deposer(Path.Combine("ACF", "AMS", "autre.eml"), Eml("d2", "Point hebdo", de: "paul@actioncontrelafaim.example"));
        Deposer(Path.Combine("ACF", "JIRA INT", "ticket.eml"), Eml("d3", "[JIRA] (AMS-31) Passage en test", de: "jira@aidimpact.atlassian.net"));
        Deposer(Path.Combine("Divers", "inconnu.eml"), Eml("d4", "Sans projet", de: "x@ailleurs.example"));

        var synchro = (await _p.Appeler("synchroniser"))["resultat"]!;

        Assert.Equal(4, synchro["recus"]!.GetValue<int>());
        var elements = (await _p.Appeler("boite"))["resultat"]!["elements"]!.AsArray();
        Assert.Equal("Sans projet", Assert.Single(elements)!["titre"]!.GetValue<string>());          // « Divers » ne désigne aucun projet
        var acf = _p.Contexte.Entrepot.Lister<Cockpit.Domain.Projets.Client>().Single();
        Assert.Contains("actioncontrelafaim.example", acf.Domaines);
        Assert.DoesNotContain("aidimpact.atlassian.net", acf.Domaines);
        Assert.Contains(_p.Contexte.Entrepot.Lister<Cockpit.Domain.Import.RegleClassement>(), r => r is { Type: Cockpit.Domain.Import.TypeCondition.PrefixeTicket, Valeur: "AMS" });
        var projet = _p.Contexte.Entrepot.Lister<Cockpit.Domain.Projets.Projet>().Single();
        Assert.Equal(3, _p.Contexte.Entrepot.ListerParProjet<Cockpit.Domain.Projets.Echange>(projet.Id).Count);
        Assert.True(File.Exists(Path.Combine(_p.Emplacements.Depot, "Importés", "ACF", "JIRA INT", "ticket.eml")));
    }

    [Fact]
    public async Task Un_zip_de_mails_depose_dans_un_dossier_est_importe_avec_ce_dossier_et_range_une_fois()
    {
        var client = (await _p.Executer(new { type = "client.enregistrer", saisie = new { id = (string?)null, nom = "FAGI", domaines = Array.Empty<string>(), poids = 3, delaiRelance = 3 } }))["resultat"]!["id"]!.GetValue<string>();
        await _p.Executer(new { type = "projet.enregistrer", saisie = new { id = (string?)null, nom = "FAGI", clientId = client, methode = "Libre", mode = "run", modules = Array.Empty<string>(), statut = "actif", budgetInitial = 0, motsCles = Array.Empty<string>(), lienClaude = (string?)null, seuilAlerte = 85, seuilCritique = 100, joursEcheanceProche = 5, tachesEnRetard = true } });
        var chemin = Path.Combine(_p.Emplacements.Depot, "FAGI", "Pieces jointes.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        using (var flux = File.Create(chemin))
        using (var zip = new System.IO.Compression.ZipArchive(flux, System.IO.Compression.ZipArchiveMode.Create))
        {
            foreach (var (nom, id) in new[] { ("Premier.eml", "z1"), ("Second.eml", "z2"), ("Troisieme.eml", "z3") })
            {
                using var entree = zip.CreateEntry(nom).Open();
                entree.Write(Eml(id, $"Sujet {id}", de: "contact@fagi-asso.example"));
            }

            using var texte = zip.CreateEntry("lisez-moi.txt").Open();     // autre fichier du zip : ignoré
            texte.Write([65, 66]);
        }

        File.SetLastWriteTimeUtc(chemin, DateTime.UtcNow.AddMinutes(-5));
        var passage = await new DepotSurveille(_p.Contexte).PasserAsync();

        Assert.Equal(3, passage.Importes);
        var projet = _p.Contexte.Entrepot.Lister<Cockpit.Domain.Projets.Projet>().Single();
        Assert.Equal(3, _p.Contexte.Entrepot.ListerParProjet<Cockpit.Domain.Projets.Echange>(projet.Id).Count);   // le dossier FAGI désigne le projet
        Assert.True(File.Exists(Path.Combine(_p.Emplacements.Depot, "Importés", "FAGI", "Pieces jointes.zip")));
        Assert.False(File.Exists(chemin));
        Assert.Equal(0, new DepotSurveille(_p.Contexte).EnAttente());
    }
}
