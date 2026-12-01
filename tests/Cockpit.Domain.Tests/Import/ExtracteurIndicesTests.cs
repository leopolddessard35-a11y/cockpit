using Cockpit.Domain.Import;

namespace Cockpit.Domain.Tests.Import;

/// <summary>Analyse locale : dates, montants, demandes explicites, langue (CDC §3).</summary>
public class ExtracteurIndicesTests
{
    private static readonly DateOnly Reference = new(2026, 11, 30);
    private static DateOnly J(string iso) => DateOnly.Parse(iso);

    [Fact]
    public void Repere_une_date_butoir_jour_mois()
    {
        var indices = ExtracteurIndices.Analyser("… merci de confirmer avant le 07/12 la liste des produits du lot 3.", Reference);

        var date = Assert.Single(indices.Dates);
        Assert.Equal(J("2026-12-07"), date.Date);
        Assert.True(date.Butoir);
    }

    [Theory]
    [InlineData("Livraison prévue le 11/12/2026.", "2026-12-11", false)]
    [InlineData("Comité le 10 décembre à 14 h.", "2026-12-10", false)]
    [InlineData("Réponse attendue d'ici le 3 déc.", "2026-12-03", true)]
    [InlineData("Au plus tard le lundi 14 décembre.", "2026-12-14", true)]
    [InlineData("Merci de confirmer avant le 12.", "2026-12-12", true)]
    [InlineData("Point prévu le 8 janvier.", "2027-01-08", false)]
    [InlineData("Livraison le 15/01.", "2027-01-15", false)]
    [InlineData("Démarrage le 1er décembre.", "2026-12-01", false)]
    public void Repere_les_formats_de_date_courants(string texte, string attendu, bool butoir)
    {
        var date = Assert.Single(ExtracteurIndices.Analyser(texte, Reference).Dates);

        Assert.Equal(J(attendu), date.Date);
        Assert.Equal(butoir, date.Butoir);
    }

    [Theory]
    [InlineData("Version 2.3 livrée.")]
    [InlineData("Erreur 500 sur T-14.")]
    [InlineData("Le 31/02 n'existe pas.")]
    public void N_invente_pas_de_date(string texte)
    {
        Assert.Empty(ExtracteurIndices.Analyser(texte, Reference).Dates);
    }

    [Theory]
    [InlineData("Avenant de 12 000 € HT.", 12000, Unite.Euro)]
    [InlineData("Montant : 1 250,50 EUR.", 1250.50, Unite.Euro)]
    [InlineData("Surcoût estimé à 15 k€.", 15000, Unite.Euro)]
    [InlineData("Environ 12 j hors budget.", 12, Unite.Jour)]
    [InlineData("Charge de 3,5 jours-homme.", 3.5, Unite.Jour)]
    public void Repere_les_montants_en_euros_et_en_jours(string texte, double valeur, Unite unite)
    {
        var montant = Assert.Single(ExtracteurIndices.Analyser(texte, Reference).Montants);

        Assert.Equal((decimal)valeur, montant.Valeur);
        Assert.Equal(unite, montant.Unite);
    }

    [Theory]
    [InlineData("Nous souhaitons ajouter la gestion des acomptes ; pouvez-vous chiffrer ?", "pouvez-vous chiffrer ?")]
    [InlineData("Merci de nous transmettre l'export avant le 04/12.", "Merci de nous transmettre l'export avant le 04/12.")]
    [InlineData("Pourriez-vous valider la spécification ?", "Pourriez-vous valider la spécification ?")]
    [InlineData("Je vous remercie de bien vouloir signer l'avenant.", "Je vous remercie de bien vouloir signer l'avenant.")]
    public void Repere_les_demandes_explicites(string texte, string extrait)
    {
        var demande = Assert.Single(ExtracteurIndices.Analyser(texte, Reference).Demandes);

        Assert.Contains(extrait, demande.Phrase);
    }

    [Fact]
    public void Rattache_la_date_butoir_a_la_demande()
    {
        var demande = Assert.Single(ExtracteurIndices.Analyser("Merci de confirmer avant le 07/12 la liste des produits.", Reference).Demandes);

        Assert.Equal(J("2026-12-07"), demande.Butoir);
    }

    [Fact]
    public void Ne_voit_pas_de_demande_dans_un_simple_envoi()
    {
        Assert.Empty(ExtracteurIndices.Analyser("Veuillez trouver ci-joint le compte rendu de l'atelier.", Reference).Demandes);
    }

    [Theory]
    [InlineData("Bonjour, voici le compte rendu de la réunion avec les décisions prises.", "fr")]
    [InlineData("Hello, please find attached the minutes of the meeting and the next steps.", "en")]
    [InlineData("T-14 KO", "inconnue")]
    public void Detecte_la_langue(string texte, string langue)
    {
        Assert.Equal(langue, ExtracteurIndices.Analyser(texte, Reference).Langue);
    }
}
