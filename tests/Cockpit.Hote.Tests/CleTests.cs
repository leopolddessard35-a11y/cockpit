using System.Security.Cryptography;
using Cockpit.Application.Ports;
using Cockpit.Hote.Cle;
using Cockpit.Infrastructure.Stockage;

namespace Cockpit.Hote.Tests;

public sealed class CleTests : IDisposable
{
    private readonly string _dossier = Directory.CreateTempSubdirectory("cockpit-cle-").FullName;

    public void Dispose() => Directory.Delete(_dossier, recursive: true);

    [Fact]
    public void Cree_une_cle_de_256_bits_au_premier_lancement_et_la_relit_ensuite()
    {
        var gestionnaire = new GestionnaireCle(_dossier, new ProtecteurDeTest());

        var premiere = gestionnaire.ObtenirOuCreer();
        var seconde = new GestionnaireCle(_dossier, new ProtecteurDeTest()).ObtenirOuCreer();

        Assert.Equal(32, premiere.Length);
        Assert.Equal(premiere, seconde);
    }

    [Fact]
    public void N_ecrit_jamais_la_cle_en_clair_sur_le_disque()
    {
        var cle = new GestionnaireCle(_dossier, new ProtecteurDeTest()).ObtenirOuCreer();

        var fichier = File.ReadAllBytes(Path.Combine(_dossier, GestionnaireCle.NomFichier));

        Assert.False(fichier.AsSpan().IndexOf(cle) >= 0);
    }

    [Fact]
    public void Explique_quoi_faire_quand_un_autre_compte_Windows_ouvre_la_cle()
    {
        new GestionnaireCle(_dossier, new ProtecteurDeTest(0x5A)).ObtenirOuCreer();

        var erreur = Assert.Throws<CleIllisibleException>(() => new GestionnaireCle(_dossier, new ProtecteurDeTest(0x11)).ObtenirOuCreer());

        Assert.Contains("compte Windows", erreur.Message, StringComparison.Ordinal);
        Assert.Contains("Les données n'ont pas été modifiées", erreur.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_dossier, GestionnaireCle.NomFichier)));   // la clé n'est pas remplacée
    }

    [Fact]
    public void Une_mauvaise_cle_ne_peut_pas_ouvrir_la_base()
    {
        var emplacements = new Emplacements(_dossier, Path.Combine(_dossier, "Dépôt"));
        using (ContexteCockpit.Ouvrir(emplacements, RandomNumberGenerator.GetBytes(32), new HorlogeFixe(Poste.T0)))
        {
        }

        Assert.Throws<BaseIllisibleException>(() => ContexteCockpit.Ouvrir(emplacements, RandomNumberGenerator.GetBytes(32), new HorlogeFixe(Poste.T0)));
    }
}
