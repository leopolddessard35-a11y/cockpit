using Cockpit.Application.Ports;
using Cockpit.Infrastructure.Lecture;

namespace Cockpit.Infrastructure.Tests;

/// <summary>
/// Lecture des archives Outlook. Aucun .pst n'est versionné (données personnelles, fichiers lourds, impossible à fabriquer ici) :
/// les cas d'erreur sont testés ici, et la lecture de vrais fichiers l'est quand la variable COCKPIT_PST_ECHANTILLONS
/// désigne un dossier d'archives (.pst, .ost) de test.
/// </summary>
public sealed class LecteurPstTests : IDisposable
{
    private readonly string _dossier = Directory.CreateTempSubdirectory("cockpit-pst-").FullName;

    public void Dispose() => Directory.Delete(_dossier, recursive: true);

    [Fact]
    public void Refuse_un_fichier_qui_n_est_pas_une_archive_outlook()
    {
        var erreur = Assert.Throws<LectureImpossibleException>(() => new LecteurPst().Analyser(Path.Combine(_dossier, "mails.zip")));

        Assert.Contains("n'est pas une archive Outlook", erreur.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Explique_quoi_faire_si_l_archive_a_ete_deplacee()
    {
        var erreur = Assert.Throws<LectureImpossibleException>(() => new LecteurPst().Analyser(Path.Combine(_dossier, "absente.pst")));

        Assert.Contains("introuvable", erreur.Message, StringComparison.Ordinal);
        Assert.Contains("choisir de nouveau", erreur.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Signale_une_archive_illisible_sans_la_modifier()
    {
        var chemin = Path.Combine(_dossier, "abimee.pst");
        var octets = new byte[4096];
        Random.Shared.NextBytes(octets);
        File.WriteAllBytes(chemin, octets);

        var erreur = Assert.Throws<LectureImpossibleException>(() => new LecteurPst().Analyser(chemin));

        Assert.Contains("n'est pas une archive Outlook lisible", erreur.Message, StringComparison.Ordinal);
        Assert.Equal(octets, File.ReadAllBytes(chemin));
    }

    [Fact]
    public void Lit_les_dossiers_et_les_mails_de_vraies_archives_en_ecartant_contacts_et_rendez_vous()
    {
        if (Environment.GetEnvironmentVariable("COCKPIT_PST_ECHANTILLONS") is not { Length: > 0 } dossier)
        {
            return;   // pas d'archive de test sur cette machine
        }

        foreach (var archive in Directory.GetFiles(dossier).Where(LecteurPst.EstUneArchive))
        {
            var lecteur = new LecteurPst();
            var apercu = lecteur.Analyser(archive);
            Assert.DoesNotContain(apercu.Dossiers, d => d.Nom.Contains("Contacts", StringComparison.OrdinalIgnoreCase) || d.Nom.Contains("Calendar", StringComparison.OrdinalIgnoreCase));

            var erreurs = new List<string>();
            var messages = lecteur.Lire(archive, apercu.Dossiers.Select(d => d.Chemin).ToHashSet(), null, erreurs).ToList();

            Assert.Empty(erreurs);
            Assert.All(messages, m => Assert.NotNull(m.Contenu.Date));
            Assert.All(messages.Where(m => m.Contenu.De is not null), m => Assert.Contains('@', m.Contenu.De!.Email));   // adresse SMTP, pas « /O=… »
        }
    }
}
