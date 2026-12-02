using Cockpit.Application.Evenements;
using Cockpit.Application.Ports;
using Cockpit.Domain.Commun;
using Cockpit.Domain.Import;
using Cockpit.Domain.Livraisons;
using Cockpit.Domain.Projets;

namespace Cockpit.Application.Import;

/// <summary>Choix de l'utilisateur à la validation : actions gardées et case « J'attends une réponse ».</summary>
/// <param name="ActionsRetenues">Index des actions suggérées à appliquer ; toutes si <c>null</c>.</param>
/// <param name="Attente">Case « J'attends une réponse » ; la proposition de l'application si <c>null</c>.</param>
public sealed record ChoixValidation(IReadOnlySet<int>? ActionsRetenues = null, bool? Attente = null);

/// <summary>Rangement automatique : combien de mails, dans quels projets.</summary>
public sealed record ResultatRangement(int Ranges, IReadOnlyList<(string Projet, int Nombre)> ParProjet, string Message, int Appris = 0);

/// <summary>Résultat affiché à l'utilisateur après un traitement, avec un message prêt à afficher.</summary>
public sealed record ResultatTraitement(Guid ElementId, string Message, string? RegleCreee = null);

/// <summary>
/// Boîte d'entrée (CDC §3, §10) : valider d'un geste (Entrée), corriger le projet (ce qui crée une règle visible),
/// ignorer, annuler le dernier classement (Retour arrière), annuler un import en bloc pendant 30 jours.
/// </summary>
public sealed class ServiceBoiteEntree(IEntrepot entrepot, IHorloge horloge, BusEvenements bus, Func<Guid?, int>? reclasser = null)
{
    /// <summary>Durée pendant laquelle un import reste annulable en bloc (CDC §3).</summary>
    public static readonly TimeSpan DureeAnnulationImport = TimeSpan.FromDays(30);

    private readonly Stack<Guid> _historique = new();

    /// <summary>Éléments à valider, du plus récent au plus ancien.</summary>
    public IReadOnlyList<ElementBoite> AValider() => AValider(entrepot.Lister<ElementBoite>());

    public static IReadOnlyList<ElementBoite> AValider(IEnumerable<ElementBoite> tous) =>
        tous.Where(e => e.Etat == EtatElement.AValider)
            .OrderByDescending(e => e.Contenu.Date ?? DateTimeOffset.MinValue)
            .ToList();

    public ResultatTraitement Valider(Guid elementId, Guid projetId, ChoixValidation? choix = null)
    {
        var resultat = ValiderSansAnnoncer(elementId, projetId, choix ?? new ChoixValidation(), automatique: false);
        _historique.Push(elementId);
        bus.Publier(new ElementTraite(elementId));
        bus.Publier(new DonneesProjetModifiees(projetId));
        return resultat;
    }

    /// <summary>
    /// Range d'un coup les mails dont le projet est nommé entre crochets dans l'objet (décision A52). Seul le classement est
    /// fait : ni tâche ni attente n'est créée, pour qu'une archive de plusieurs années ne remplisse pas les listes du jour.
    /// Annulable en bloc avec <see cref="AnnulerRangementAutomatique"/>.
    /// </summary>
    public ResultatRangement RangerLesSurs(Guid? importId = null, NiveauRangement? niveau = null)
    {
        var parProjet = new Dictionary<Guid, int>();
        var retenu = niveau ?? NiveauDuProfil();
        var apprentissage = new Apprentissage(entrepot);
        var taches = 0;
        entrepot.EnTransaction(() =>
        {
            foreach (var element in AValider().Where(e => (importId is null || e.ImportId == importId) && EstSur(e, retenu)).ToList())
            {
                var projetId = element.Proposition.ProjetId!.Value;
                // Mails actifs : leurs actions sont appliquées (tâche à traiter, attente à fermer) ; archives : classement seul.
                var choix = element.Archive ? new ChoixValidation(new HashSet<int>(), false) : new ChoixValidation();
                var resultat = ValiderSansAnnoncer(element.Id, projetId, choix, automatique: true, apprentissage);
                taches += element.Archive ? 0 : element.Actions.Count(a => a.Type == TypeAction.CreerTache);
                parProjet[projetId] = parProjet.GetValueOrDefault(projetId) + 1;
            }
        });

        var total = parProjet.Values.Sum();
        if (total > 0)
        {
            bus.Publier(new DonneesProjetModifiees(null));
            bus.Publier(new ElementTraite(Guid.Empty));
        }

        var noms = entrepot.Lister<Projet>().ToDictionary(p => p.Id, p => p.Nom);
        var detail = parProjet.OrderByDescending(x => x.Value)
            .Select(x => (Projet: noms.GetValueOrDefault(x.Key, "projet inconnu"), Nombre: x.Value)).ToList();
        var message = total == 0
            ? "Aucun mail à ranger automatiquement : le projet doit être reconnu par l'objet (entre crochets), un ticket Jira, le fil ou le domaine du client."
            : $"{total} {Formats.Accorder(total, "mail rangé", "mails rangés")} dans {detail.Count} {Formats.Accorder(detail.Count, "projet", "projets")} " +
              $"({string.Join(", ", detail.Take(6).Select(d => $"{d.Projet} {d.Nombre}"))}{(detail.Count > 6 ? ", …" : "")}). " +
              (taches > 0 ? $"{taches} {Formats.Accorder(taches, "tâche créée", "tâches créées")} pour les mails du mois ; les archives sont rangées sans action. " : "Les archives sont rangées sans action. ") +
              (apprentissage.Appris > 0 ? $"{apprentissage.Appris} {Formats.Accorder(apprentissage.Appris, "domaine ou préfixe de ticket appris", "domaines ou préfixes de tickets appris")}." : "");
        return new ResultatRangement(total, detail, message.Trim(), apprentissage.Appris);
    }

