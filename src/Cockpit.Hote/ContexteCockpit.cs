using System.Security.Cryptography;
using System.Text;
using Cockpit.Application.Evenements;
using Cockpit.Application.Import;
using Cockpit.Application.Ports;
using Cockpit.Application.Projets;
using Cockpit.Application.Saisie;
using Cockpit.Application.TableauDeBord;
using Cockpit.Domain.Journal;
using Cockpit.Infrastructure.Lecture;
using Cockpit.Infrastructure.Sauvegarde;
using Cockpit.Infrastructure.Stockage;
using Microsoft.Data.Sqlite;

namespace Cockpit.Hote;

/// <summary>
/// Racine de composition : ouvre la base chiffrée et assemble les services. Une seule instance par lancement ;
/// toute l'application s'appuie dessus (ni singleton caché, ni conteneur d'injection).
/// </summary>
public sealed class ContexteCockpit : IDisposable
{
    private readonly byte[] _cle;

    private ContexteCockpit(Emplacements emplacements, byte[] cleAppelant, IHorloge horloge, IReconnaissanceTexte? ocr)
    {
        Emplacements = emplacements;
        // Copie privée : la fermeture l'efface de la mémoire sans toucher à celle de l'appelant.
        var cle = (byte[])cleAppelant.Clone();
        _cle = cle;
        Horloge = horloge;
        Base = BaseLocale.Ouvrir(emplacements.Base, cle);
        var poste = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.MachineName)))[..8];
        Entrepot = new EntrepotSqlite(Base, new HorlogeHybride($"poste-{poste}", () => horloge.Maintenant), horloge);
        Coffre = new CoffreFichiers(emplacements.Coffre, cle);
        Sauvegardes = new ServiceSauvegarde(emplacements.Sauvegardes, cle, horloge);

        Recette = new ServiceRecette(Entrepot, horloge, Bus);
        Taches = new ServiceTaches(Entrepot, horloge, Bus, Recette.CorrectionFaite);
        Saisie = new ServiceSaisie(Entrepot, horloge, Bus);
        Calendrier = () => FournisseurCalendrier.Construire(Entrepot);
        Tableau = new ServiceTableauDeBord(Entrepot, horloge, Calendrier);
        Vues = new ServiceVues(Entrepot, horloge, Tableau);
        Suivi = new ServiceInitialisationSuivi(Entrepot, new LecteurClasseur(), horloge, Bus);
        Import = new ServiceImport(Entrepot, Coffre, new LecteurFichiers(ocr), horloge, Bus, Calendrier);
        Boite = new ServiceBoiteEntree(Entrepot, horloge, Bus, Import.Reclasser);
        Rappel = new RappelImport(Entrepot, horloge, Calendrier);
    }


    public Emplacements Emplacements { get; }
    public IHorloge Horloge { get; }
    public BusEvenements Bus { get; } = new();
    public BaseLocale Base { get; }
    public EntrepotSqlite Entrepot { get; }
    public CoffreFichiers Coffre { get; }
    public ServiceSauvegarde Sauvegardes { get; }
    public ServiceRecette Recette { get; }
    public ServiceTaches Taches { get; }
    public ServiceSaisie Saisie { get; }
    public Func<Domain.Calendrier.CalendrierTravail> Calendrier { get; }
    public ServiceTableauDeBord Tableau { get; }
    public ServiceVues Vues { get; }
    public ServiceImport Import { get; }
    public ServiceBoiteEntree Boite { get; }
    public RappelImport Rappel { get; }
    public LecteurPst Pst { get; } = new();
    public ServiceInitialisationSuivi Suivi { get; }

    /// <exception cref="BaseIllisibleException">Clé incorrecte ou base abîmée.</exception>
    public static ContexteCockpit Ouvrir(Emplacements emplacements, byte[] cle, IHorloge? horloge = null, IReconnaissanceTexte? ocr = null) =>
        new(emplacements, cle, horloge ?? new HorlogeSysteme(), ocr);

    /// <summary>
    /// Sauvegarde chiffrée du jour si elle n'est pas déjà faite, puis purge au-delà de 30 jours (CDC §9).
    /// Renvoie un texte à afficher, ou <c>null</c> s'il n'y avait rien à faire.
    /// </summary>
    public string? SauvegarderSiNecessaire()
    {
        if (Sauvegardes.SauvegardeDuJourFaite())
        {
            return null;
        }

        var info = Sauvegardes.Sauvegarder(Base, Coffre);
        Sauvegardes.Purger();
        Entrepot.PurgerCorbeille();
        return $"Sauvegarde chiffrée faite : {info.Libelle}.";
    }

    public void Dispose()
    {
        Base.Dispose();
        SqliteConnection.ClearAllPools();
        Array.Clear(_cle);
    }
}
