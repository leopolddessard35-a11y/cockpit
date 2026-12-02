using System.Text.Json;
using System.Text.Json.Nodes;
using Cockpit.Application.Evenements;
using Cockpit.Application.Import;
using Cockpit.Application.Ports;
using Cockpit.Application.Saisie;
using Cockpit.Domain.Commun;
using Cockpit.Infrastructure.Lecture;

namespace Cockpit.Hote.Pont;

/// <summary>
/// Reçoit les requêtes de l'interface (JSON-RPC simplifié, voir <c>ui/src/pont/pontWebView2.ts</c>), les confie aux
/// services d'application et renvoie la réponse. Sans Windows : la fenêtre ne fait que transporter les messages.
/// Les appels sont traités l'un après l'autre : la base n'a qu'une connexion.
/// </summary>
public sealed class RepartiteurPont : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };
    private readonly ContexteCockpit _ctx;
    private readonly Action<string>? _journaliser;
    private readonly SemaphoreSlim _un = new(1, 1);
    private readonly IDisposable _abonnement;
    private readonly Func<Task<string?>>? _choisirArchive;
    private readonly HashSet<string> _archivesAutorisees = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="choisirArchive">Ouvre le sélecteur de fichier de Windows ; renvoie le chemin choisi, ou <c>null</c> si l'utilisateur annule.</param>
    public RepartiteurPont(ContexteCockpit contexte, Action<string>? journaliser = null, Func<Task<string?>>? choisirArchive = null)
    {
        _choisirArchive = choisirArchive;
        _ctx = contexte;
        _journaliser = journaliser;
        _abonnement = contexte.Bus.Abonner(SurEvenement);
    }

    /// <summary>
    /// Autorise la lecture d'une archive : seules les archives choisies par l'utilisateur dans le sélecteur de fichier
    /// (ou déclarées ici, pour les tests) peuvent être lues, jamais un chemin quelconque envoyé par l'interface.
    /// </summary>
    public void AutoriserArchive(string chemin) => _archivesAutorisees.Add(Path.GetFullPath(chemin));

    /// <summary>Événement du bus à pousser vers l'interface, déjà en JSON.</summary>
    public event Action<string>? Evenement;

    public void Dispose()
    {
        _abonnement.Dispose();
        _un.Dispose();
    }

    private void SurEvenement(EvenementCockpit e)
    {
        var message = e switch
        {
            ImportTermine i => new JsonObject { ["type"] = "import.termine", ["nouveaux"] = i.Nouveaux, ["doublons"] = i.Doublons },
            ElementTraite or ClassementAnnule or ImportAnnule => new JsonObject { ["type"] = "boite.modifiee" },
            DonneesProjetModifiees d => new JsonObject { ["type"] = "donnees.modifiees", ["projetId"] = d.ProjetId?.ToString() },
            _ => null,
        };
        if (message is not null)
        {
            Evenement?.Invoke(new JsonObject { ["evenement"] = message }.ToJsonString(Json));
        }
    }

    /// <summary>
    /// À appeler toutes les minutes : pousse le rappel d'import de 9 h vers l'interface s'il est dû.
    /// Renvoie vrai si un rappel a été envoyé.
    /// </summary>
    public async Task<bool> VerifierRappelAsync()
    {
        string? texte;
        await _un.WaitAsync().ConfigureAwait(false);
        try
        {
            texte = _ctx.Rappel.Verifier();
        }
        finally
        {
            _un.Release();
        }

        if (texte is null)
        {
            return false;
        }

        Evenement?.Invoke(new JsonObject { ["evenement"] = new JsonObject { ["type"] = "rappel.import", ["message"] = texte } }.ToJsonString(Json));
        return true;
    }

    /// <summary>Traite une requête et renvoie la réponse JSON. Ne lève jamais : toute erreur devient une réponse.</summary>
    public async Task<string> TraiterAsync(string requete)
    {
        int? id = null;
        try
        {
            var message = JsonNode.Parse(requete)?.AsObject() ?? throw new JsonException("Requête vide.");
            id = message["id"]?.GetValue<int>();
            var methode = message["methode"]?.GetValue<string>() ?? "";
            var parametres = message["parametres"] as JsonObject ?? [];

            await _un.WaitAsync().ConfigureAwait(false);
            object? resultat;
            try
            {
                resultat = await AppelerAsync(methode, parametres).ConfigureAwait(false);
            }
            finally
            {
                _un.Release();
            }

            return new JsonObject { ["id"] = id, ["resultat"] = JsonSerializer.SerializeToNode(resultat, Json) }.ToJsonString(Json);
        }
        catch (SaisieInvalideException e)
        {
            return Erreur(id, e.Message, e.Champ);
        }
        catch (LectureImpossibleException e)
        {
            // Message écrit pour l'utilisateur, avec l'action à faire (« Le fichier est resté intact. Réessayer, ou l'ignorer »).
            return Erreur(id, e.Message, null);
        }
        catch (InvalidOperationException e)
        {
            // Messages écrits pour l'utilisateur (« Cet élément a déjà été traité. Actualiser… »).
            return Erreur(id, e.Message, null);
        }
        catch (Exception e)
        {
            _journaliser?.Invoke($"{DateTimeOffset.Now:O} {e}");
            return Erreur(id,
                "Une erreur imprévue est survenue : l'opération n'a pas été appliquée et vos données sont intactes. " +
                "Réessayer ; si cela se reproduit, joindre le fichier journal.log du dossier Cockpit à votre message.", null);
        }
    }

    private static string Erreur(int? id, string message, string? champ) =>
        new JsonObject { ["id"] = id, ["erreur"] = message, ["champ"] = champ }.ToJsonString(Json);

    private static T Lire<T>(JsonObject p, string nom) =>
        p[nom] is { } n ? n.Deserialize<T>(Json)! : throw new InvalidOperationException($"Paramètre « {nom} » manquant.");

    private async Task<object?> AppelerAsync(string methode, JsonObject p)
    {
        switch (methode)
        {
            case "instantane": return _ctx.Tableau.Construire();
            case "marquerAction": _ctx.Taches.Marquer(Lire<Guid>(p, "id"), Lire<bool>(p, "faite")); return null;
            case "boite": return VueBoiteEntree.Construire(_ctx.Entrepot, _ctx.Boite, _ctx.Horloge, p["archives"]?.GetValue<bool>() ?? false);
            case "importerFichiers": return await ImporterFichiersAsync(Lire<List<FichierDepose>>(p, "fichiers")).ConfigureAwait(false);
            case "importerTexte": return Compte([_ctx.Import.ImporterTexte(Lire<string>(p, "texte"))], []);
            case "validerElement":
                var attente = Lire<bool>(p, "attente");
                return Traitement(_ctx.Boite.Valider(Lire<Guid>(p, "id"), Lire<Guid>(p, "projetId"), new ChoixValidation(Attente: attente)));
            case "ignorerElement": return Traitement(_ctx.Boite.Ignorer(Lire<Guid>(p, "id")));
            case "annulerDernierClassement": return _ctx.Boite.AnnulerDernier() is { } r ? Traitement(r) : null;
            case "fiche": return _ctx.Vues.Fiche(Lire<Guid>(p, "projetId"));
            case "referentiel": return _ctx.Vues.Referentiel();
            case "livraisons": return _ctx.Vues.Livraisons();
            case "rechercher": return _ctx.Vues.Rechercher(Lire<string>(p, "texte"));
            case "executer": return Executer(p["commande"] as JsonObject ?? throw new InvalidOperationException("Commande manquante."));
            case "choisirArchive": return await ChoisirArchiveAsync().ConfigureAwait(false);
            case "analyserArchive": return _ctx.Pst.Analyser(ArchiveAutorisee(Lire<string>(p, "chemin")));
            case "importerArchive":
                return ImporterArchive(ArchiveAutorisee(Lire<string>(p, "chemin")), Lire<List<string>>(p, "dossiers"),
                    p["depuis"] is { } d && DateOnly.TryParse(d.GetValue<string>(), out var depuis) ? depuis : null, p["total"]?.GetValue<int>() ?? 0,
                    p["rangerAuto"]?.GetValue<bool>() ?? false, p["ignorerSansProjet"]?.GetValue<bool>() ?? false);
            case "analyserSuivi":
                return _ctx.Suivi.Analyser(Lire<string>(p, "nom"), Convert.FromBase64String(Lire<string>(p, "contenuBase64")), LireDepuis(p));
            case "initialiserSuivi": return _ctx.Suivi.Appliquer(LireDepuis(p));
            case "annulerInitialisationSuivi": return Traitement(_ctx.Suivi.AnnulerDerniere());
            case "sauvegardes": return ListerSauvegardes();
            case "restaurerSauvegarde":
                RestaurationEnAttente.Planifier(_ctx.Emplacements, _ctx.Sauvegardes, Lire<string>(p, "nom"));
                return new { message = "Restauration programmée : elle sera faite à la prochaine ouverture de Cockpit. Fermer Cockpit, puis le rouvrir. Votre base actuelle sera conservée à côté." };
            case "annulerRestauration": RestaurationEnAttente.Annuler(_ctx.Emplacements); return null;
            case "exporterFichier": return ExporterFichier(Lire<string>(p, "nom"), Lire<string>(p, "contenu"));
            case "synchroniser": return await SynchroniserAsync().ConfigureAwait(false);
            case "etatOutlook": return EtatOutlook();
            case "preparerDepot": return PreparerDepot();
            case "ouvrirDepot": return OuvrirDepot();
            case "macroOutlook": return new { texte = MacroOutlook.Texte.ReplaceLineEndings("\r\n") };
            case "enregistrerMacro": return EnregistrerMacro();
            case "rangerSurs": return Rangement(_ctx.Boite.RangerTout());
            case "annulerRangementAuto": return Traitement(_ctx.Boite.AnnulerRangementAutomatique());
            case "reporterRelance" or "marquerRelanceRecue" or "annulerRelance":
                throw new InvalidOperationException("Les relances arrivent en phase 3 : cette action n'est pas encore disponible.");
            default:
                throw new InvalidOperationException($"Action « {methode} » inconnue. Mettre l'application à jour, puis réessayer.");
        }
    }

    private string ArchiveAutorisee(string chemin) =>
        _archivesAutorisees.Contains(Path.GetFullPath(chemin))
            ? chemin
            : throw new InvalidOperationException("Cette archive n'a pas été choisie dans la fenêtre d'import. Choisir de nouveau l'archive Outlook.");

    private async Task<object?> ChoisirArchiveAsync()
    {
        if (_choisirArchive is null)
        {
            throw new InvalidOperationException("Le choix d'une archive n'est pas disponible dans cette version de l'application.");
        }

        var chemin = await _choisirArchive().ConfigureAwait(false);
        if (chemin is null)
        {
            return null;
        }

        AutoriserArchive(chemin);
        return new { chemin, nom = Path.GetFileName(chemin) };
    }

    private object ImporterArchive(string chemin, List<string> dossiers, DateOnly? depuis, int total, bool rangerAuto, bool ignorerSansProjet)
    {
        var erreurs = new List<string>();
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        var messages = _ctx.Pst.Lire(chemin, dossiers.ToHashSet(StringComparer.Ordinal), depuis, erreurs)
            .Select(m => (m.Contenu, m.PiecesJointes));
        var compte = _ctx.Import.ImporterArchive(Path.GetFileName(chemin), messages, fait =>
        {
            if (fait % 25 == 0)
            {
                Evenement?.Invoke(new JsonObject { ["evenement"] = new JsonObject { ["type"] = "import.progression", ["fait"] = fait, ["total"] = total } }.ToJsonString(Json));
            }
        }, new OptionsImport(ignorerSansProjet));
        var auto = rangerAuto ? _ctx.Boite.AppliquerAuto(compte.ImportId) : (Ranges: 0, Ignores: 0);
        if (rangerAuto && auto.Ranges == 0 && (_ctx.Entrepot.Lire<Cockpit.Domain.Projets.Profil>(Cockpit.Domain.Projets.Profil.IdUnique) ?? new Cockpit.Domain.Projets.Profil()).RangementAuto == Cockpit.Domain.Import.NiveauRangement.Aucun)
        {
            auto = (_ctx.Boite.RangerLesSurs(compte.ImportId, Cockpit.Domain.Import.NiveauRangement.Surs).Ranges, auto.Ignores);   // la case cochée vaut demande explicite
        }

        var rangement = rangerAuto ? new ResultatRangement(auto.Ranges, [], "") : null;
        var ecartes = compte.Ecartes > 0 ? $", {compte.Ecartes} {Formats.Accorder(compte.Ecartes, "écarté (aucun projet entre crochets)", "écartés (aucun projet entre crochets)")}" : "";
        var aValider = compte.Nouveaux - (rangement?.Ranges ?? 0);
        return new
        {
            message = $"{compte.Nouveaux} {Formats.Accorder(compte.Nouveaux, "nouveau", "nouveaux")}, {compte.Doublons} {Formats.Accorder(compte.Doublons, "doublon", "doublons")}{ecartes}" +
                (rangement is { Ranges: > 0 } ? $" · {rangement.Ranges} rangés automatiquement, {aValider - auto.Ignores} à valider" : "") +
                (auto.Ignores > 0 ? $" · {auto.Ignores} réponses automatiques ignorées" : "") + Duree(chrono),
            ranges = rangement?.Ranges ?? 0,
            ecartes = compte.Ecartes,
            erreurs = erreurs.Take(20).Concat(erreurs.Count > 20 ? [$"… et {erreurs.Count - 20} autres messages ignorés."] : []).ToList(),
            nouveaux = compte.Nouveaux,
            doublons = compte.Doublons,
        };
    }

    private object ListerSauvegardes() => new
    {
        sauvegardes = _ctx.Sauvegardes.Lister().Select(s => new { nom = Path.GetFileName(s.Chemin), libelle = s.Libelle, tailleMo = Math.Max(1, (int)(s.Taille / 1_000_000)) }).ToList(),
        restaurationProgrammee = RestaurationEnAttente.EstPlanifiee(_ctx.Emplacements),
    };

    /// <summary>Écrit un export (CSV) dans Documents\Cockpit : un dossier fixe, un nom nettoyé, jamais un chemin choisi par l'interface.</summary>
    private static object ExporterFichier(string nom, string contenu)
    {
        var propre = new string(Path.GetFileName(nom).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray());
        if (propre.Length == 0 || !propre.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Seul un export au format .csv peut être enregistré. Réessayer depuis le tableau de bord.");
        }

        var dossier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Cockpit");
        Directory.CreateDirectory(dossier);
        var chemin = Path.Combine(dossier, propre);
        File.WriteAllText(chemin, contenu, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));   // BOM : Excel lit les accents
        return new { chemin, message = $"Export enregistré : {chemin}" };
    }

    /// <summary>Prévient l'interface d'un événement venu de la coque (raccourci global, par exemple).</summary>
    public void Emettre(string type) =>
        Evenement?.Invoke(new JsonObject { ["evenement"] = new JsonObject { ["type"] = type } }.ToJsonString(Json));

    /// <summary>Un passage sur le dossier de dépôt ; prévient l'interface s'il a reçu quelque chose.</summary>
    public async Task<bool> ScannerDepotAsync()
    {
        PassageDepot passage;
        await _un.WaitAsync().ConfigureAwait(false);
        try
        {
            passage = await new DepotSurveille(_ctx).PasserAsync().ConfigureAwait(false);
        }
        finally
        {
            _un.Release();
        }

        if (passage.Message is not { } texte)
        {
            return false;
        }

        Evenement?.Invoke(new JsonObject { ["evenement"] = new JsonObject { ["type"] = "depot.importe", ["message"] = texte } }.ToJsonString(Json));
        return true;
    }

    /// <summary>
    /// « Synchroniser maintenant » : prend tout ce qui attend dans le dossier de dépôt (même ce qui vient d'arriver), refait la proposition
    /// de projet de tous les mails encore à valider avec ce que Cockpit a appris, range ce qui est sûr ou probable, puis dit où l'on en est.
    /// </summary>
    private async Task<object> SynchroniserAsync()
    {
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        PassageDepot passage;
        int reclasses;
        ResultatRangement rangement;
        // Appelée depuis TraiterAsync, qui tient déjà le verrou : ne pas le redemander (il n'est pas réentrant).
        passage = await new DepotSurveille(_ctx).PasserAsync(forcer: true).ConfigureAwait(false);
        reclasses = _ctx.Import.Reclasser();
        rangement = _ctx.Boite.RangerTout();

        var vue = VueBoiteEntree.Construire(_ctx.Entrepot, _ctx.Boite, _ctx.Horloge);
        var ranges = passage.Ranges + rangement.Ranges;
        var message = $"Synchronisé en {chrono.Elapsed.TotalSeconds:0.0} s : {passage.Importes} {Formats.Accorder(passage.Importes, "fichier reçu", "fichiers reçus")} d'Outlook, " +
            $"{reclasses} {Formats.Accorder(reclasses, "proposition refaite", "propositions refaites")}, {ranges} {Formats.Accorder(ranges, "mail rangé", "mails rangés")}, " +
            $"{vue.Total} à valider" + (vue.Archives > 0 ? $" ({vue.Archives} {Formats.Accorder(vue.Archives, "archive", "archives")} à part)" : "") + ".";
        return new { message, recus = passage.Importes, illisibles = passage.Illisibles, reclasses, ranges, aValider = vue.Total };
    }

    /// <summary>État du branchement Outlook : dossier surveillé, fichiers en attente, dernier mail reçu par la macro.</summary>
    private object EtatOutlook()
    {
        var depot = new DepotSurveille(_ctx);
        var dossier = _ctx.Emplacements.Depot;
        var imports = _ctx.Entrepot.Lister<Cockpit.Domain.Import.Import>().Where(i => i.NomFichier.StartsWith("Outlook (", StringComparison.Ordinal) && i.Etat != Cockpit.Domain.Import.EtatImport.Annule).ToList();
        var dernier = imports.Count == 0 ? (DateTimeOffset?)null : imports.Max(i => i.Date);
        var illisibles = Path.Combine(dossier, "Illisibles");
        return new
        {
            dossier,
            enAttente = depot.EnAttente(),
            illisibles = Directory.Exists(illisibles) ? Directory.EnumerateFiles(illisibles, "*", SearchOption.AllDirectories).Count() : 0,
            dernierRecu = dernier is { } d ? _ctx.Horloge.EnHeureLocale(d).ToString("yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture) : null,
            macroDetectee = dernier is not null,
        };
    }

    /// <summary>Crée un sous-dossier par projet actif dans le dépôt : on y glisse les mails du dossier Outlook du même nom.</summary>
    private object PreparerDepot()
    {
        var racine = _ctx.Emplacements.Depot;
        Directory.CreateDirectory(racine);
        var noms = new List<string>();
        foreach (var p in _ctx.Entrepot.Lister<Cockpit.Domain.Projets.Projet>().Where(p => p.Statut == Cockpit.Domain.Projets.StatutProjet.Actif).OrderBy(p => p.Nom, StringComparer.CurrentCultureIgnoreCase))
        {
            var propre = new string(p.Nom.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray()).Trim();
            if (propre.Length > 0)
            {
                Directory.CreateDirectory(Path.Combine(racine, propre));
                noms.Add(propre);
            }
        }

        return new { dossier = racine, projets = noms, message = noms.Count == 0
            ? "Aucun projet actif : créer d'abord vos projets, puis préparer les dossiers."
            : $"{noms.Count} {Formats.Accorder(noms.Count, "dossier prêt", "dossiers prêts")} dans {racine}." };
    }

    /// <summary>Ouvre le dossier de dépôt dans l'Explorateur Windows.</summary>
    private object OuvrirDepot()
    {
        var racine = _ctx.Emplacements.Depot;
        Directory.CreateDirectory(racine);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{racine}\"") { UseShellExecute = true });
        return new { dossier = racine };
    }

    /// <summary>Écrit la macro dans Documents\Cockpit (à ouvrir dans le Bloc-notes puis à coller dans Outlook).</summary>
    private static object EnregistrerMacro()
    {
        var dossier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Cockpit");
        Directory.CreateDirectory(dossier);
        var chemin = Path.Combine(dossier, MacroOutlook.NomFichier);
        File.WriteAllText(chemin, MacroOutlook.Texte.ReplaceLineEndings("\r\n"), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return new { chemin, message = $"Macro enregistrée : {chemin}" };
    }

    private static DateOnly LireDepuis(JsonObject p) =>
        p["depuis"] is { } d && DateOnly.TryParse(d.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture, out var depuis) ? depuis : ServiceInitialisationSuivi.DepuisParDefaut;

    /// <summary>Durée réelle de l'import (CDC §12 : viser moins d'une minute), pour savoir si l'import décourage.</summary>
    private static string Duree(System.Diagnostics.Stopwatch chrono) =>
        $" · en {(chrono.Elapsed.TotalSeconds < 10 ? chrono.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) : Math.Round(chrono.Elapsed.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture))} s";

    private static object Rangement(ResultatRangement r) => new { message = r.Message, ranges = r.Ranges };

    private static object Traitement(ResultatTraitement r) => new { r.Message, r.RegleCreee };

    private async Task<object> ImporterFichiersAsync(List<FichierDepose> fichiers)
    {
        var comptes = new List<CompteRenduImport>();
        var erreurs = new List<string>();
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        int ranges = 0, ignores = 0;
        foreach (var f in fichiers)
        {
            try
            {
                var compte = await _ctx.Import.ImporterFichierAsync(f.Nom, Convert.FromBase64String(f.ContenuBase64)).ConfigureAwait(false);
                comptes.Add(compte);
                var auto = _ctx.Boite.AppliquerAuto(compte.ImportId);
                ranges += auto.Ranges;
                ignores += auto.Ignores;
            }
            catch (LectureImpossibleException e)
            {
                erreurs.Add(e.Message);
            }
            catch (FormatException)
            {
                erreurs.Add($"« {f.Nom} » n'a pas pu être lu : le contenu reçu est incomplet. Réessayer de le déposer.");
            }
        }

        return Compte(comptes, erreurs, ranges, ignores, chrono);
    }

    private static object Compte(IReadOnlyList<CompteRenduImport> comptes, List<string> erreurs, int ranges = 0, int ignores = 0, System.Diagnostics.Stopwatch? chrono = null)
    {
        var nouveaux = comptes.Sum(c => c.Nouveaux);
        var doublons = comptes.Sum(c => c.Doublons);
        var message = comptes.Count == 0
            ? "Aucun fichier importé."
            : $"{nouveaux} {Formats.Accorder(nouveaux, "nouveau", "nouveaux")}, {doublons} {Formats.Accorder(doublons, "doublon", "doublons")}" +
              (ranges > 0 ? $" · {ranges} {Formats.Accorder(ranges, "rangé automatiquement", "rangés automatiquement")}" : "") +
              (ignores > 0 ? $" · {ignores} {Formats.Accorder(ignores, "réponse automatique ignorée", "réponses automatiques ignorées")}" : "") + (chrono is null ? "" : Duree(chrono));
        return new { message, erreurs, nouveaux, doublons };
    }

    private ResultatSaisie Executer(JsonObject commande)
    {
        var type = commande["type"]?.GetValue<string>() ?? "";
        T Saisie<T>() => commande["saisie"] is { } n ? n.Deserialize<T>(Json)! : throw new InvalidOperationException("Saisie manquante.");
        Guid Id(string nom) => Guid.TryParse(commande[nom]?.GetValue<string>(), out var g) ? g : throw new InvalidOperationException($"Identifiant « {nom} » invalide.");
        string Texte(string nom) => commande[nom]?.GetValue<string>() ?? "";

        return type switch
        {
            "projet.enregistrer" => _ctx.Saisie.EnregistrerProjet(Saisie<SaisieProjet>()),
            "client.enregistrer" => _ctx.Saisie.EnregistrerClient(Saisie<SaisieClient>()),
            "jalon.enregistrer" => _ctx.Saisie.EnregistrerJalon(Saisie<SaisieJalon>()),
            "lot.enregistrer" => _ctx.Saisie.EnregistrerLot(Saisie<SaisieLot>()),
            "avenant.enregistrer" => _ctx.Saisie.EnregistrerAvenant(Saisie<SaisieAvenant>()),
            "test.enregistrer" => _ctx.Recette.EnregistrerTest(Saisie<SaisieTest>()),
            "test.statut" => _ctx.Recette.ChangerStatut(Saisie<SaisieStatutTest>()),
            "livraison.prete" => _ctx.Recette.DeclarerPrete(Saisie<SaisieLivraisonPrete>()),
            "livraison.avancer" => _ctx.Saisie.AvancerLivraison(Saisie<SaisieLivraison>()),
            "tache.enregistrer" => _ctx.Saisie.EnregistrerTache(Saisie<SaisieTache>()),
            "reglages.enregistrer" => _ctx.Saisie.EnregistrerReglages(Saisie<SaisieReglages>()),
            "absence.enregistrer" => _ctx.Saisie.EnregistrerAbsence(Saisie<SaisieAbsence>()),
            "regle.modifier" => _ctx.Saisie.ModifierRegle(Id("id"), Id("projetId")),
            "supprimer" => _ctx.Saisie.Supprimer(Texte("entite"), Id("id")),
            "restaurer" => _ctx.Saisie.Restaurer(Texte("entite"), Id("id")),
            "import.annuler" => new ResultatSaisie(_ctx.Boite.AnnulerImport(Id("id")).Message),
            _ => throw new InvalidOperationException($"Commande « {type} » inconnue. Mettre l'application à jour, puis réessayer."),
        };
    }

    private sealed record FichierDepose(string Nom, string ContenuBase64);
}
