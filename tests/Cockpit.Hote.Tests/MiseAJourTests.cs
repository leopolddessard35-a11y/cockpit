using Cockpit.Hote;

namespace Cockpit.Hote.Tests;

public sealed class MiseAJourTests : IDisposable
{
    private readonly Poste _p = new();

    public void Dispose() => _p.Dispose();

    [Fact]
    public async Task Met_la_base_de_cote_au_premier_lancement_d_une_nouvelle_version()
    {
        Assert.Null(MiseAJour.SauvegarderAvantMiseAJour(_p.Emplacements, "0.1.10"));   // premier lancement : rien à protéger
        await _p.Executer(new { type = "client.enregistrer", saisie = new { id = (string?)null, nom = "RSF", domaines = Array.Empty<string>(), poids = 3, delaiRelance = 3 } });
        _p.Fermer();

        var copie = MiseAJour.SauvegarderAvantMiseAJour(_p.Emplacements, "0.1.11");

        Assert.NotNull(copie);
        Assert.Contains("0.1.10-vers-0.1.11", copie, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(copie!, "cockpit.db")));
        Assert.True(File.Exists(Path.Combine(copie, "cle.bin")));
        Assert.Equal("0.1.11", File.ReadAllText(Path.Combine(_p.Emplacements.Racine, MiseAJour.FichierVersion)));
    }

    [Fact]
    public void Ne_copie_rien_quand_la_version_ne_change_pas()
    {
        MiseAJour.SauvegarderAvantMiseAJour(_p.Emplacements, "0.1.10");
        _p.Fermer();

        Assert.Null(MiseAJour.SauvegarderAvantMiseAJour(_p.Emplacements, "0.1.10"));
    }

    [Fact]
    public async Task La_copie_est_une_base_chiffree_qui_se_rouvre_avec_la_meme_cle()
    {
        MiseAJour.SauvegarderAvantMiseAJour(_p.Emplacements, "0.1.1");
        await _p.Executer(new { type = "client.enregistrer", saisie = new { id = (string?)null, nom = "Fondation Hans Wilsdorf", domaines = Array.Empty<string>(), poids = 3, delaiRelance = 3 } });
        _p.Fermer();
        var copie = MiseAJour.SauvegarderAvantMiseAJour(_p.Emplacements, "0.1.2")!;

        var ailleurs = new Emplacements(copie, Path.Combine(copie, "Dépôt"));
        using var contexte = ContexteCockpit.Ouvrir(ailleurs, _p.Cle, _p.Horloge);

        Assert.Equal("Fondation Hans Wilsdorf", Assert.Single(contexte.Entrepot.Lister<Cockpit.Domain.Projets.Client>()).Nom);
        _p.Ouvrir();   // pour que la fermeture du test reste valide
    }
}
