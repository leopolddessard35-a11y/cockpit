namespace Cockpit.Domain.Import;

public enum RattachementFil
{
    ParEnTetes,
    ParObjet,
    NouveauFil,
}

public sealed record ResultatFil(Guid FilId, RattachementFil Rattachement);

/// <summary>
/// Regroupement des mails d'un même fil (CDC §7) : par les identifiants de réponse des en-têtes
/// (In-Reply-To, puis References du plus récent au plus ancien), à défaut par l'objet nettoyé.
/// </summary>
public static class Fils
{
    /// <param name="contenu">Mail à rattacher.</param>
    /// <param name="filParMessageId">Fil connu d'un identifiant de message normalisé.</param>
    /// <param name="filParObjet">Fil connu d'une clé d'objet (<see cref="Objet.Cle"/>).</param>
    public static ResultatFil Trouver(ContenuImporte contenu, Func<string, Guid?> filParMessageId, Func<string, Guid?> filParObjet)
    {
        ArgumentNullException.ThrowIfNull(contenu);
        var enTetes = new List<string>();
        if (!string.IsNullOrWhiteSpace(contenu.InReplyTo))
        {
            enTetes.Add(contenu.InReplyTo);
        }

        enTetes.AddRange(contenu.References.Reverse());
        foreach (var id in enTetes.Where(i => !string.IsNullOrWhiteSpace(i)))
        {
            if (filParMessageId(Empreinte.NormaliserMessageId(id)) is { } fil)
            {
                return new ResultatFil(fil, RattachementFil.ParEnTetes);
            }
        }

        var cle = Objet.Cle(contenu.Objet);
        if (cle.Length > 0 && filParObjet(cle) is { } parObjet)
        {
            return new ResultatFil(parObjet, RattachementFil.ParObjet);
        }

        return new ResultatFil(Guid.NewGuid(), RattachementFil.NouveauFil);
    }
}