    /// <summary>
    /// Ce que Cockpit apprend des mails sûrs qu'il range (décision A57) : le domaine de messagerie du client, et le préfixe de ticket Jira
    /// de son projet. Les messageries publiques et votre propre domaine ne sont jamais appris. Annulé avec le rangement.
    /// </summary>
    private sealed class Apprentissage
    {
        private readonly Dictionary<Guid, Client> _clients;
        private readonly HashSet<string> _internes;
        private readonly HashSet<string> _prefixes;

        public Apprentissage(IEntrepot entrepot)
        {
            _clients = entrepot.Lister<Client>().ToDictionary(c => c.Id);
            _internes = (entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil()).Adresses.Select(a => new Adresse("", a).Domaine).ToHashSet();
            _prefixes = entrepot.Lister<RegleClassement>().Where(r => r.Type == TypeCondition.PrefixeTicket).Select(r => r.Valeur.ToUpperInvariant()).ToHashSet();
        }

        public int Appris { get; private set; }

        public Client? Client(Guid id) => _clients.GetValueOrDefault(id);

        public bool DomaineConnu(string domaine) => _clients.Values.Any(c => c.Domaines.Contains(domaine, StringComparer.OrdinalIgnoreCase));

        public bool Apprenable(string domaine) => _internes.Count > 0 && DomainesClients.EstApprenable(domaine, _internes);

        public bool PrefixeConnu(string prefixe) => _prefixes.Contains(prefixe.ToUpperInvariant());

        public void Retenir(Client client)
        {
            _clients[client.Id] = client;
            Appris++;
        }

        public void RetenirPrefixe(string prefixe)
        {
            _prefixes.Add(prefixe.ToUpperInvariant());
            Appris++;
        }
    }

    private void Apprendre(ElementBoite element, Projet projet, List<Effet> effets, Apprentissage a)
    {
        if (element.Proposition.Origine is not (OrigineProposition.Crochets or OrigineProposition.TicketJira or OrigineProposition.Dossier) || element.Contenu.Source != TypeSource.Mail)
        {
            return;
        }

        var correspondant = element.Sens == Sens.Envoye ? element.Contenu.A.FirstOrDefault() : element.Contenu.De;
        if (!NaturesMail.EstNotificationJira(element.Contenu) && correspondant?.Domaine is { Length: > 0 } domaine && a.Apprenable(domaine) && !a.DomaineConnu(domaine) && a.Client(projet.ClientId) is { } client)
        {
            Modifier(client, client with { Domaines = [.. client.Domaines, domaine] }, effets);
            a.Retenir(client with { Domaines = [.. client.Domaines, domaine] });
        }

        var prefixes = NaturesMail.Prefixes(element.Tickets);
        if (prefixes.Count == 1 && !a.PrefixeConnu(prefixes[0]))
        {
            Creer(new RegleClassement(Guid.NewGuid(), TypeCondition.PrefixeTicket, prefixes[0].ToUpperInvariant(), projet.Id), effets);
            a.RetenirPrefixe(prefixes[0]);
        }
    }

