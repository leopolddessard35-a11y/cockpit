using Cockpit.Domain.Import;

namespace Cockpit.Domain.Tests.Import;

/// <summary>
/// Regroupement des mails d'un même fil : par les en-têtes de réponse, sinon par l'objet nettoyé (CDC §7).
/// </summary>
public class FilsTests
{
    private static readonly Guid FilComite = Guid.NewGuid();
    private static readonly Guid FilDc07 = Guid.NewGuid();

    private static readonly Dictionary<string, Guid> ParMessageId = new()
    {
        [Empreinte.NormaliserMessageId("<cr-comite@bati-sud.example>")] = FilComite,
    };

    private static readonly Dictionary<string, Guid> ParObjet = new()
    {
        [Objet.Cle("Demande de changement DC-07")] = FilDc07,
    };

    private static ContenuImporte Mail(string objet, string? inReplyTo = null, params string[] references) => new()
    {
        Source = TypeSource.Mail,
        Objet = objet,
        InReplyTo = inReplyTo,
        References = references,
        De = new Adresse("Marc Teyssier", "marc.teyssier@bati-sud.example"),
        Date = new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero),
    };

    private static Guid? Chercher(string cle, Dictionary<string, Guid> d) => d.TryGetValue(cle, out var v) ? v : null;

    [Fact]
    public void Rattache_par_l_en_tete_In_Reply_To()
    {
        var fil = Fils.Trouver(Mail("Objet modifié par le client", "<CR-COMITE@bati-sud.example>"),
            id => Chercher(id, ParMessageId), o => Chercher(o, ParObjet));

        Assert.Equal(FilComite, fil.FilId);
        Assert.Equal(RattachementFil.ParEnTetes, fil.Rattachement);
    }

    [Fact]
    public void Rattache_par_les_references_si_In_Reply_To_est_inconnu()
    {
        var fil = Fils.Trouver(Mail("Autre", "<inconnu@x>", "<a@x>", "<cr-comite@bati-sud.example>"),
            id => Chercher(id, ParMessageId), o => Chercher(o, ParObjet));

        Assert.Equal(FilComite, fil.FilId);
    }

    [Fact]
    public void Rattache_par_l_objet_nettoye_a_defaut_d_en_tetes()
    {
        var fil = Fils.Trouver(Mail("TR: RE: demande de changement DC-07"),
            id => Chercher(id, ParMessageId), o => Chercher(o, ParObjet));

        Assert.Equal(FilDc07, fil.FilId);
        Assert.Equal(RattachementFil.ParObjet, fil.Rattachement);
    }

    [Fact]
    public void Ouvre_un_nouveau_fil_sinon()
    {
        var fil = Fils.Trouver(Mail("Nouveau sujet"), id => Chercher(id, ParMessageId), o => Chercher(o, ParObjet));

        Assert.Equal(RattachementFil.NouveauFil, fil.Rattachement);
        Assert.NotEqual(Guid.Empty, fil.FilId);
    }

    [Fact]
    public void Ne_regroupe_pas_par_un_objet_vide()
    {
        var parObjetVide = new Dictionary<string, Guid> { [Objet.Cle("")] = Guid.NewGuid() };

        var fil = Fils.Trouver(Mail("RE:"), _ => null, o => Chercher(o, parObjetVide));

        Assert.Equal(RattachementFil.NouveauFil, fil.Rattachement);
    }
}
