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
            var contexte = new ContexteClassement
            {
                AdressesUtilisateur = profil.Adresses,
                Projets = projets.Select(p => new ProjetClassable(p.Id, p.Nom,
                    clients.TryGetValue(p.ClientId, out var c) ? c.Domaines : [], p.MotsCles) { Alias = NomsAlternatifs(p, projets, clients) }).ToList(),
                Regles = entrepot.Lister<RegleClassement>(),
            };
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

                var element = new ElementBoite
                {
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