    /// <summary>
    /// Le bouton « Ranger les mails » : les sûrs d'abord (ils apprennent les domaines et préfixes de tickets), puis, après reclassement
    /// des autres, les probables si le réglage le permet.
    /// </summary>
    public ResultatRangement RangerTout()
    {
        var premiere = RangerLesSurs(null, NiveauRangement.Surs);
        if (NiveauDuProfil() != NiveauRangement.Probables)
        {
            return premiere;
        }

        if (premiere.Appris > 0)
        {
            reclasser?.Invoke(null);
        }

        var seconde = RangerLesSurs(null, NiveauRangement.Probables);
        if (seconde.Ranges == 0)
        {
            return premiere;
        }

        if (premiere.Ranges == 0)
        {
            return seconde;
        }

        var detail = premiere.ParProjet.Concat(seconde.ParProjet).GroupBy(d => d.Projet).Select(g => (Projet: g.Key, Nombre: g.Sum(x => x.Nombre))).OrderByDescending(d => d.Nombre).ToList();
        var total = premiere.Ranges + seconde.Ranges;
        return new ResultatRangement(total, detail,
            $"{total} mails rangés ({premiere.Ranges} sûrs, {seconde.Ranges} probables) dans {detail.Count} {Formats.Accorder(detail.Count, "projet", "projets")}. {premiere.Message.Split(". ", 2).ElementAtOrDefault(1) ?? ""}".Trim(),
            premiere.Appris);
    }

    /// <summary>Nombre de mails à valider que <see cref="RangerLesSurs"/> rangerait.</summary>
    public int NombreDeSurs() => NombreDeSurs(AValider());

    /// <summary>Variante qui réutilise une liste déjà chargée (la lecture de milliers de mails coûte cher).</summary>
    public int NombreDeSurs(IEnumerable<ElementBoite> aValider)
    {
        var niveau = NiveauDuProfil();
        return aValider.Count(e => EstSur(e, niveau));
    }

    /// <summary>
    /// Rangement automatique d'un import selon le réglage du profil (décision A54) : mails sûrs et probables rangés,
    /// réponses automatiques ignorées. Appelé après chaque import ; sans effet si le réglage est « aucun ».
    /// </summary>
    public (int Ranges, int Ignores) AppliquerAuto(Guid importId)
    {
        var profil = entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil();
        var ignores = 0;
        if (profil.IgnorerReponsesAutomatiques)
        {
            entrepot.EnTransaction(() =>
            {
                foreach (var e in AValider().Where(e => e.ImportId == importId && e.Contenu is { Source: TypeSource.Mail, ReponseAutomatique: true }).ToList())
                {
                    entrepot.Enregistrer(e with { Etat = EtatElement.Ignore, TraiteLe = horloge.Maintenant, Effets = [] });
                    ignores++;
                }
            });
        }

        var ranges = 0;
        if (profil.RangementAuto != NiveauRangement.Aucun)
        {
            // Première passe : les mails sûrs, qui apprennent les domaines et préfixes de tickets des clients.
            var premiere = RangerLesSurs(importId, NiveauRangement.Surs);
            ranges = premiere.Ranges;
            if (profil.RangementAuto == NiveauRangement.Probables)
            {
                // Seconde passe : on refait la proposition des autres mails avec ce qui vient d'être appris, puis on range les probables.
                if (premiere.Appris > 0)
                {
                    reclasser?.Invoke(importId);
                }

                ranges += RangerLesSurs(importId, NiveauRangement.Probables).Ranges;
            }
        }
        if (ignores > 0)
        {
            bus.Publier(new ElementTraite(Guid.Empty));
        }

        return (ranges, ignores);
    }

    /// <summary>Corrections de l'utilisateur sur les classements qu'il a validés lui-même (CDC §12 : suivi du taux de corrections).</summary>
    public (int Valides, int Corriges) TauxDeCorrections() => TauxDeCorrections(entrepot.Lister<ElementBoite>());

    public static (int Valides, int Corriges) TauxDeCorrections(IEnumerable<ElementBoite> tous)
    {
        var valides = tous.Where(e => e.Etat == EtatElement.Valide && !e.RangeAutomatiquement && e.Proposition.ProjetId is not null).ToList();
        return (valides.Count, valides.Count(e => e.ProjetRetenu != e.Proposition.ProjetId));
    }

    private NiveauRangement NiveauDuProfil()
    {
        var niveau = (entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil()).RangementAuto;
        return niveau == NiveauRangement.Aucun ? NiveauRangement.Surs : niveau;   // le bouton « Ranger » reste utilisable
    }

