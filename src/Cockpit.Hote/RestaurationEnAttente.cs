using Cockpit.Application.Ports;
using Cockpit.Infrastructure.Sauvegarde;
using Cockpit.Infrastructure.Stockage;

namespace Cockpit.Hote;

/// <summary>
/// Restauration guidée d'une sauvegarde (CDC §9). La base ne peut pas être remplacée pendant qu'elle est ouverte : le choix est noté,
/// puis appliqué au prochain démarrage, avant l'ouverture de la base. La base actuelle est mise de côté, jamais supprimée.
/// </summary>
public static class RestaurationEnAttente
{
    private const string Marqueur = "restauration.txt";

    private static string Chemin(Emplacements e) => Path.Combine(e.Racine, Marqueur);

    public static bool EstPlanifiee(Emplacements e) => File.Exists(Chemin(e));

    /// <summary>Note la sauvegarde à restaurer au prochain démarrage (nom de son dossier).</summary>
    public static void Planifier(Emplacements e, ServiceSauvegarde sauvegardes, string nom)
    {
        if (!sauvegardes.Lister().Any(s => Path.GetFileName(s.Chemin) == nom))
        {
            throw new InvalidOperationException("Cette sauvegarde n'existe plus. Actualiser la liste, puis choisir une sauvegarde proposée.");
        }

        File.WriteAllText(Chemin(e), nom);
    }

    public static void Annuler(Emplacements e)
    {
        if (File.Exists(Chemin(e)))
        {
            File.Delete(Chemin(e));
        }
    }

    /// <summary>Applique la restauration demandée, s'il y en a une. À appeler avant d'ouvrir la base ; renvoie le message à montrer.</summary>
    public static string? AppliquerSiDemandee(Emplacements e, byte[] cle, IHorloge horloge)
    {
        if (!File.Exists(Chemin(e)))
        {
            return null;
        }

        var nom = File.ReadAllText(Chemin(e)).Trim();
        File.Delete(Chemin(e));   // une restauration qui échoue ne doit pas se rejouer à chaque démarrage
        try
        {
            var service = new ServiceSauvegarde(e.Sauvegardes, cle, horloge);
            var info = service.Lister().FirstOrDefault(s => Path.GetFileName(s.Chemin) == nom)
                ?? throw new BaseIllisibleException("La sauvegarde choisie n'existe plus. Votre base actuelle n'a pas été modifiée.");
            var miseDeCote = service.Restaurer(info, e.Base, e.Coffre);
            return $"{info.Libelle} a été restaurée. Votre ancienne base est conservée à côté : {Path.GetFileName(miseDeCote)}.";
        }
        catch (BaseIllisibleException ex)
        {
            return ex.Message;
        }
    }
}
