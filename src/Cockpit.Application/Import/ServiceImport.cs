using Cockpit.Application.Evenements;
using Cockpit.Application.Ports;
using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Import;
using Cockpit.Domain.Livraisons;
using Cockpit.Domain.Projets;

namespace Cockpit.Application.Import;

/// <summary>Compte rendu d'un import : « 12 nouveaux, 3 doublons » (CDC §15).</summary>
/// <param name="Ecartes">Messages non importés parce que l'objet ne nomme aucun projet (option de l'import d'archive).</param>
public sealed record CompteRenduImport(Guid ImportId, int Nouveaux, int Doublons, string Message, int Ecartes = 0);

/// <summary>Choix propres à un import d'archive.</summary>
/// <param name="IgnorerSansProjetReconnu">Ne garder que les messages dont l'objet nomme un projet entre crochets.</param>
public sealed record OptionsImport(bool IgnorerSansProjetReconnu = false);

/// <summary>
/// Import d'un fichier ou d'un texte collé (CDC §3) : lecture locale, archivage de l'original,
/// dédoublonnage, rattachement au fil, proposition de classement et d'actions, dépôt dans la boîte d'entrée.
/// </summary>
public sealed class ServiceImport(
    IEntrepot entrepot,
    ICoffreFichiers coffre,
    ILecteurFichiers lecteur,
    IHorloge horloge,
    BusEvenements bus,
    Func<CalendrierTravail> calendrier)
{
    public async Task<CompteRenduImport> ImporterFichierAsync(string nomFichier, byte[] octets, CancellationToken annulation = default)
    {
        var lecture = await lecteur.LireAsync(nomFichier, octets, annulation).ConfigureAwait(false);
        return Enregistrer(lecture);
    }

    /// <summary>
    /// Importe plusieurs fichiers d'un coup comme un seul import (le dossier de dépôt surveillé : un passage = un import, annulable en bloc),
    /// et non un import par mail. Les fichiers illisibles sont renvoyés avec leur nom, sans arrêter les autres. L'original de chaque
    /// fichier est rangé dans le coffre chiffré.
    /// </summary>
    public async Task<(CompteRenduImport? Compte, IReadOnlyList<string> Illisibles)> ImporterLotAsync(
        string nomLot, IReadOnlyList<(string Nom, byte[] Octets, string? Dossier)> fichiers, CancellationToken annulation = default)
    {
        var flux = new List<(ContenuImporte Contenu, IReadOnlyDictionary<string, byte[]> Pieces)>();
        var illisibles = new List<string>();
        foreach (var (nom, octets, dossier) in fichiers)
        {
            try
            {
                var lecture = await lecteur.LireAsync(nom, octets, annulation).ConfigureAwait(false);
                var pieces = new Dictionary<string, byte[]>(lecture.PiecesJointes) { [lecture.EmpreinteOriginal] = lecture.Original };
                flux.AddRange(lecture.Contenus.Select(c => (dossier is null ? c : c with { Dossier = dossier }, (IReadOnlyDictionary<string, byte[]>)pieces)));
            }
            catch (LectureImpossibleException)
            {
                illisibles.Add(nom);
            }
        }

        if (flux.Count == 0)
        {
            return (null, illisibles);
        }

        var descriptif = System.Text.Encoding.UTF8.GetBytes($"{nomLot} importé le {horloge.Maintenant:O} : {flux.Count} éléments.");
        return (EnregistrerFlux(nomLot, Empreinte.DepuisOctets(descriptif), descriptif, new Dictionary<string, byte[]>(), flux, null, null), illisibles);
    }

    public CompteRenduImport ImporterTexte(string texte) => Enregistrer(lecteur.LireTexteColle(texte, horloge.Aujourdhui));

    /// <summary>
    /// Résumé de l'analyse d'un tableau. Pour un export de tickets de plusieurs projets, il dit où irait chaque groupe
    /// (« ACF → ACF »), pour que rien ne soit rangé sans que l'utilisateur le voie.
    /// </summary>
    private static string ResumeTableau(TableauInterprete? tableau, IReadOnlyList<Projet> projets, IReadOnlyDictionary<Guid, Client> clients)
    {
        if (tableau is null)
        {
            return "";
        }

        if (tableau.Genre != GenreTableau.Tickets)
        {
            return tableau.Resume;
        }

        var groupes = RoutageTickets.Router(tableau.Tickets, projets, clients, null);
        if (groupes.Count <= 1)
        {
            return tableau.Resume;
        }

        var lignes = groupes.Where(g => g.Ouverts > 0 || g.Projet is not null).OrderByDescending(g => g.Ouverts).Select(g =>
        {
            var source = g.CleExterne ?? "?";
            return g.Projet is { } p
                ? $"{source} → {p.Nom} ({g.AFaire} à faire, {g.EnAttente} en attente client)"
                : $"{source} → ignoré, {g.Raison} ({g.AFaire} à faire, {g.EnAttente} en attente client)";
        });
        return $"{tableau.Resume} Répartition : {string.Join(" ; ", lignes)}.";
    }

    private CompteRenduImport Enregistrer(ResultatLecture lecture) =>
        EnregistrerFlux(lecture.NomFichier, lecture.EmpreinteOriginal, lecture.Original, lecture.PiecesJointes,
            lecture.Contenus.Select(c => (c, (IReadOnlyDictionary<string, byte[]>)new Dictionary<string, byte[]>())), null, null);

    /// <summary>
    /// Import d'une archive Outlook (.pst) : un seul import, annulable en bloc, quel que soit le nombre de messages (décision A48).
    /// L'archive elle-même n'est pas copiée : un court descriptif tient lieu d'original. Les pièces jointes de chaque message
    /// sont rangées dans le coffre chiffré au fil de l'eau. <paramref name="progression"/> reçoit le nombre de messages traités.
    /// </summary>
    public CompteRenduImport ImporterArchive(string nomArchive, IEnumerable<(ContenuImporte Contenu, IReadOnlyDictionary<string, byte[]> Pieces)> messages, Action<int>? progression = null, OptionsImport? options = null)
    {
        var descriptif = System.Text.Encoding.UTF8.GetBytes($"Archive Outlook « {nomArchive} » importée le {horloge.Maintenant:O}. L'archive n'est pas copiée dans Cockpit : elle reste où elle est.");
        return EnregistrerFlux(nomArchive, Empreinte.DepuisOctets(descriptif), descriptif, new Dictionary<string, byte[]>(), messages, progression, options);
    }

    private CompteRenduImport EnregistrerFlux(
        string nomFichier, string empreinteOriginal, byte[] original, IReadOnlyDictionary<string, byte[]> piecesJointes,
        IEnumerable<(ContenuImporte Contenu, IReadOnlyDictionary<string, byte[]> Pieces)> flux, Action<int>? progression, OptionsImport? options)
    {
        var import = new Domain.Import.Import { Date = horloge.Maintenant, NomFichier = nomFichier, EmpreinteOriginal = empreinteOriginal };
        var nouveaux = 0;
        var doublons = 0;
        var ecartes = 0;

        entrepot.EnTransaction(() =>
        {
            coffre.Deposer(original);
            foreach (var piece in piecesJointes.Values)
            {
                coffre.Deposer(piece);
            }

            var profil = entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil();
            var clients = entrepot.Lister<Client>().ToDictionary(c => c.Id);
            var projets = entrepot.Lister<Projet>().Where(p => p.Statut == StatutProjet.Actif).ToList();
            var contexte = ConstruireContexte(profil, clients, projets);
            var projetParFil = new Dictionary<Guid, Guid>();
            foreach (var e in entrepot.Lister<Echange>())
            {
                projetParFil.TryAdd(e.FilId, e.ProjetId);
            }

            var attentes = entrepot.Lister<Attente>().Where(a => !a.Close).ToList();
            var filDesEchanges = entrepot.Lister<Echange>().ToDictionary(e => e.Id, e => e.FilId);
            var domainesInternes = profil.Adresses.Select(a => new Adresse("", a).Domaine).ToHashSet();
            var vus = new HashSet<string>();
            var cal = calendrier();
            // Livraisons dont le PV n'est pas signé, pour rattacher un PV lu à la bonne livraison (décision A50).
            var devisParId = entrepot.Lister<Avenant>().ToDictionary(a => a.Id);
            var livrables = projets.SelectMany(p => entrepot.ListerParProjet<Jalon>(p.Id).Select(j => (Projet: p, Jalon: j)))
                .Where(x => Livrables.PvAttendu(x.Jalon) && x.Jalon.PvSigneLe is null)
                .Select(x => new LivrableConnu(x.Jalon.Id, x.Projet.Id, x.Projet.Nom, x.Jalon.Libelle,
                    x.Jalon.DevisId is { } d && devisParId.TryGetValue(d, out var dv) ? dv.Numero : null)).ToList();

            // Mois en cours et mois dernier : actifs ; avant : archives, rangées sans action (décision A57).
            var aujourdhuiLocal = horloge.Aujourdhui;
            var debutActifs = new DateOnly(aujourdhuiLocal.Year, aujourdhuiLocal.Month, 1).AddMonths(-1);

            var traites = 0;
            foreach (var (contenu, piecesDuMessage) in flux)
            {
                foreach (var piece in piecesDuMessage.Values)
                {
                    coffre.Deposer(piece);
                }

                progression?.Invoke(++traites);
                if (options?.IgnorerSansProjetReconnu == true && EtiquettesObjet.Reconnaitre(contenu.Objet, contexte.Projets) is null)
                {
                    ecartes++;
                    continue;
                }

                var empreinte = Empreinte.Calculer(contenu);
                if (!vus.Add(empreinte) || entrepot.ElementParEmpreinte(empreinte) is not null)
                {
                    doublons++;
                    continue;
                }

                var sens = Classement.DeterminerSens(contenu, profil.Adresses);
                var analyse = contenu.Source == TypeSource.Mail ? NaturesMail.Analyser(contenu, sens) : null;
                var fil = Fils.Trouver(contenu, entrepot.FilParMessageId, entrepot.FilParObjet);
                Guid? projetDuFil = fil.Rattachement != RattachementFil.NouveauFil && projetParFil.TryGetValue(fil.FilId, out var pf) ? pf : null;
                var proposition = Classement.Proposer(contenu, contexte with { ProjetDuFil = projetDuFil });
                var indices = ExtracteurIndices.Analyser($"{contenu.Objet}\n{contenu.Corps}", horloge.Aujourdhui);
                var tableau = contenu.Tableau is { } t ? InterpretationTableau.Interpreter(t, horloge.Aujourdhui) : null;
                var client = proposition.ProjetId is { } pid && projets.FirstOrDefault(p => p.Id == pid) is { } projet
                    && clients.TryGetValue(projet.ClientId, out var cl) ? cl : null;

                var actions = SuggestionActions.Suggerer(contenu, new ContexteSuggestion
                {
                    Sens = sens,
                    Indices = indices,
                    Tableau = tableau,
                    ExpediteurInterne = contenu.De is { } de && domainesInternes.Contains(de.Domaine),
                    AttentesDuFil = attentes
                        .Where(a => a.EchangeId is { } echangeAttente && filDesEchanges.TryGetValue(echangeAttente, out var f) && f == fil.FilId)
                        .Select(a => new AttenteOuverte(a.Id, a.Attendu)).ToList(),
                    DelaiClientJoursOuvres = client?.DelaiRelanceJoursOuvres ?? 3,
                    Aujourdhui = horloge.Aujourdhui,
                    Decalage = horloge.Maintenant.Offset,
                    Calendrier = cal,
                    Livrables = livrables,
                });

                if (analyse is { Nature: NatureMail.NotificationJira })
                {
                    actions = [new ActionSuggeree(TypeAction.Archiver,
                        analyse.Tickets.Count > 0 ? $"Rattacher la notification au projet et aux tickets {string.Join(", ", analyse.Tickets.Take(3))}" : "Rattacher la notification au projet")];
                }

                var archive = contenu.Source is TypeSource.Mail or TypeSource.Calendrier
                    && contenu.Date is { } dateMail && horloge.JourLocal(dateMail) < debutActifs;

                var element = new ElementBoite
                {
                    Nature = analyse?.Nature,
                    Tickets = analyse?.Tickets ?? [],
                    Archive = archive,
                    ImportId = import.Id,
                    Contenu = tableau?.Genre == GenreTableau.Tickets && contenu.Tableau is { } complet
                        ? contenu with { Tableau = InterpretationTableau.ReduireAuxTickets(complet) }
                        : contenu,
                    Empreinte = empreinte,
                    EmpreinteOriginal = empreinteOriginal,
                    Sens = sens,
                    FilId = fil.FilId,
                    Proposition = proposition,
                    Actions = actions,
                    AttenteProposee = sens == Sens.Envoye && actions.Any(a => a.Type == TypeAction.OuvrirAttente),
                    ResumeTableau = ResumeTableau(tableau, projets, clients),
                };
                entrepot.Enregistrer(element);
                entrepot.IndexerEmpreinte(empreinte, element.Id, import.Id);
                var messageId = string.IsNullOrWhiteSpace(contenu.MessageId) ? null : Empreinte.NormaliserMessageId(contenu.MessageId);
                entrepot.IndexerFil(fil.FilId, messageId, contenu.Source == TypeSource.Mail ? Objet.Cle(contenu.Objet) : "");
                nouveaux++;
            }

            entrepot.Enregistrer(import with { Nouveaux = nouveaux, Doublons = doublons });
        });

        var final = import with { Nouveaux = nouveaux, Doublons = doublons };
        bus.Publier(new ImportTermine(import.Id, nouveaux, doublons));
        return new CompteRenduImport(import.Id, nouveaux, doublons, final.CompteRendu, ecartes);
    }

    private ContexteClassement ConstruireContexte(Profil profil, IReadOnlyDictionary<Guid, Client> clients, IReadOnlyList<Projet> projets)
    {
        var regles = entrepot.Lister<RegleClassement>();
        return new ContexteClassement
        {
            AdressesUtilisateur = profil.Adresses,
            Projets = projets.Select(p => new ProjetClassable(p.Id, p.Nom,
                clients.TryGetValue(p.ClientId, out var c) ? c.Domaines : [], p.MotsCles) { Alias = NomsAlternatifs(p, projets, clients) }).ToList(),
            Regles = regles,
            PrefixesTickets = PrefixesDeTickets(regles, projets),
        };
    }

    /// <summary>
    /// Préfixe de ticket (« AMS ») → projet : les règles apprises, puis les tâches importées depuis Jira (référence « AMS-214 »).
    /// Un préfixe porté par deux projets n'est pas retenu.
    /// </summary>
    private IReadOnlyDictionary<string, Guid> PrefixesDeTickets(IReadOnlyList<RegleClassement> regles, IReadOnlyList<Projet> projets)
    {
        var parPrefixe = new Dictionary<string, HashSet<Guid>>(StringComparer.Ordinal);
        foreach (var r in regles.Where(r => r.Type == TypeCondition.PrefixeTicket))
        {
            parPrefixe.TryAdd(r.Valeur.ToUpperInvariant(), []);
            parPrefixe[r.Valeur.ToUpperInvariant()].Add(r.ProjetId);
        }

        foreach (var p in projets)
        {
            foreach (var t in entrepot.ListerParProjet<Tache>(p.Id).Where(t => t.ReferenceExterne is { Length: > 0 } r && r.Contains('-', StringComparison.Ordinal)))
            {
                var reference = t.ReferenceExterne!;
                var prefixe = reference[..reference.LastIndexOf('-')].ToUpperInvariant();
                parPrefixe.TryAdd(prefixe, []);
                parPrefixe[prefixe].Add(p.Id);
            }
        }

        return parPrefixe.Where(x => x.Value.Count == 1).ToDictionary(x => x.Key, x => x.Value.First());
    }

    /// <summary>
    /// Refait la proposition de projet des mails encore à valider, avec ce que Cockpit a appris depuis (domaines, préfixes de tickets,
    /// règles) : après le rangement des mails sûrs, la plupart des autres deviennent reconnaissables (décision A57).
    /// </summary>
    public int Reclasser(Guid? importId = null)
    {
        var modifies = 0;
        entrepot.EnTransaction(() =>
        {
            var profil = entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil();
            var clients = entrepot.Lister<Client>().ToDictionary(c => c.Id);
            var projets = entrepot.Lister<Projet>().Where(p => p.Statut == StatutProjet.Actif).ToList();
            var contexte = ConstruireContexte(profil, clients, projets);
            var projetParFil = new Dictionary<Guid, Guid>();
            foreach (var e in entrepot.Lister<Echange>())
            {
                projetParFil.TryAdd(e.FilId, e.ProjetId);
            }

            foreach (var element in entrepot.Lister<ElementBoite>().Where(e => e.Etat == EtatElement.AValider && (importId is null || e.ImportId == importId)).ToList())
            {
                Guid? duFil = projetParFil.TryGetValue(element.FilId, out var pf) ? pf : null;
                var proposition = Classement.Proposer(element.Contenu, contexte with { ProjetDuFil = duFil });
                if (proposition.ProjetId != element.Proposition.ProjetId || proposition.Origine != element.Proposition.Origine)
                {
                    entrepot.Enregistrer(element with { Proposition = proposition });
                    modifies++;
                }
            }
        });

        return modifies;
    }

    /// <summary>Noms, autres que celui du projet, qui le désignent dans un objet : son client (s'il n'a qu'un projet) et ses modules.</summary>
    private static List<string> NomsAlternatifs(Projet projet, IReadOnlyList<Projet> projets, IReadOnlyDictionary<Guid, Client> clients)
    {
        var noms = new List<string>(projet.Modules);
        if (clients.TryGetValue(projet.ClientId, out var client) && projets.Count(p => p.ClientId == projet.ClientId) == 1)
        {
            noms.Add(client.Nom);
        }

        return noms;
    }
}