    /// <summary>Remet dans la boîte d'entrée tout ce qui a été rangé automatiquement (d'un import, ou de tous).</summary>
    public ResultatTraitement AnnulerRangementAutomatique(Guid? importId = null)
    {
        var remis = 0;
        entrepot.EnTransaction(() =>
        {
            foreach (var element in entrepot.Lister<ElementBoite>()
                         .Where(e => e.Etat == EtatElement.Valide && e.RangeAutomatiquement && (importId is null || e.ImportId == importId)).ToList())
            {
                Defaire(element);
                remis++;
            }
        });

        if (remis > 0)
        {
            bus.Publier(new ClassementAnnule(Guid.Empty));
            bus.Publier(new DonneesProjetModifiees(null));
        }

        return new ResultatTraitement(Guid.Empty, remis == 0
            ? "Aucun rangement automatique à annuler."
            : $"{remis} {Formats.Accorder(remis, "mail remis", "mails remis")} dans la boîte d'entrée.");
    }

    private static bool EstSur(ElementBoite e, NiveauRangement niveau) => Classement.EstSure(e.Proposition, e.Contenu, niveau);

    private ResultatTraitement ValiderSansAnnoncer(Guid elementId, Guid projetId, ChoixValidation choix, bool automatique, Apprentissage? apprentissage = null)
    {
        ResultatTraitement? resultat = null;

        entrepot.EnTransaction(() =>
        {
            var element = ElementATraiter(elementId);
            var projet = entrepot.Lire<Projet>(projetId)
                ?? throw new InvalidOperationException("Ce projet n'existe plus. Choisir un autre projet dans la liste.");
            var effets = new List<Effet>();
            var aujourdhui = horloge.Aujourdhui;
            var contenu = element.Contenu;

            var echange = new Echange
            {
                ProjetId = projetId,
                Type = contenu.Source switch
                {
                    TypeSource.Calendrier => TypeEchange.Reunion,
                    TypeSource.Capture => TypeEchange.Capture,
                    TypeSource.Tableur => TypeEchange.Tableur,
                    TypeSource.TexteColle => TypeEchange.TexteColle,
                    _ => TypeEchange.Mail,
                },
                Sens = element.Sens,
                Date = contenu.Date ?? horloge.Maintenant,
                Expediteur = contenu.De,
                Destinataires = [.. contenu.A, .. contenu.Cc],
                Objet = contenu.Objet,
                Texte = contenu.Corps,
                Empreinte = element.Empreinte,
                FilId = element.FilId,
                MessageId = contenu.MessageId,
                ImportId = element.ImportId,
                EmpreinteOriginal = element.EmpreinteOriginal,
                NomFichier = contenu.NomFichier,
                PiecesJointes = contenu.PiecesJointes,
                Tickets = element.Tickets,
                Nature = element.Nature is { } nature ? NaturesMail.Libelle(nature) : null,
            };
            Creer(echange, effets);
            entrepot.IndexerTexte("echange", echange.Id,
                $"{contenu.Objet}\n{contenu.De}\n{contenu.Corps}\n{string.Join(' ', contenu.PiecesJointes.Select(p => p.Nom))}", nouveau: true);

            var appliquees = 0;
            for (var i = 0; i < element.Actions.Count; i++)
            {
                if (choix.ActionsRetenues is { } retenues && !retenues.Contains(i))
                {
                    continue;
                }

                appliquees += Appliquer(element.Actions[i], element, projetId, echange, aujourdhui, effets);
            }

            var avecAttente = element.Sens == Sens.Envoye && (choix.Attente ?? element.AttenteProposee);
            if (avecAttente)
            {
                var ouverture = element.Actions.FirstOrDefault(a => a.Type == TypeAction.OuvrirAttente);
                Creer(new Attente
                {
                    ProjetId = projetId,
                    EchangeId = echange.Id,
                    Attendu = ouverture?.Titre ?? Objet.Nettoyer(contenu.Objet),
                    EnvoyeLe = horloge.JourLocal(contenu.Date ?? horloge.Maintenant),
                    Contact = contenu.A.FirstOrDefault(),
                    Butoir = ouverture?.Echeance,
                }, effets);
                appliquees++;
            }

            var regle = ApprendreRegle(element, projet, effets);
            if (apprentissage is not null)
            {
                Apprendre(element, projet, effets, apprentissage);
            }

            entrepot.Enregistrer(element with
            {
                Etat = EtatElement.Valide,
                ProjetRetenu = projetId,
                TraiteLe = horloge.Maintenant,
                Effets = effets,
                RangeAutomatiquement = automatique,
            });

            var message = $"Classé dans {projet.Nom} · {appliquees} {Formats.Accorder(appliquees, "action ajoutée", "actions ajoutées")}.";
            resultat = new ResultatTraitement(elementId, message, regle);
        });

        return resultat!;
    }

