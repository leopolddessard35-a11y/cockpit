using System.Globalization;
using System.Text.RegularExpressions;
using Cockpit.Application.Evenements;
using Cockpit.Application.Ports;
using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Commun;
using Cockpit.Domain.Import;
using Cockpit.Domain.Livraisons;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Sante;

namespace Cockpit.Application.Saisie;

/// <summary>
/// Saisie des projets, clients, jalons, lots, avenants, tâches, réglages et congés. Chaque enregistrement passe
/// par le journal d'opérations ; chaque suppression est logique et récupérable 30 jours (CDC §9).
/// </summary>
public sealed partial class ServiceSaisie(IEntrepot entrepot, IHorloge horloge, BusEvenements bus)
{
    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex Email();

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$")]
    private static partial Regex Domaine();

    // ---------- Projets et clients ----------

    public ResultatSaisie EnregistrerProjet(SaisieProjet s)
    {
        var nom = Requis(s.Nom, "nom", "Le nom du projet est vide. Saisir un nom, par exemple « Portail Fournisseurs ».");
        if (entrepot.Lire<Client>(s.ClientId) is null)
        {
            throw new SaisieInvalideException("Choisir le client du projet, ou créer le client d'abord dans Réglages, Clients.", "clientId");
        }

        if (entrepot.Lister<Projet>().Any(p => p.Id != s.Id && string.Equals(p.Nom.Trim(), nom, StringComparison.CurrentCultureIgnoreCase)))
        {
            throw new SaisieInvalideException($"Un projet s'appelle déjà « {nom} ». Choisir un autre nom.", "nom");
        }

        if (!Methodes.Toutes.Any(m => m.Nom == s.Methode))
        {
            throw new SaisieInvalideException("Choisir une méthode dans la liste.", "methode");
        }

        if (Methodes.Toutes.First(m => m.Nom == s.Methode).Phase > 1 && entrepot.Lire<Projet>(s.Id ?? Guid.Empty)?.Methode != s.Methode)
        {
            throw new SaisieInvalideException($"La méthode « {s.Methode} » arrive en phase 2. Choisir « Libre » pour l'instant.", "methode");
        }

        if (!Enum.TryParse<StatutProjet>(s.Statut, ignoreCase: true, out var statut))
        {
            throw new SaisieInvalideException("Choisir un statut dans la liste.", "statut");
        }

        Positif(s.BudgetInitial, "budgetInitial", "Le budget initial");
        if (s.SeuilAlerte is < 1 or > 200)
        {
            throw new SaisieInvalideException("Le seuil d'alerte budgétaire doit être compris entre 1 % et 200 %.", "seuilAlerte");
        }

        if (s.SeuilCritique <= s.SeuilAlerte || s.SeuilCritique > 300)
        {
            throw new SaisieInvalideException("Le seuil critique doit être supérieur au seuil d'alerte (par défaut 85 % et 100 %).", "seuilCritique");
        }

        if (s.JoursEcheanceProche is < 1 or > 20)
        {
            throw new SaisieInvalideException("Une échéance « proche » se compte entre 1 et 20 jours ouvrés (5 par défaut).", "joursEcheanceProche");
        }

        var lien = string.IsNullOrWhiteSpace(s.LienClaude) ? null : s.LienClaude.Trim();
        if (lien is not null && (!Uri.TryCreate(lien, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new SaisieInvalideException("Le lien vers le projet Claude doit être une adresse https://. Le copier depuis la barre d'adresse de Claude.", "lienClaude");
        }

        var mode = (s.Mode ?? "") switch
        {
            "run" => ModeProjet.Run,
            "build" => ModeProjet.Build,
            "" => ModeProjet.NonPrecise,
            _ => throw new SaisieInvalideException("Choisir le mode du projet : Run ou Build.", "mode"),
        };
        var modules = new List<string>();
        foreach (var m in (s.Modules ?? []).Select(m => m.Trim()).Where(m => m.Length > 0))
        {
            if (m.Length > 30)
            {
                throw new SaisieInvalideException($"Le nom de module « {m[..30]}… » est trop long. Utiliser un sigle ou un nom court, par exemple « AMS ».", "modules");
            }

            if (!modules.Contains(m, StringComparer.CurrentCultureIgnoreCase))
            {
                modules.Add(m);
            }
        }

        var existant = s.Id is { } id ? entrepot.Lire<Projet>(id) : null;
        if (existant is not null)
        {
            foreach (var retire in existant.Modules.Where(m => !modules.Contains(m, StringComparer.CurrentCultureIgnoreCase)))
            {
                var utilisations = entrepot.ListerParProjet<Jalon>(existant.Id).Count(j => j.Module == retire)
                    + entrepot.ListerParProjet<LigneBudgetaire>(existant.Id).Count(l => l.Module == retire)
                    + entrepot.ListerParProjet<Tache>(existant.Id).Count(t => t.Module == retire);
                if (utilisations > 0)
                {
                    throw new SaisieInvalideException(
                        $"Le module « {retire} » est utilisé par {utilisations} {Formats.Accorder(utilisations, "élément", "éléments")} (jalons, lots, tâches). Les rattacher à un autre module avant de le retirer.",
                        "modules");
                }
            }
        }

        var projet = (existant ?? new Projet { Nom = nom, ClientId = s.ClientId }) with
        {
            Nom = nom,
            Mode = mode,
            Modules = modules,
            ClientId = s.ClientId,
            Methode = s.Methode,
            Statut = statut,
            BudgetInitial = s.BudgetInitial,
            MotsCles = s.MotsCles.Select(m => m.Trim()).Where(m => m.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList(),
            LienClaude = lien,
            Seuils = new SeuilsSante(s.SeuilAlerte / 100m, s.SeuilCritique / 100m, s.JoursEcheanceProche, s.TachesEnRetard),
        };
        entrepot.Enregistrer(projet);
        Modifie(projet.Id);
        return new ResultatSaisie(existant is null ? $"Projet « {nom} » créé." : $"Projet « {nom} » enregistré.", projet.Id.ToString());
    }

    public ResultatSaisie EnregistrerClient(SaisieClient s)
    {
        var nom = Requis(s.Nom, "nom", "Le nom du client est vide. Saisir le nom de l'entreprise cliente.");
        if (entrepot.Lister<Client>().Any(c => c.Id != s.Id && string.Equals(c.Nom.Trim(), nom, StringComparison.CurrentCultureIgnoreCase)))
        {
            throw new SaisieInvalideException($"Un client s'appelle déjà « {nom} ». Choisir un autre nom, ou modifier le client existant.", "nom");
        }

        var domaines = new List<string>();
        foreach (var brut in s.Domaines.Select(d => d.Trim().ToLowerInvariant()).Where(d => d.Length > 0))
        {
            var domaine = brut.Contains('@', StringComparison.Ordinal) ? brut[(brut.LastIndexOf('@') + 1)..] : brut;
            if (!Domaine().IsMatch(domaine))
            {
                throw new SaisieInvalideException($"« {brut} » n'est pas un domaine de messagerie. Saisir la partie après @, par exemple « cordier-logistique.fr ».", "domaines");
            }

            if (!domaines.Contains(domaine))
            {
                domaines.Add(domaine);
            }
        }

        if (s.Poids is < 1 or > 5)
        {
            throw new SaisieInvalideException("Le poids du client va de 1 (faible) à 5 (stratégique).", "poids");
        }

        if (s.DelaiRelance is < 1 or > 20)
        {
            throw new SaisieInvalideException("Le délai de relance se compte entre 1 et 20 jours ouvrés (3 par défaut).", "delaiRelance");
        }

        var existant = s.Id is { } id ? entrepot.Lire<Client>(id) : null;
        var client = (existant ?? new Client { Nom = nom }) with { Nom = nom, Domaines = domaines, Poids = s.Poids, DelaiRelanceJoursOuvres = s.DelaiRelance };
        entrepot.Enregistrer(client);
        Modifie(null);
        return new ResultatSaisie(existant is null ? $"Client « {nom} » créé." : $"Client « {nom} » enregistré.", client.Id.ToString());
    }

    // ---------- Planning et budget ----------

    public ResultatSaisie EnregistrerJalon(SaisieJalon s)
    {
        var projet = ProjetExistant(s.ProjetId);
        var libelle = Requis(s.Libelle, "libelle", "Le libellé du jalon est vide. Saisir par exemple « Comité de pilotage » ou « Livraison lot 2 ».");
        var type = s.Type switch
        {
            "jalon" => TypeEcheance.Jalon,
            "livraison" => TypeEcheance.Livraison,
            _ => throw new SaisieInvalideException("Choisir « Jalon » ou « Livraison ».", "type"),
        };
        if (!s.ConfirmerJourNonOuvre && !s.Atteint && JourNonOuvre(s.Date, "date") is { } avertissement)
        {
            return avertissement;
        }

        var module = ModuleDuProjet(projet, s.Module);
        TypePv? typePv = s.TypePv switch
        {
            null or "" => null,
            "recette" => Domain.Livraisons.TypePv.Recette,
            "mep" => Domain.Livraisons.TypePv.Mep,
            _ => throw new SaisieInvalideException("Choisir « PV de recette » ou « PV de MEP ».", "typePv"),
        };
        if (s.DevisId is { } devisId && entrepot.Lire<Avenant>(devisId) is not { Nature: NatureAvenant.Devis } devis)
        {
            throw new SaisieInvalideException("Ce devis n'existe plus. Choisir un autre devis, ou aucun.", "devisId");
        }
        else if (s.DevisId is { } autre && entrepot.Lire<Avenant>(autre)!.ProjetId != projet.Id)
        {
            throw new SaisieInvalideException("Ce devis appartient à un autre projet. Choisir un devis de ce projet.", "devisId");
        }

        var existant = s.Id is { } id ? entrepot.Lire<Jalon>(id) : null;
        var jalon = (existant ?? new Jalon { ProjetId = projet.Id, Libelle = libelle, Date = s.Date }) with
        {
            Module = module,
            Libelle = libelle,
            Date = s.Date,
            Type = type,
            Atteint = s.Atteint,
            TypePv = typePv,
            DevisId = s.DevisId,
            SansPv = s.SansPv,
            Facturable = s.Facturable,
        };
        entrepot.Enregistrer(jalon);
        if (!Livrables.PvAttendu(jalon))
        {
            FermerAttentesPv(jalon.Id, jalon.ProjetId);   // plus de PV attendu : plus rien à attendre du client
        }

        Modifie(projet.Id);
        // Vocabulaire de l'utilisateur : une livraison est une MEP (mise en production).
        var nature = type == TypeEcheance.Livraison ? "MEP" : "Jalon";
        return new ResultatSaisie($"{nature} « {libelle} » enregistré{(type == TypeEcheance.Livraison ? "e" : "")} au {Jour(s.Date)}.", jalon.Id.ToString());
    }

    /// <summary>Identifiants d'étape échangés avec l'interface.</summary>
    public static string IdEtape(EtapeLot etape) => etape switch
    {
        EtapeLot.SouhaitsRegroupes => "souhaits",
        EtapeLot.EstimationInterne => "estimation",
        EtapeLot.EstimationAValider => "validation",
        EtapeLot.DevisTransmis => "devis",
        _ => "signe",
    };

    private static EtapeLot EtapeDepuisId(string id) => id switch
    {
        "souhaits" => EtapeLot.SouhaitsRegroupes,
        "estimation" => EtapeLot.EstimationInterne,
        "validation" => EtapeLot.EstimationAValider,
        "devis" => EtapeLot.DevisTransmis,
        "signe" => EtapeLot.DevisSigne,
        _ => throw new SaisieInvalideException("Choisir l'étape du lot dans la liste.", "etape"),
    };

    public ResultatSaisie EnregistrerLot(SaisieLot s)
    {
        var projet = ProjetExistant(s.ProjetId);
        var libelle = Requis(s.Libelle, "libelle", "Le libellé est vide. Saisir par exemple « Lot d'évolutions 12 » ou « Spécifications ».");
        Positif(s.Prevu, "prevu", "Le prévu");
        Positif(s.Consomme, "consomme", "Le consommé");
        Positif(s.ResteAFaire, "resteAFaire", "Le reste à faire");
        if (entrepot.ListerParProjet<LigneBudgetaire>(projet.Id).Any(l => l.Id != s.Id && Texte.Normaliser(l.Libelle) == Texte.Normaliser(libelle)))
        {
            throw new SaisieInvalideException($"Une ligne « {libelle} » existe déjà dans ce projet. La modifier, ou choisir un autre libellé.", "libelle");
        }

        var module = ModuleDuProjet(projet, s.Module);
        var existant = s.Id is { } id ? entrepot.Lire<LigneBudgetaire>(id) : null;
        var etape = s.Etape is null ? existant?.Etape ?? EtapeLot.DevisSigne : EtapeDepuisId(s.Etape);
        var ligne = (existant ?? new LigneBudgetaire { ProjetId = projet.Id, Libelle = libelle, MajLe = horloge.Aujourdhui }) with
        {
            Module = module,
            Etape = etape,
            Etiquette = string.IsNullOrWhiteSpace(s.Etiquette) ? null : s.Etiquette.Trim(),
            Libelle = libelle,
            Prevu = s.Prevu,
            Consomme = s.Consomme,
            ResteAFaire = s.ResteAFaire,
            MajLe = horloge.Aujourdhui,
        };
        entrepot.Enregistrer(ligne);
        var attente = SuivreAttenteDuLot(ligne);
        Modifie(projet.Id);
        return new ResultatSaisie($"« {libelle} » enregistré : {Formats.Nombre(s.Consomme)} j consommés sur {Formats.Nombre(s.Prevu)} j.{attente}", ligne.Id.ToString());
    }

    /// <summary>
    /// Une estimation à valider ou un devis transmis attend le client : une attente s'ouvre toute seule, relancée comme les autres.
    /// Elle se ferme dès que le lot change d'étape (décision A43). Renvoie une phrase pour le message de confirmation.
    /// </summary>
    private string SuivreAttenteDuLot(LigneBudgetaire lot)
    {
        var ouvertes = entrepot.ListerParProjet<Attente>(lot.ProjetId).Where(a => a.LotId == lot.Id && !a.Close).ToList();
        var attendu = lot.Etape switch
        {
            EtapeLot.EstimationAValider => $"Validation de l'estimation du lot « {lot.Libelle} »",
            EtapeLot.DevisTransmis => $"Signature du devis du lot « {lot.Libelle} »",
            _ => null,
        };

        foreach (var a in ouvertes.Where(a => attendu is null || a.Attendu != attendu))
        {
            entrepot.Enregistrer(a with { Close = true });
        }

        if (attendu is null || ouvertes.Any(a => a.Attendu == attendu))
        {
            return "";
        }

        entrepot.Enregistrer(new Attente { ProjetId = lot.ProjetId, LotId = lot.Id, Attendu = attendu, EnvoyeLe = horloge.Aujourdhui });
        return " Une attente client est ouverte : elle sera relancée.";
    }

    private void FermerAttentesPv(Guid jalonId, Guid projetId)
    {
        foreach (var a in entrepot.ListerParProjet<Attente>(projetId).Where(a => a.JalonId == jalonId && !a.Close))
        {
            entrepot.Enregistrer(a with { Close = true });
        }
    }

    /// <summary>
    /// Avance une livraison dans son circuit : PV envoyé (une attente de signature s'ouvre), PV signé (elle se ferme, la facturation
    /// est à demander), facturation demandée à la collègue, ou retour en arrière d'une étape (décision A49).
    /// </summary>
    public ResultatSaisie AvancerLivraison(SaisieLivraison s)
    {
        var jalon = entrepot.Lire<Jalon>(s.JalonId) ?? throw new SaisieInvalideException("Cette livraison n'existe plus. Actualiser la fiche du projet.");
        if (!Livrables.PvAttendu(jalon))
        {
            throw new SaisieInvalideException($"« {jalon.Libelle} » n'appelle pas de PV. Modifier le jalon pour changer ce choix.");
        }

        var quand = s.Date ?? horloge.Aujourdhui;
        var pv = Livrables.LibellePv(Livrables.TypeDePv(jalon));
        var qui = (entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil()).NomFacturation;
        qui = string.IsNullOrWhiteSpace(qui) ? "la facturation" : qui;
        Jalon apres;
        string message;
        switch (s.Etape)
        {
            case "pv-envoye":
                apres = jalon with { PvEnvoyeLe = quand };
                entrepot.Enregistrer(apres);
                FermerAttentesPv(jalon.Id, jalon.ProjetId);
                entrepot.Enregistrer(new Attente { ProjetId = jalon.ProjetId, JalonId = jalon.Id, Attendu = $"Signature du {pv} de « {jalon.Libelle} »", EnvoyeLe = quand });
                message = $"{pv} envoyé le {Jour(quand)} : une attente de signature est ouverte, elle sera relancée.";
                break;
            case "pv-signe":
                var numero = string.IsNullOrWhiteSpace(s.Numero) ? jalon.PvNumero : s.Numero.Trim();
                apres = jalon with { PvSigneLe = quand, PvEnvoyeLe = jalon.PvEnvoyeLe ?? quand, PvNumero = numero };
                entrepot.Enregistrer(apres);
                FermerAttentesPv(jalon.Id, jalon.ProjetId);
                message = jalon.Facturable
                    ? $"{pv} signé le {Jour(quand)}. Il reste à dire à {qui} de facturer."
                    : $"{pv} signé le {Jour(quand)}.";
                break;
            case "facturation-demandee":
                if (jalon.PvSigneLe is null)
                {
                    throw new SaisieInvalideException($"Le {pv} de « {jalon.Libelle} » n'est pas encore signé. Marquer d'abord le PV comme signé.");
                }

                apres = jalon with { FacturationDemandeeLe = quand };
                entrepot.Enregistrer(apres);
                message = $"Facturation demandée à {qui} le {Jour(quand)}.";
                break;
            case "retour":
                if (jalon.FacturationDemandeeLe is not null)
                {
                    apres = jalon with { FacturationDemandeeLe = null };
                    message = "Facturation de nouveau à demander.";
                }
                else if (jalon.PvSigneLe is not null)
                {
                    apres = jalon with { PvSigneLe = null, PvNumero = null, PvFichier = null };
                    message = $"{pv} de nouveau en attente de signature.";
                }
                else if (jalon.PvEnvoyeLe is not null)
                {
                    apres = jalon with { PvEnvoyeLe = null };
                    FermerAttentesPv(jalon.Id, jalon.ProjetId);
                    message = $"{pv} de nouveau à envoyer.";
                }
                else
                {
                    throw new SaisieInvalideException("Rien à annuler : aucune étape du PV n'a été enregistrée.");
                }

                entrepot.Enregistrer(apres);
                if (apres.PvEnvoyeLe is not null && apres.PvSigneLe is null)
                {
                    // Retour à « PV envoyé » : la signature est de nouveau attendue du client.
                    FermerAttentesPv(jalon.Id, jalon.ProjetId);
                    entrepot.Enregistrer(new Attente { ProjetId = jalon.ProjetId, JalonId = jalon.Id, Attendu = $"Signature du {pv} de « {jalon.Libelle} »", EnvoyeLe = apres.PvEnvoyeLe.Value });
                }

                break;
            default:
                throw new SaisieInvalideException("Étape inconnue. Choisir PV envoyé, PV signé ou facturation demandée.");
        }

        Modifie(jalon.ProjetId);
        return new ResultatSaisie(message, jalon.Id.ToString());
    }

    public ResultatSaisie EnregistrerAvenant(SaisieAvenant s)
    {
        var projet = ProjetExistant(s.ProjetId);
        var nature = s.Nature switch
        {
            "avenant" => NatureAvenant.Avenant,
            "devis" => NatureAvenant.Devis,
            _ => throw new SaisieInvalideException("Choisir « Devis » ou « Avenant ».", "nature"),
        };
        var nom = NomNature(nature);
        var libelle = Requis(s.Libelle, "libelle", $"Le libellé du {nom.ToLowerInvariant()} est vide. Saisir par exemple « Évolutions 2027 – suivi des formations ».");
        if (s.Jours <= 0)
        {
            throw new SaisieInvalideException($"Le nombre de jours du {nom.ToLowerInvariant()} doit être supérieur à zéro.", "jours");
        }

        var existant = s.Id is { } id ? entrepot.Lire<Avenant>(id) : null;
        var numero = string.IsNullOrWhiteSpace(s.Numero) ? null : s.Numero.Trim();
        if (numero is not null && entrepot.ListerParProjet<Avenant>(projet.Id).Any(a => a.Id != s.Id && string.Equals(a.Numero, numero, StringComparison.OrdinalIgnoreCase)))
        {
            throw new SaisieInvalideException($"Le numéro « {numero} » est déjà celui d'un autre devis de ce projet. Vérifier le numéro, ou modifier le devis existant.", "numero");
        }

        var avenant = (existant ?? new Avenant { ProjetId = projet.Id, Libelle = libelle }) with
        {
            Libelle = libelle, Jours = s.Jours, Signe = s.Signe, Nature = nature, Numero = numero, DateDevis = s.DateDevis, MontantEuros = s.MontantEuros,
        };
        entrepot.Enregistrer(avenant);
        Modifie(projet.Id);
        var effet = s.Signe ? "compté dans le budget prévu" : "non signé : pas encore compté dans le budget prévu";
        return new ResultatSaisie($"{nom} « {libelle} » ({Formats.Nombre(s.Jours)} j) enregistré, {effet}.", avenant.Id.ToString());
    }

    public ResultatSaisie EnregistrerTache(SaisieTache s)
    {
        var titre = Requis(s.Titre, "titre", "Le titre est vide. Saisir quelques mots pour décrire la tâche.");
        string? module = null;
        if (s.ProjetId is { } pid)
        {
            module = ModuleDuProjet(ProjetExistant(pid), s.Module);
        }
        else if (!string.IsNullOrWhiteSpace(s.Module))
        {
            throw new SaisieInvalideException("Une tâche sans projet ne peut pas avoir de module. Choisir d'abord le projet.", "module");
        }

        var priorite = s.Priorite switch
        {
            "haute" => Priorite.Haute,
            "basse" => Priorite.Basse,
            "normale" => Priorite.Normale,
            _ => throw new SaisieInvalideException("Choisir une priorité : haute, normale ou basse.", "priorite"),
        };
        if (!s.ConfirmerJourNonOuvre && !s.Faite && s.Echeance is { } echeance && JourNonOuvre(echeance, "echeance") is { } avertissement)
        {
            return avertissement;
        }

        var existante = s.Id is { } id ? entrepot.Lire<Tache>(id) : null;
        var tache = (existante ?? new Tache { Titre = titre }) with
        {
            Module = module,
            ProjetId = s.ProjetId,
            Titre = titre,
            Echeance = s.Echeance,
            Priorite = priorite,
            Faite = s.Faite,
            FaiteLe = s.Faite ? existante?.FaiteLe ?? horloge.Aujourdhui : null,
        };
        entrepot.Enregistrer(tache);
        Modifie(s.ProjetId);
        return new ResultatSaisie(existante is null ? $"Tâche « {titre} » créée." : $"Tâche « {titre} » enregistrée.", tache.Id.ToString());
    }

    // ---------- Réglages, congés, règles ----------

    public ResultatSaisie EnregistrerReglages(SaisieReglages s)
    {
        var adresses = new List<string>();
        foreach (var a in s.Adresses.Select(a => a.Trim().ToLowerInvariant()).Where(a => a.Length > 0))
        {
            if (!Email().IsMatch(a))
            {
                throw new SaisieInvalideException($"« {a} » n'est pas une adresse de messagerie complète. Saisir par exemple « prenom.nom@entreprise.fr ».", "adresses");
            }

            if (!adresses.Contains(a))
            {
                adresses.Add(a);
            }
        }

        var profil = (entrepot.Lire<Profil>(Profil.IdUnique) ?? new Profil()) with
        {
            Nom = (s.Nom ?? "").Trim(),
            Adresses = adresses,
            LundiPentecoteTravaille = s.LundiPentecoteTravaille,
            FeriesAlsaceMoselle = s.FeriesAlsaceMoselle,
            NomFacturation = (s.NomFacturation ?? "").Trim(),
            RangementAuto = (s.RangementAuto ?? "").Trim().ToLowerInvariant() switch
            {
                "aucun" => NiveauRangement.Aucun,
                "surs" => NiveauRangement.Surs,
                "probables" or "" => NiveauRangement.Probables,
                _ => throw new SaisieInvalideException("Choisir le rangement automatique : aucun, seulement les mails sûrs, ou les mails probables aussi.", "rangementAuto"),
            },
            IgnorerReponsesAutomatiques = s.IgnorerReponsesAutomatiques,
        };
        entrepot.Enregistrer(profil);
        Modifie(null);
        return new ResultatSaisie("Réglages enregistrés.");
    }

    public ResultatSaisie EnregistrerAbsence(SaisieAbsence s)
    {
        var type = s.Type switch
        {
            "conge" => TypeAbsence.Conge,
            "rtt" => TypeAbsence.Rtt,
            "autre" => TypeAbsence.AutreAbsence,
            _ => throw new SaisieInvalideException("Choisir le type d'absence : congé, RTT ou autre absence.", "type"),
        };
        Absence absence;
        try
        {
            absence = new Absence(s.Debut, s.Fin, type, s.DebutApresMidi, s.FinMidi) { Id = s.Id ?? Guid.NewGuid() };
        }
        catch (ArgumentException ex)
        {
            throw new SaisieInvalideException(ex.Message, s.Fin < s.Debut ? "fin" : "finMidi");
        }

        entrepot.Enregistrer(absence);
        Modifie(null);
        var jours = new CalendrierTravail().Capacite(s.Debut, s.Fin);
        var absent = jours.JoursOuvres - new CalendrierTravail(absences: [absence]).Capacite(s.Debut, s.Fin).Disponible;
        return new ResultatSaisie($"{LibelleAbsence(type)} du {Jour(s.Debut)} au {Jour(s.Fin)} enregistré : {Formats.Nombre(absent)} {Formats.Accorder(absent, "jour ouvré", "jours ouvrés")} d'absence.", absence.Id.ToString());
    }

    public ResultatSaisie ModifierRegle(Guid regleId, Guid projetId)
    {
        var regle = entrepot.Lire<RegleClassement>(regleId)
            ?? throw new SaisieInvalideException("Cette règle n'existe plus. Actualiser la liste des règles.");
        var projet = ProjetExistant(projetId);
        entrepot.Enregistrer(regle with { ProjetId = projetId });
        Modifie(null);
        return new ResultatSaisie($"Règle modifiée : {regle.Valeur} sera proposé pour « {projet.Nom} ».");
    }

    // ---------- Suppression et restauration ----------

    /// <summary>Supprime un élément ; il reste récupérable 30 jours (bouton Annuler, CDC §9).</summary>
    public ResultatSaisie Supprimer(string entite, Guid id)
    {
        switch (entite)
        {
            case "projet":
                var projet = entrepot.Lire<Projet>(id) ?? throw Introuvable();
                entrepot.Supprimer<Projet>(id);
                Modifie(id);
                return new ResultatSaisie($"Projet « {projet.Nom} » supprimé. Il reste récupérable pendant 30 jours.", id.ToString());
            case "client":
                var client = entrepot.Lire<Client>(id) ?? throw Introuvable();
                var rattaches = entrepot.Lister<Projet>().Count(p => p.ClientId == id);
                if (rattaches > 0)
                {
                    throw new SaisieInvalideException(
                        $"« {client.Nom} » a {rattaches} {Formats.Accorder(rattaches, "projet", "projets")}. Rattacher ces projets à un autre client avant de supprimer celui-ci.");
                }

                entrepot.Supprimer<Client>(id);
                return Supprime($"Client « {client.Nom} » supprimé.", id, null);
            case "jalon": return SupprimerDeProjet<Jalon>(id, j => $"« {j.Libelle} » supprimé.", j => j.ProjetId);
            case "lot": return SupprimerDeProjet<LigneBudgetaire>(id, l => $"« {l.Libelle} » supprimé.", l => l.ProjetId);
            case "avenant": return SupprimerDeProjet<Avenant>(id, a => $"{NomNature(a.Nature)} « {a.Libelle} » supprimé.", a => a.ProjetId);
            case "tache": return SupprimerDeProjet<Tache>(id, t => $"Tâche « {t.Titre} » supprimée.", t => t.ProjetId);
            case "absence": return SupprimerDeProjet<Absence>(id, a => $"{LibelleAbsence(a.Type)} du {Jour(a.Debut)} supprimé.", _ => null);
            case "test": return SupprimerDeProjet<Domain.Recette.TestRecette>(id, t => $"Test « {t.Titre} » supprimé.", t => t.ProjetId);
            case "regle": return SupprimerDeProjet<RegleClassement>(id, r => $"Règle « {r.Valeur} » supprimée.", _ => null);
            default: throw new SaisieInvalideException("Ce type d'élément ne peut pas être supprimé ici.");
        }
    }

    public ResultatSaisie Restaurer(string entite, Guid id)
    {
        switch (entite)
        {
            case "projet": entrepot.Restaurer<Projet>(id); break;
            case "client": entrepot.Restaurer<Client>(id); break;
            case "jalon": entrepot.Restaurer<Jalon>(id); break;
            case "lot": entrepot.Restaurer<LigneBudgetaire>(id); break;
            case "avenant": entrepot.Restaurer<Avenant>(id); break;
            case "tache": entrepot.Restaurer<Tache>(id); break;
            case "absence": entrepot.Restaurer<Absence>(id); break;
            case "test": entrepot.Restaurer<Domain.Recette.TestRecette>(id); break;
            case "regle": entrepot.Restaurer<RegleClassement>(id); break;
            default: throw new SaisieInvalideException("Ce type d'élément ne peut pas être restauré ici.");
        }

        Modifie(null);
        return new ResultatSaisie("Suppression annulée.", id.ToString());
    }

    // ---------- Outils ----------

    private ResultatSaisie SupprimerDeProjet<T>(Guid id, Func<T, string> message, Func<T, Guid?> projet) where T : class, IEntite
    {
        var entite = entrepot.Lire<T>(id) ?? throw Introuvable();
        entrepot.Supprimer<T>(id);
        return Supprime(message(entite), id, projet(entite));
    }

    private ResultatSaisie Supprime(string message, Guid id, Guid? projetId)
    {
        Modifie(projetId);
        return new ResultatSaisie(message, id.ToString());
    }

    /// <summary>Avertissement si la date tombe un jour non ouvré, avec le dernier jour ouvré précédent (CDC §16).</summary>
    private ResultatSaisie? JourNonOuvre(DateOnly date, string champ)
    {
        var calendrier = FournisseurCalendrier.Construire(entrepot);
        if (calendrier.EstOuvre(date))
        {
            return null;
        }

        var motif = Formats.MinusculeInitiale(calendrier.MotifNonOuvre(date) ?? "jour non ouvré");
        var proposee = calendrier.RamenerAuJourOuvrePrecedent(date);
        return new ResultatSaisie(
            "Rien n'a été enregistré.",
            Avertissement: $"Le {Jour(date)} n'est pas un jour ouvré ({motif}). Ramener l'échéance au {Jour(proposee)} ?",
            DateProposee: proposee.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    /// <summary>Module choisi, ramené à l'orthographe du projet ; refusé s'il n'existe pas dans le projet.</summary>
    private static string? ModuleDuProjet(Projet projet, string? module)
    {
        if (string.IsNullOrWhiteSpace(module))
        {
            return null;
        }

        return projet.Modules.FirstOrDefault(m => string.Equals(m, module.Trim(), StringComparison.CurrentCultureIgnoreCase))
            ?? throw new SaisieInvalideException(
                $"Le module « {module.Trim()} » n'existe pas dans « {projet.Nom} ». Choisir un module de la liste, ou l'ajouter dans « Modifier le projet ».", "module");
    }

    private Projet ProjetExistant(Guid id) =>
        entrepot.Lire<Projet>(id) ?? throw new SaisieInvalideException("Ce projet n'existe plus. Actualiser la vue.", "projetId");

    private static string Requis(string? valeur, string champ, string message)
    {
        var v = (valeur ?? "").Trim();
        return v.Length > 0 ? v : throw new SaisieInvalideException(message, champ);
    }

    private static void Positif(decimal valeur, string champ, string libelle)
    {
        if (valeur < 0)
        {
            throw new SaisieInvalideException($"{libelle} ne peut pas être négatif. Saisir un nombre de jours, 0 compris.", champ);
        }
    }

    private static SaisieInvalideException Introuvable() => new("Cet élément n'existe plus. Actualiser la vue.");

    private static string Jour(DateOnly date) => date.ToString("dddd dd/MM", Francais);

    private static string NomNature(NatureAvenant nature) => nature == NatureAvenant.Devis ? "Devis" : "Avenant";

    private static string LibelleAbsence(TypeAbsence type) => type switch
    {
        TypeAbsence.Conge => "Congé",
        TypeAbsence.Rtt => "RTT",
        _ => "Absence",
    };

    private void Modifie(Guid? projetId) => bus.Publier(new DonneesProjetModifiees(projetId));
}
