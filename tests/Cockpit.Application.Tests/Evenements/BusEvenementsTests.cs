using Cockpit.Application.Evenements;

namespace Cockpit.Application.Tests.Evenements;

/// <summary>Bus d'événements interne (CDC §8).</summary>
public class BusEvenementsTests
{
    [Fact]
    public void Previent_les_abonnes_jusqu_au_desabonnement()
    {
        var bus = new BusEvenements();
        var recus = new List<EvenementCockpit>();
        var abonnement = bus.Abonner(recus.Add);

        bus.Publier(new ImportTermine(Guid.NewGuid(), 12, 3));
        abonnement.Dispose();
        bus.Publier(new ImportAnnule(Guid.NewGuid()));

        Assert.IsType<ImportTermine>(Assert.Single(recus));
    }

    [Fact]
    public void Continue_de_prevenir_les_autres_abonnes_si_l_un_echoue()
    {
        var bus = new BusEvenements();
        var erreurs = new List<Exception>();
        var recus = 0;
        bus.SurErreur = erreurs.Add;
        bus.Abonner(_ => throw new InvalidOperationException("vue en panne"));
        bus.Abonner(_ => recus++);

        bus.Publier(new ElementTraite(Guid.NewGuid()));

        Assert.Equal(1, recus);
        Assert.Single(erreurs);
    }
}