    public ResultatTraitement Ignorer(Guid elementId)
    {
        entrepot.EnTransaction(() =>
        {
            var element = ElementATraiter(elementId);
            entrepot.Enregistrer(element with { Etat = EtatElement.Ignore, TraiteLe = horloge.Maintenant, Effets = [] });
        });

        _historique.Push(elementId);
        bus.Publier(new ElementTraite(elementId));
        return new ResultatTraitement(elementId, "Élément ignoré. Il reste dans l'historique d'import pendant 30 jours.");
    }

    /// <summary>Annule le dernier classement ou le dernier « Ignorer » (Retour arrière, Ctrl+Z).</summary>
    public ResultatTraitement? AnnulerDernier()
    {
        while (_historique.Count > 0)
        {
            var id = _historique.Pop();
            var element = entrepot.Lire<ElementBoite>(id);
            if (element is null || element.Etat == EtatElement.AValider)
            {
                continue;
            }

            entrepot.EnTransaction(() => Defaire(element));
            bus.Publier(new ClassementAnnule(id));
            bus.Publier(new DonneesProjetModifiees(element.ProjetRetenu));
            return new ResultatTraitement(id, "Classement annulé : l'élément est de retour dans la boîte d'entrée.");
        }

        return null;
    }

    /// <summary>Annule un import en bloc : tout ce qu'il a créé est retiré, il pourra être réimporté (CDC §3).</summary>
    public ResultatTraitement AnnulerImport(Guid importId)
    {
        var retires = 0;
        entrepot.EnTransaction(() =>
        {
            var import = entrepot.Lire<Domain.Import.Import>(importId)
                ?? throw new InvalidOperationException("Cet import est introuvable. Actualiser le journal des imports.");
            if (import.Etat == EtatImport.Annule)
            {
                throw new InvalidOperationException("Cet import a déjà été annulé.");
            }

            if (horloge.Maintenant - import.Date > DureeAnnulationImport)
            {
                throw new InvalidOperationException(
                    $"L'import du {horloge.EnHeureLocale(import.Date):dd/MM/yyyy} date de plus de 30 jours : il ne peut plus être annulé en bloc. " +
                    "Supprimer les éléments concernés un par un depuis leur projet.");
            }

            foreach (var element in entrepot.Lister<ElementBoite>().Where(e => e.ImportId == importId))
            {
                if (element.Etat == EtatElement.Valide)
                {
                    Defaire(element);
                }

                entrepot.RetirerEmpreinte(element.Empreinte);
                entrepot.Supprimer<ElementBoite>(element.Id);
                retires++;
            }

            entrepot.Enregistrer(import with { Etat = EtatImport.Annule });
        });

        bus.Publier(new ImportAnnule(importId));
        bus.Publier(new DonneesProjetModifiees(null));
        return new ResultatTraitement(importId,
            $"Import annulé : {retires} {Formats.Accorder(retires, "élément retiré", "éléments retirés")}. Les fichiers pourront être réimportés.");
    }

    private ElementBoite ElementATraiter(Guid elementId)
    {
        var element = entrepot.Lire<ElementBoite>(elementId)
            ?? throw new InvalidOperationException("Cet élément n'est plus dans la boîte d'entrée. Actualiser la boîte d'entrée.");
        return element.Etat == EtatElement.AValider
            ? element
            : throw new InvalidOperationException("Cet élément a déjà été traité. Actualiser la boîte d'entrée.");
    }

