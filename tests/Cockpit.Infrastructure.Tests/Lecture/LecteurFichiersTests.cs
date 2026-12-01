using System.Text;
using ClosedXML.Excel;
using Cockpit.Application.Ports;
using Cockpit.Domain.Import;
using Cockpit.Infrastructure.Lecture;

namespace Cockpit.Infrastructure.Tests.Lecture;

/// <summary>
/// Lecture locale des fichiers déposés (CDC §3). Les fichiers d'exemple sont fabriqués pendant le test,
/// avec des données fictives.
/// </summary>
public class LecteurFichiersTests
{
    private readonly LecteurFichiers _lecteur = new(new OcrFactice("Test T-14 – Création de commande – Erreur 500"));

    private sealed class OcrFactice(string texte) : IReconnaissanceTexte
    {
        public Task<string> LireTexteAsync(byte[] image, CancellationToken annulation) => Task.FromResult(texte);
    }

    private const string Eml = """
        Message-ID: <dc07-impact@cordier-logistique.example>
        In-Reply-To: <dc07-demande@cabinet-conseil.example>
        References: <dc07-initial@cabinet-conseil.example> <dc07-demande@cabinet-conseil.example>
        Date: Mon, 30 Nov 2026 09:12:00 +0100
        From: =?utf-8?Q?H=C3=A9l=C3=A8ne_Brun?= <helene.brun@cordier-logistique.example>
        To: =?utf-8?Q?L=C3=A9opold?= <leopold@cabinet-conseil.example>
        Cc: Achats <achats@cordier-logistique.example>
        Subject: =?utf-8?Q?TR=3A_Demande_de_changement_DC-07_=E2=80=93_impact_budget?=
        MIME-Version: 1.0
        Content-Type: multipart/mixed; boundary="frontiere"

        --frontiere
        Content-Type: text/plain; charset=utf-8
        Content-Transfer-Encoding: quoted-printable

        Bonjour,

        Nous souhaitons ajouter la gestion des acomptes ; pouvez-vous chiffrer avant=
         le 04/12 ?
        --frontiere
        Content-Type: text/plain; name="besoin.txt"
        Content-Disposition: attachment; filename="besoin.txt"
        Content-Transfer-Encoding: base64

        R2VzdGlvbiBkZXMgYWNvbXB0ZXM=
        --frontiere--
        """;

    private static byte[] Octets(string texte) => Encoding.UTF8.GetBytes(texte.Replace("\r\n", "\n").Replace("\n", "\r\n"));

