using Cockpit.Domain.Recette;

namespace Cockpit.Domain.Tests.Recette;

/// <summary>Cycle de vie des tests et jauge de préparation (CDC §5, phase 2).</summary>
public class RecetteTests
{
    private static TestRecette T(StatutTest s) => new() { ProjetId = Guid.NewGuid(), Titre = "t", Statut = s };

    [Theory]
    [InlineData(StatutTest.APreparer, StatutTest.Pret)]
    [InlineData(StatutTest.Pret, StatutTest.EnCours)]
    [InlineData(StatutTest.EnCours, StatutTest.Ok)]
    [InlineData(StatutTest.EnCours, StatutTest.Ko)]
    [InlineData(StatutTest.Ko, StatutTest.Revalidation)]
    [InlineData(StatutTest.Revalidation, StatutTest.Ok)]
    [InlineData(StatutTest.Revalidation, StatutTest.Ko)]
    [InlineData(StatutTest.Ok, StatutTest.EnCours)]
    public void Autorise_le_cycle_de_vie_normal(StatutTest de, StatutTest vers)
    {
        Assert.True(CycleTest.Autorisee(de, vers));
    }

    [Theory]
    [InlineData(StatutTest.APreparer, StatutTest.Ok)]
    [InlineData(StatutTest.APreparer, StatutTest.Ko)]
    [InlineData(StatutTest.Pret, StatutTest.Ok)]
    [InlineData(StatutTest.Ko, StatutTest.Ok)]
    [InlineData(StatutTest.Ko, StatutTest.EnCours)]
    [InlineData(StatutTest.Ok, StatutTest.Ko)]
    [InlineData(StatutTest.Ok, StatutTest.Revalidation)]
    [InlineData(StatutTest.Revalidation, StatutTest.EnCours)]
    public void Refuse_les_raccourcis_et_dit_quoi_faire(StatutTest de, StatutTest vers)
    {
        Assert.False(CycleTest.Autorisee(de, vers));
        Assert.False(string.IsNullOrWhiteSpace(CycleTest.Refus(de, vers)));
    }

    [Fact]
    public void Un_test_ko_ne_redevient_pas_ok_sans_correction()
    {
        Assert.Contains("corriger d'abord", CycleTest.Refus(StatutTest.Ko, StatutTest.Ok), StringComparison.Ordinal);
    }

    [Fact]
    public void La_jauge_compte_les_tests_ok_sur_les_tests_prevus()
    {
        var tests = Enumerable.Repeat(T(StatutTest.Ok), 14).Concat(Enumerable.Repeat(T(StatutTest.Ko), 1)).Concat(Enumerable.Repeat(T(StatutTest.EnCours), 3));

        var p = Preparation.De(tests);

        Assert.Equal(18, p.Prevus);
        Assert.Equal(14, p.Ok);
        Assert.Equal(1, p.Ko);
        Assert.Equal(3, p.NonJoues);
        Assert.Equal("14 sur 18 tests OK", p.Jauge);
        Assert.False(p.SansObstacle);
    }

    [Fact]
    public void Une_livraison_sans_test_ou_avec_tous_les_tests_ok_n_a_pas_d_obstacle()
    {
        Assert.True(Preparation.De([]).SansObstacle);
        Assert.Equal("aucun test prévu", Preparation.De([]).Jauge);
        Assert.True(Preparation.De([T(StatutTest.Ok), T(StatutTest.Ok)]).SansObstacle);
    }

    [Theory]
    [InlineData(StatutTest.Ko)]
    [InlineData(StatutTest.APreparer)]
    [InlineData(StatutTest.Pret)]
    [InlineData(StatutTest.EnCours)]
    [InlineData(StatutTest.Revalidation)]
    public void Un_test_ko_ou_non_joue_bloque_la_livraison(StatutTest statut)
    {
        var obstacle = Preparation.De([T(StatutTest.Ok), T(statut)]).Obstacle("Livraison lot 2");

        Assert.NotNull(obstacle);
        Assert.Contains("ne peut pas être prête", obstacle, StringComparison.Ordinal);
        Assert.Contains("forcer en indiquant un motif", obstacle, StringComparison.Ordinal);
    }

    [Fact]
    public void Le_message_d_obstacle_accorde_et_distingue_ko_et_non_joues()
    {
        var obstacle = Preparation.De([T(StatutTest.Ko), T(StatutTest.Ko), T(StatutTest.Pret)]).Obstacle("Livraison lot 2");

        Assert.Equal("« Livraison lot 2 » ne peut pas être prête : 2 tests KO et 1 test non joué. Corriger et rejouer ces tests, ou forcer en indiquant un motif.", obstacle);
    }
}