    private int Appliquer(ActionSuggeree action, ElementBoite element, Guid projetId, Echange echange, DateOnly aujourdhui, List<Effet> effets)
    {
        switch (action.Type)
        {
            case TypeAction.CreerTache:
                Creer(new Tache { ProjetId = projetId, Titre = action.Titre ?? action.Libelle, Echeance = action.Echeance, EchangeSourceId = echange.Id }, effets);
                return 1;

            case TypeAction.AjouterJalon when element.Contenu.Tableau is { } t:
                var jalons = InterpretationTableau.Interpreter(t, aujourdhui).Jalons;
                foreach (var j in jalons)
                {
                    Creer(new Jalon { ProjetId = projetId, Libelle = j.Libelle, Date = j.Date }, effets);
                }

                return jalons.Count;

            case TypeAction.AjouterJalon when action.Echeance is { } date:
                Creer(new Jalon { ProjetId = projetId, Libelle = action.Titre ?? element.Contenu.Objet, Date = date }, effets);
                return 1;

            case TypeAction.MettreAJourBudget when element.Contenu.Tableau is { } tableau:
                var lignes = InterpretationTableau.Interpreter(tableau, aujourdhui).LignesBudgetaires;
                var existantes = entrepot.ListerParProjet<LigneBudgetaire>(projetId);
                foreach (var lue in lignes)
                {
                    var existante = existantes.FirstOrDefault(l => Texte.Normaliser(l.Libelle) == Texte.Normaliser(lue.Libelle));
                    if (existante is null)
                    {
                        Creer(new LigneBudgetaire
                        {
                            ProjetId = projetId,
                            Libelle = lue.Libelle,
                            Prevu = lue.Prevu ?? 0,
                            Consomme = lue.Consomme ?? 0,
                            ResteAFaire = lue.ResteAFaire ?? 0,
                            MajLe = aujourdhui,
                        }, effets);
                    }
                    else
                    {
                        Modifier(existante, existante with
                        {
                            Prevu = lue.Prevu ?? existante.Prevu,
                            Consomme = lue.Consomme ?? existante.Consomme,
                            ResteAFaire = lue.ResteAFaire ?? existante.ResteAFaire,
                            MajLe = aujourdhui,
                        }, effets);
                    }
                }

                return lignes.Count;

            case TypeAction.ImporterTickets when element.Contenu.Tableau is { } export:
                return AppliquerTickets(InterpretationTableau.Interpreter(export, aujourdhui).Tickets, projetId, echange, aujourdhui, effets);

            case TypeAction.EnregistrerDevis when action.Donnees is { } dd:
                return EnregistrerDevisLu(dd, action.Titre ?? "Devis", projetId, element.EmpreinteOriginal, effets);

            case TypeAction.AssocierPv when action.CibleId is { } jalonId && action.Donnees is { } dp && entrepot.Lire<Jalon>(jalonId) is { } jalon:
                return AssocierPvLu(dp, jalon, element.EmpreinteOriginal, aujourdhui, effets);

            case TypeAction.CloreAttente when action.CibleId is { } attenteId && entrepot.Lire<Attente>(attenteId) is { Close: false } attente:
                Modifier(attente, attente with { Close = true }, effets);
                return 1;

            default:
                // Archiver, ouvrir une attente (gérée par la case) : rien d'autre à créer.
                return 0;
        }
    }

    /// <summary>
    /// Tickets d'un outil de support (décision A29) : un ticket ouvert inconnu crée une tâche, un ticket connu
    /// (même référence dans le projet) met sa tâche à jour, un ticket fermé inconnu est ignoré.
    /// </summary>
    private int AppliquerTickets(IReadOnlyList<TicketLu> tickets, Guid projetId, Echange echange, DateOnly aujourdhui, List<Effet> effets)
    {
        var projets = entrepot.Lister<Projet>().Where(p => p.Statut == StatutProjet.Actif).ToList();
        var clients = entrepot.Lister<Client>().ToDictionary(c => c.Id);
        var choisi = projets.FirstOrDefault(p => p.Id == projetId) ?? entrepot.Lire<Projet>(projetId);
        var touchees = 0;
        // Un export peut mêler plusieurs projets Jira : chaque groupe va dans son projet Cockpit, le reste est ignoré (décision A39).
        foreach (var groupe in RoutageTickets.Router(tickets, projets, clients, choisi))
        {
            if (groupe.Projet is { } projet)
            {
                touchees += AppliquerAuProjet(groupe.Tickets, projet, projet.Id == projetId ? echange.Id : null, aujourdhui, effets);
            }
        }

        return touchees;
    }

