using Cockpit.Domain.Journal;

namespace Cockpit.Domain.Tests.Journal;

/// <summary>
/// Horloge du journal d'opérations (CDC §8, §9) : strictement croissante sur un appareil,
/// même si l'heure système recule, et ordonnable entre appareils.
/// </summary>
public class HorlogeHybrideTests
{
    private sealed class HeureReglable(DateTimeOffset depart)
    {
        public DateTimeOffset Valeur { get; set; } = depart;
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Produit_des_horodatages_strictement_croissants_a_heure_figee()
    {
        var heure = new HeureReglable(T0);
        var horloge = new HorlogeHybride("poste-a", () => heure.Valeur);

        var a = horloge.Tic();
        var b = horloge.Tic();
        var c = horloge.Tic();

        Assert.True(a < b && b < c);
        Assert.Equal(a.Physique, c.Physique);
        Assert.Equal(2, c.Compteur);
    }

    [Fact]
    public void Reste_croissante_si_l_heure_systeme_recule()
    {
        var heure = new HeureReglable(T0);
        var horloge = new HorlogeHybride("poste-a", () => heure.Valeur);
        var avant = horloge.Tic();

        heure.Valeur = T0.AddMinutes(-10);
        var apres = horloge.Tic();

        Assert.True(apres > avant);
    }

    [Fact]
    public void Repart_a_zero_quand_l_heure_avance()
    {
        var heure = new HeureReglable(T0);
        var horloge = new HorlogeHybride("poste-a", () => heure.Valeur);
        horloge.Tic();
        horloge.Tic();

        heure.Valeur = T0.AddSeconds(1);
        var suivant = horloge.Tic();

        Assert.Equal(0, suivant.Compteur);
        Assert.Equal(T0.AddSeconds(1).ToUnixTimeMilliseconds(), suivant.Physique);
    }

    [Fact]
    public void Se_place_apres_un_horodatage_recu_d_un_autre_appareil()
    {
        var heure = new HeureReglable(T0);
        var horloge = new HorlogeHybride("poste-a", () => heure.Valeur);
        var distant = new Horodatage(T0.AddMinutes(5).ToUnixTimeMilliseconds(), 3, "poste-b");

        horloge.Recevoir(distant);
        var local = horloge.Tic();

        Assert.True(local > distant);
    }

    [Fact]
    public void Departage_deux_appareils_au_meme_instant_par_leur_nom()
    {
        var a = new Horodatage(1000, 0, "poste-a");
        var b = new Horodatage(1000, 0, "poste-b");

        Assert.True(a < b);
    }

    [Fact]
    public void S_ecrit_et_se_relit_sous_forme_triable()
    {
        var horodatage = new Horodatage(1_764_579_600_000, 42, "poste-a");

        var texte = horodatage.ToString();

        Assert.Equal("001764579600000-00042-poste-a", texte);
        Assert.Equal(horodatage, Horodatage.Lire(texte));
        Assert.True(string.CompareOrdinal(new Horodatage(999, 0, "x").ToString(), texte) < 0);
    }

    [Fact]
    public void Refuse_un_nom_d_appareil_vide()
    {
        Assert.Throws<ArgumentException>(() => new HorlogeHybride(" ", () => T0));
    }
}