    [Fact]
    public async Task Lit_un_mail_eml_avec_en_tetes_accents_et_piece_jointe()
    {
        var resultat = await _lecteur.LireAsync("DC-07.eml", Octets(Eml));

        var mail = Assert.Single(resultat.Contenus);
        Assert.Equal(TypeSource.Mail, mail.Source);
        Assert.Equal("dc07-impact@cordier-logistique.example", mail.MessageId);
        Assert.Equal("dc07-demande@cabinet-conseil.example", mail.InReplyTo);
        Assert.Equal(2, mail.References.Count);
        Assert.Equal(new Adresse("Hélène Brun", "helene.brun@cordier-logistique.example"), mail.De);
        Assert.Equal("leopold@cabinet-conseil.example", Assert.Single(mail.A).Email);
        Assert.Single(mail.Cc);
        Assert.Equal("TR: Demande de changement DC-07 – impact budget", mail.Objet);
        Assert.Contains("pouvez-vous chiffrer avant le 04/12 ?", mail.Corps);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 9, 12, 0, TimeSpan.FromHours(1)), mail.Date);
        Assert.False(mail.ReponseAutomatique);

        var jointe = Assert.Single(mail.PiecesJointes);
        Assert.Equal("besoin.txt", jointe.Nom);
        Assert.Equal("Gestion des acomptes", Encoding.UTF8.GetString(resultat.PiecesJointes[jointe.Empreinte]));
        Assert.Equal(Empreinte.DepuisOctets(Octets(Eml)), resultat.EmpreinteOriginal);
    }

    [Fact]
    public async Task Convertit_un_corps_HTML_en_texte()
    {
        const string html = """
            Message-ID: <html@x.example>
            From: a@x.example
            Subject: Retour
            Content-Type: text/html; charset=utf-8

            <html><head><style>p{color:red}</style></head><body><p>Bonjour&nbsp;Léopold,</p><p>Merci de valider l&#39;écran.</p></body></html>
            """;

        var mail = Assert.Single((await _lecteur.LireAsync("retour.eml", Octets(html))).Contenus);

        Assert.Equal("Bonjour Léopold,\nMerci de valider l'écran.", mail.Corps);
    }

    [Fact]
    public async Task Reconnait_une_reponse_automatique_d_absence()
    {
        const string absence = """
            Message-ID: <absent@x.example>
            From: marc@bati-sud.example
            Subject: Réponse automatique : Compte rendu comité 24/11
            Auto-Submitted: auto-replied

            Je suis absent jusqu'au 07/12.
            """;

        Assert.True(Assert.Single((await _lecteur.LireAsync("absence.eml", Octets(absence))).Contenus).ReponseAutomatique);
    }

    [Fact]
    public async Task Lit_un_mail_msg_et_le_reconnait_comme_le_meme_que_le_eml()
    {
        var octets = FabriquerMsg();

        var mail = Assert.Single((await _lecteur.LireAsync("DC-07.msg", octets)).Contenus);
        var eml = Assert.Single((await _lecteur.LireAsync("DC-07.eml", Octets(Eml))).Contenus);

        Assert.Equal("TR: Demande de changement DC-07 – impact budget", mail.Objet);
        Assert.Equal("helene.brun@cordier-logistique.example", mail.De?.Email);
        Assert.Equal("Hélène Brun", mail.De?.Nom);
        Assert.Equal("leopold@cabinet-conseil.example", Assert.Single(mail.A).Email);
        Assert.Contains("pouvez-vous chiffrer", mail.Corps);
        Assert.Equal("besoin.txt", Assert.Single(mail.PiecesJointes).Nom);
        // Déduplication entre formats : même identifiant de message, même empreinte.
        Assert.Equal(Empreinte.Calculer(eml), Empreinte.Calculer(mail));
    }

    private static byte[] FabriquerMsg()
    {
        using var email = new MsgKit.Email(
            new MsgKit.Sender("helene.brun@cordier-logistique.example", "Hélène Brun"),
            "TR: Demande de changement DC-07 – impact budget");
        email.Recipients.AddTo("leopold@cabinet-conseil.example", "Léopold");
        email.InternetMessageId = "<dc07-impact@cordier-logistique.example>";
        email.SentOn = new DateTime(2026, 11, 30, 8, 12, 0, DateTimeKind.Utc);
        email.BodyText = "Bonjour,\n\nNous souhaitons ajouter la gestion des acomptes ; pouvez-vous chiffrer avant le 04/12 ?";
        using var jointe = new MemoryStream(Encoding.UTF8.GetBytes("Gestion des acomptes"));
        email.Attachments.Add(jointe, "besoin.txt");
        using var sortie = new MemoryStream();
        email.Save(sortie);
        return sortie.ToArray();
    }

    [Fact]
    public async Task Lit_une_invitation_ics()
    {
        const string ics = """
            BEGIN:VCALENDAR
            VERSION:2.0
            PRODID:-//Exemple//FR
            BEGIN:VEVENT
            UID:comite-1012@bati-sud.example
            DTSTAMP:20261125T090000Z
            DTSTART:20261210T130000Z
            DTEND:20261210T150000Z
            SUMMARY:Comité de pilotage
            LOCATION:Toulouse
            ORGANIZER;CN=Marc Teyssier:mailto:marc.teyssier@bati-sud.example
            ATTENDEE;CN=Léopold:mailto:leopold@cabinet-conseil.example
            DESCRIPTION:Ordre du jour : planning des équipes
            END:VEVENT
            END:VCALENDAR
            """;

        var reunion = Assert.Single((await _lecteur.LireAsync("comite.ics", Octets(ics))).Contenus);

        Assert.Equal(TypeSource.Calendrier, reunion.Source);
        Assert.Equal("Comité de pilotage", reunion.Objet);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 13, 0, 0, TimeSpan.Zero), reunion.Reunion?.Debut);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero), reunion.Reunion?.Fin);
        Assert.Equal("Toulouse", reunion.Reunion?.Lieu);
        Assert.Equal("marc.teyssier@bati-sud.example", reunion.De?.Email);
        Assert.Equal("leopold@cabinet-conseil.example", Assert.Single(reunion.A).Email);
        Assert.Equal("mid:ics:comite-1012@bati-sud.example", Empreinte.Calculer(reunion));
    }

    [Fact]
    public async Task Lit_un_csv_d_Excel_en_francais_encode_en_Windows_1252()
    {
        var texte = "Ligne budgétaire;Prévu (j);Consommé;Reste à faire\r\nSpécifications;42;44;5\r\n\"Pilotage; recette\";36;37,5;4\r\n";
        var octets = CodePages().GetBytes(texte);

        var contenu = Assert.Single((await _lecteur.LireAsync("budget.csv", octets)).Contenus);

        Assert.Equal(TypeSource.Tableur, contenu.Source);
        Assert.Equal(["Ligne budgétaire", "Prévu (j)", "Consommé", "Reste à faire"], contenu.Tableau!.Colonnes);
        Assert.Equal(2, contenu.Tableau.Lignes.Count);
        Assert.Equal("Pilotage; recette", contenu.Tableau.Lignes[1][0]);
        Assert.Equal(GenreTableau.LignesBudgetaires, InterpretationTableau.Interpreter(contenu.Tableau, new DateOnly(2026, 12, 1)).Genre);
    }

    private static Encoding CodePages()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252);
    }

    [Fact]
    public async Task Lit_la_premiere_feuille_d_un_xlsx()
    {
        using var classeur = new XLWorkbook();
        var feuille = classeur.AddWorksheet("Jalons");
        feuille.Cell(1, 1).Value = "Jalon";
        feuille.Cell(1, 2).Value = "Date";
        feuille.Cell(2, 1).Value = "Comité de pilotage";
        feuille.Cell(2, 2).Value = new DateTime(2026, 12, 10);
        using var flux = new MemoryStream();
        classeur.SaveAs(flux);

        var contenu = Assert.Single((await _lecteur.LireAsync("planning.xlsx", flux.ToArray())).Contenus);
        var interprete = InterpretationTableau.Interpreter(contenu.Tableau!, new DateOnly(2026, 12, 1));

        Assert.Equal(GenreTableau.Jalons, interprete.Genre);
        Assert.Equal(new JalonLu("Comité de pilotage", new DateOnly(2026, 12, 10)), Assert.Single(interprete.Jalons));
    }

    [Fact]
    public async Task Lit_le_texte_d_une_capture_par_OCR_local()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

        var capture = Assert.Single((await _lecteur.LireAsync("Capture_2026-11-30_recette.png", png)).Contenus);

        Assert.Equal(TypeSource.Capture, capture.Source);
        Assert.Equal("Test T-14 – Création de commande – Erreur 500", capture.Corps);
        Assert.Equal(Empreinte.DepuisOctets(png), Empreinte.Calculer(capture));
    }

    [Fact]
    public void Decoupe_un_fil_Teams_colle_en_messages()
    {
        var resultat = LecteurFichiers.LireTexteColle("[30/11 10:42] Hélène Brun\nPouvez-vous chiffrer ?\n[30/11 11:05] Léopold\nOui.", new DateOnly(2026, 12, 1));

        Assert.Equal(2, resultat.Contenus.Count);
        Assert.Equal("Hélène Brun", resultat.Contenus[0].De?.Nom);
        Assert.NotEqual(Empreinte.Calculer(resultat.Contenus[0]), Empreinte.Calculer(resultat.Contenus[1]));
    }

    [Theory]
    [InlineData("notes.docx", "le format .docx n'est pas pris en charge")]
    [InlineData("vide.eml", "le fichier est vide.")]
    public async Task Explique_pourquoi_un_fichier_est_refuse(string nom, string raison)
    {
        byte[] octets = nom == "vide.eml" ? [] : [1, 2, 3];

        var erreur = await Assert.ThrowsAsync<LectureImpossibleException>(() => _lecteur.LireAsync(nom, octets));

        Assert.Contains(raison, erreur.Message);
        Assert.EndsWith("Le fichier est resté intact. Réessayer, ou l'ignorer.", erreur.Message);
    }

    [Fact]
    public async Task Transforme_un_fichier_endommage_en_message_clair()
    {
        var erreur = await Assert.ThrowsAsync<LectureImpossibleException>(() => _lecteur.LireAsync("abime.xlsx", [1, 2, 3, 4]));

        Assert.Equal("« abime.xlsx » n'a pas pu être lu : son contenu est endommagé ou d'un format inattendu. Le fichier est resté intact. Réessayer, ou l'ignorer.", erreur.Message);
    }
}