    private int AppliquerAuProjet(IReadOnlyList<TicketLu> tickets, Projet projet, Guid? echangeId, DateOnly aujourdhui, List<Effet> effets)
    {
        var projetId = projet.Id;
        var parReference = entrepot.ListerParProjet<Tache>(projetId)
            .Where(t => t.ReferenceExterne is not null)
            .GroupBy(t => t.ReferenceExterne!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var attentesOuvertes = entrepot.ListerParProjet<Attente>(projetId)
            .Where(a => a.ReferenceExterne is not null && !a.Close)
            .GroupBy(a => a.ReferenceExterne!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var touchees = 0;
        foreach (var ticket in tickets)
        {
            var module = RoutageTickets.DeduireModule(ticket, projet.Modules);
            parReference.TryGetValue(ticket.Reference, out var existante);
            attentesOuvertes.TryGetValue(ticket.Reference, out var attente);

            // Livré : plus rien à faire, le client doit valider. La tâche est faite et une attente s'ouvre (décision A40).
            var faite = ticket.Termine || ticket.EnAttenteClient;
            if (existante is not null)
            {
                var miseAJour = existante with
                {
                    Titre = ticket.Titre,
                    Echeance = ticket.Echeance ?? existante.Echeance,
                    Priorite = ticket.Priorite,
                    StatutExterne = ticket.Statut,
                    Faite = faite,
                    FaiteLe = faite ? existante.FaiteLe ?? aujourdhui : null,
                    Module = module ?? existante.Module,
                    Etiquettes = ticket.Etiquettes ?? existante.Etiquettes,
                };
                if (miseAJour != existante)
                {
                    Modifier(existante, miseAJour, effets);
                    touchees++;
                }
            }
            else if (!faite)
            {
                Creer(new Tache
                {
                    ProjetId = projetId,
                    Titre = ticket.Titre,
                    Echeance = ticket.Echeance,
                    Priorite = ticket.Priorite,
                    ReferenceExterne = ticket.Reference,
                    StatutExterne = ticket.Statut,
                    Module = module,
                    Etiquettes = ticket.Etiquettes ?? [],
                    EchangeSourceId = echangeId,
                }, effets);
                touchees++;
            }

            if (ticket.EnAttenteClient && attente is null)
            {
                Creer(new Attente
                {
                    ProjetId = projetId,
                    EchangeId = echangeId,
                    Attendu = $"Validation de « {ticket.Titre} » ({ticket.Reference}), {InterpretationTableau.NomDuStatut(ticket.Statut ?? "livré").ToLowerInvariant()}",
                    EnvoyeLe = ticket.MisAJourLe ?? aujourdhui,
                    ReferenceExterne = ticket.Reference,
                }, effets);
                touchees++;
            }
            else if (!ticket.EnAttenteClient && attente is not null)
            {
                // Validé (terminé) ou renvoyé en développement : le client n'a plus rien à valider.
                Modifier(attente, attente with { Close = true }, effets);
                touchees++;
            }
        }

        return touchees;
    }

    private static decimal? Decimal(IReadOnlyDictionary<string, string> d, string cle) =>
        d.TryGetValue(cle, out var v) && decimal.TryParse(v, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>Devis lu dans un document : créé, ou mis à jour si son numéro existe déjà dans le projet (jamais de doublon).</summary>
    private int EnregistrerDevisLu(IReadOnlyDictionary<string, string> d, string titre, Guid projetId, string fichier, List<Effet> effets)
    {
        var numero = d.GetValueOrDefault("numero") is { Length: > 0 } n ? n : null;
        var existant = numero is null ? null : entrepot.ListerParProjet<Avenant>(projetId).FirstOrDefault(a => string.Equals(a.Numero, numero, StringComparison.OrdinalIgnoreCase));
        var date = DateOnly.TryParse(d.GetValueOrDefault("date"), out var dt) ? dt : (DateOnly?)null;
        var jours = Decimal(d, "jours");
        var signe = d.GetValueOrDefault("signe") == "1";
        if (existant is not null)
        {
            Modifier(existant, existant with { Jours = jours is > 0 ? jours.Value : existant.Jours, MontantEuros = Decimal(d, "montant") ?? existant.MontantEuros, DateDevis = date ?? existant.DateDevis, Signe = existant.Signe || signe, Fichier = fichier }, effets);
        }
        else
        {
            Creer(new Avenant { ProjetId = projetId, Nature = NatureAvenant.Devis, Libelle = titre, Jours = jours ?? 0, Numero = numero, DateDevis = date, MontantEuros = Decimal(d, "montant"), Signe = signe, Fichier = fichier }, effets);
        }

        return 1;
    }

    /// <summary>PV lu dans un document : rattaché à sa livraison, marqué envoyé ou signé, devis cité relié ; l'attente de signature suit l'étape.</summary>
    private int AssocierPvLu(IReadOnlyDictionary<string, string> d, Jalon jalon, string fichier, DateOnly aujourdhui, List<Effet> effets)
    {
        var date = DateOnly.TryParse(d.GetValueOrDefault("date"), out var dt) ? dt : aujourdhui;
        var signe = d.GetValueOrDefault("etape") == "signe";
        var devisNumero = d.GetValueOrDefault("devis");
        var devis = string.IsNullOrEmpty(devisNumero) ? null
            : entrepot.ListerParProjet<Avenant>(jalon.ProjetId).FirstOrDefault(a => string.Equals(a.Numero, devisNumero, StringComparison.OrdinalIgnoreCase));
        var numero = d.GetValueOrDefault("numero");
        var apres = jalon with
        {
            PvFichier = fichier,
            PvNumero = string.IsNullOrEmpty(numero) ? jalon.PvNumero : numero,
            PvEnvoyeLe = jalon.PvEnvoyeLe ?? date,
            PvSigneLe = signe ? date : jalon.PvSigneLe,
            DevisId = jalon.DevisId ?? devis?.Id,
        };
        Modifier(jalon, apres, effets);
        foreach (var a in entrepot.ListerParProjet<Attente>(jalon.ProjetId).Where(a => a.JalonId == jalon.Id && !a.Close))
        {
            Modifier(a, a with { Close = true }, effets);
        }

        if (!signe)
        {
            var pv = Livrables.LibellePv(Livrables.TypeDePv(jalon));
            Creer(new Attente { ProjetId = jalon.ProjetId, JalonId = jalon.Id, Attendu = $"Signature du {pv} de « {jalon.Libelle} »", EnvoyeLe = apres.PvEnvoyeLe!.Value }, effets);
        }

        return 1;
    }

    private string? ApprendreRegle(ElementBoite element, Projet projet, List<Effet> effets)
    {
        if (element.Proposition.ProjetId == projet.Id)
        {
            return null;
        }

        var correspondant = element.Sens == Sens.Envoye ? element.Contenu.A.FirstOrDefault() : element.Contenu.De;
        var adresse = correspondant?.EmailNormalise;
        if (string.IsNullOrWhiteSpace(adresse) || !adresse.Contains('@', StringComparison.Ordinal))
        {
            return null;
        }

        var existante = entrepot.Lister<RegleClassement>().FirstOrDefault(r => r.Type == TypeCondition.Expediteur && r.Valeur == adresse);
        if (existante is null)
        {
            Creer(new RegleClassement(Guid.NewGuid(), TypeCondition.Expediteur, adresse, projet.Id), effets);
        }
        else if (existante.ProjetId != projet.Id)
        {
            Modifier(existante, existante with { ProjetId = projet.Id }, effets);
        }
        else
        {
            return null;
        }

        return $"Règle créée : {adresse} sera proposé pour « {projet.Nom} ». Vous pourrez la modifier.";
    }

    private void Creer<T>(T entite, List<Effet> effets) where T : class, IEntite
    {
        entrepot.Enregistrer(entite);
        effets.Add(new Effet(typeof(T).Name, entite.Id, null));
    }

    private void Modifier<T>(T avant, T apres, List<Effet> effets) where T : class, IEntite
    {
        effets.Add(new Effet(typeof(T).Name, avant.Id, entrepot.Serialiser(avant)));
        entrepot.Enregistrer(apres);
    }

    /// <summary>Défait les effets d'une validation, du dernier au premier, et remet l'élément à valider.</summary>
    private void Defaire(ElementBoite element)
    {
        foreach (var effet in element.Effets.Reverse())
        {
            switch (effet.TypeEntite)
            {
                case nameof(Echange): Revenir<Echange>(effet); break;
                case nameof(Tache): Revenir<Tache>(effet); break;
                case nameof(Jalon): Revenir<Jalon>(effet); break;
                case nameof(LigneBudgetaire): Revenir<LigneBudgetaire>(effet); break;
                case nameof(Avenant): Revenir<Avenant>(effet); break;
                case nameof(Attente): Revenir<Attente>(effet); break;
                case nameof(RegleClassement): Revenir<RegleClassement>(effet); break;
                case nameof(Client): Revenir<Client>(effet); break;
                default: throw new InvalidOperationException($"Effet inconnu : {effet.TypeEntite}.");
            }
        }

        entrepot.Enregistrer(element with { Etat = EtatElement.AValider, ProjetRetenu = null, TraiteLe = null, Effets = [], RangeAutomatiquement = false });
    }

    private void Revenir<T>(Effet effet) where T : class, IEntite
    {
        if (effet.AvantJson is null)
        {
            if (entrepot.Lire<T>(effet.Id) is not null)
            {
                entrepot.Supprimer<T>(effet.Id);
            }
        }
        else
        {
            entrepot.Enregistrer(entrepot.Deserialiser<T>(effet.AvantJson));
        }
    }
}
