using System.Text;
using Cockpit.Domain.Import;
using Cockpit.Infrastructure.Tests.Outils;

namespace Cockpit.Infrastructure.Tests.Stockage;

/// <summary>Coffre des originaux et des pièces jointes : chiffré, dédoublonné, intègre (CDC §8, §9).</summary>
public sealed class CoffreFichiersTests : IDisposable
{
    private readonly BaseTemporaire _b = new();

    public void Dispose() => _b.Dispose();

    [Fact]
    public void Depose_puis_relit_le_contenu_a_l_identique()
    {
        var contenu = Encoding.UTF8.GetBytes("Original du mail DC-07, à conserver intact.");

        var empreinte = _b.Coffre.Deposer(contenu);

        Assert.Equal(Empreinte.DepuisOctets(contenu), empreinte);
        Assert.Equal(contenu, _b.Coffre.Lire(empreinte));
    }

    [Fact]
    public void Chiffre_les_fichiers_sur_le_disque()
    {
        _b.Coffre.Deposer(Encoding.UTF8.GetBytes("Données client confidentielles"));

        var fichier = Assert.Single(Directory.GetFiles(_b.Coffre.Dossier, "*", SearchOption.AllDirectories));
        Assert.DoesNotContain("confidentielles", Encoding.UTF8.GetString(File.ReadAllBytes(fichier)));
    }

    [Fact]
    public void Ne_stocke_qu_une_fois_une_meme_piece_jointe()
    {
        var contenu = Encoding.UTF8.GetBytes("Même pièce jointe dans deux mails");

        _b.Coffre.Deposer(contenu);
        _b.Coffre.Deposer(contenu.ToArray());

        Assert.Single(Directory.GetFiles(_b.Coffre.Dossier, "*", SearchOption.AllDirectories));
        Assert.Single(_b.Coffre.Lister());
    }

    [Fact]
    public void Detecte_un_fichier_modifie_hors_de_Cockpit()
    {
        var empreinte = _b.Coffre.Deposer(Encoding.UTF8.GetBytes("Contenu"));
        var fichier = Directory.GetFiles(_b.Coffre.Dossier, "*", SearchOption.AllDirectories)[0];
        var octets = File.ReadAllBytes(fichier);
        octets[15] ^= 0xFF;
        File.WriteAllBytes(fichier, octets);

        var erreur = Assert.Throws<InvalidDataException>(() => _b.Coffre.Lire(empreinte));
        Assert.Contains("Restaurer la dernière sauvegarde", erreur.Message);
    }

    [Fact]
    public void Explique_qu_un_fichier_est_introuvable()
    {
        var erreur = Assert.Throws<FileNotFoundException>(() => _b.Coffre.Lire("sha256:" + new string('0', 64)));

        Assert.Contains("réimporter le fichier", erreur.Message);
    }
}
