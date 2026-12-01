using Cockpit.Domain.Import;

namespace Cockpit.Domain.Tests.Import;

/// <summary>Texte copié d'une conversation Teams, découpé par message (CDC §14).</summary>
public class DecoupageTeamsTests
{
    private static readonly DateOnly Reference = new(2026, 12, 1);

    [Fact]
    public void Decoupe_le_format_entre_crochets()
    {
        const string texte = """
            [30/11 10:42] Hélène Brun
            Bonjour, pouvez-vous chiffrer la DC-07 ?
            Merci
            [30/11 11:05] Léopold Dessard
            Je regarde ça aujourd'hui.
            """;

        var messages = DecoupageTeams.Decouper(texte, Reference);

        Assert.Equal(2, messages.Count);
        Assert.Equal("Hélène Brun", messages[0].Auteur);
        Assert.Equal(new DateTime(2026, 11, 30, 10, 42, 0), messages[0].Horodatage);
        Assert.Equal("Bonjour, pouvez-vous chiffrer la DC-07 ?\nMerci", messages[0].Texte);
        Assert.Equal("Je regarde ça aujourd'hui.", messages[1].Texte);
    }

    [Fact]
    public void Decoupe_le_format_nom_puis_heure()
    {
        const string texte = """
            Marc Teyssier   09:12
            Le compte rendu est validé.
            Léopold Dessard   09:15
            Merci !
            """;

        var messages = DecoupageTeams.Decouper(texte, Reference);

        Assert.Equal(["Marc Teyssier", "Léopold Dessard"], messages.Select(m => m.Auteur));
        Assert.Equal(new DateTime(2026, 12, 1, 9, 12, 0), messages[0].Horodatage);
    }

    [Fact]
    public void Garde_un_seul_bloc_quand_le_format_est_inconnu()
    {
        var message = Assert.Single(DecoupageTeams.Decouper("Simple note sans auteur.\nDeuxième ligne.", Reference));

        Assert.Null(message.Auteur);
        Assert.Equal("Simple note sans auteur.\nDeuxième ligne.", message.Texte);
    }
}
