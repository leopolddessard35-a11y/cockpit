using System.Text;
using Cockpit.Application.Ports;
using Cockpit.Domain.Import;
using ExcelDataReader;
using Ical.Net;
using MimeKit;
using MsgStorage = MsgReader.Outlook.Storage;

namespace Cockpit.Infrastructure.Lecture;

/// <summary>
/// Lecture 100 % locale des fichiers déposés (CDC §3) : .eml, .msg, .ics, .csv, .xlsx, .png, .jpg,
/// et texte collé. Aucun appel réseau, aucune modification de l'original.
/// </summary>
public sealed class LecteurFichiers(IReconnaissanceTexte? ocr = null) : ILecteurFichiers
{
    public static readonly IReadOnlySet<string> ExtensionsAcceptees =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".eml", ".msg", ".ics", ".csv", ".xlsx", ".png", ".jpg", ".jpeg", ".docx", ".pdf" };

    static LecteurFichiers() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public async Task<ResultatLecture> LireAsync(string nomFichier, byte[] octets, CancellationToken annulation = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nomFichier);
        ArgumentNullException.ThrowIfNull(octets);
        var extension = Path.GetExtension(nomFichier).ToLowerInvariant();
        if (!ExtensionsAcceptees.Contains(extension))
        {
            throw new LectureImpossibleException(nomFichier,
                $"le format {extension} n'est pas pris en charge (formats acceptés : .msg, .eml, .ics, .png, .jpg, .csv, .xlsx, .docx, .pdf).");
        }

        if (octets.Length == 0)
        {
            throw new LectureImpossibleException(nomFichier, "le fichier est vide.");
        }

        var pieces = new Dictionary<string, byte[]>();
        try
        {
            var contenus = extension switch
            {
                ".eml" => [LireEml(nomFichier, octets, pieces)],
                ".msg" => [LireMsg(nomFichier, octets, pieces)],
                ".ics" => LireIcs(nomFichier, octets),
                ".csv" => [LireCsv(nomFichier, octets)],
                ".xlsx" => [LireXlsx(nomFichier, octets)],
                ".docx" or ".pdf" => [LireDocument(nomFichier, octets, extension)],
                _ => [await LireImageAsync(nomFichier, octets, annulation).ConfigureAwait(false)],
            };
            return new ResultatLecture(nomFichier, Empreinte.DepuisOctets(octets), octets, contenus, pieces);
        }
        catch (LectureImpossibleException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new LectureImpossibleException(nomFichier, "son contenu est endommagé ou d'un format inattendu.", ex);
        }
    }

    /// <summary>Texte collé dans la boîte d'entrée (Ctrl+V) : découpé par message s'il vient de Teams (CDC §14).</summary>
    public ResultatLecture LireTexteColle(string texte, DateOnly aujourdhui)
    {
        if (string.IsNullOrWhiteSpace(texte))
        {
            throw new LectureImpossibleException("Texte collé", "le presse-papiers ne contient pas de texte.");
        }

        var octets = Encoding.UTF8.GetBytes(texte);
        var empreinte = Empreinte.DepuisOctets(octets);
        var contenus = DecoupageTeams.Decouper(texte, aujourdhui).Select((m, i) => new ContenuImporte
        {
            Source = TypeSource.TexteColle,
            NomFichier = "Texte collé",
            De = m.Auteur is null ? null : new Adresse(m.Auteur, ""),
            Date = m.Horodatage is { } h ? new DateTimeOffset(h, TimeZoneInfo.Local.GetUtcOffset(h)) : null,
            Objet = m.Auteur is null ? "Texte collé" : $"Message de {m.Auteur}",
            Corps = m.Texte,
            EmpreinteFichier = Empreinte.DepuisOctets(Encoding.UTF8.GetBytes($"{i}\u001f{m.Auteur}\u001f{m.Horodatage:O}\u001f{m.Texte}")),
        }).ToList();
        return new ResultatLecture("Texte collé", empreinte, octets, contenus, new Dictionary<string, byte[]>());
    }

    private static ContenuImporte LireEml(string nom, byte[] octets, Dictionary<string, byte[]> pieces)
    {
        using var flux = new MemoryStream(octets, writable: false);
        var message = MimeMessage.Load(flux);
        var jointes = new List<PieceJointe>();
        foreach (var partie in message.Attachments.OfType<MimePart>())
        {
            using var donnees = new MemoryStream();
            partie.Content?.DecodeTo(donnees);
            jointes.Add(Ranger(partie.FileName ?? "pièce jointe", donnees.ToArray(), pieces));
        }

        Adresse Convertir(MailboxAddress a) => new(a.Name ?? "", a.Address ?? "");
        return new ContenuImporte
        {
            Source = TypeSource.Mail,
            NomFichier = nom,
            MessageId = message.MessageId,
            InReplyTo = message.InReplyTo,
            References = message.References.ToList(),
            De = message.From.Mailboxes.Select(Convertir).FirstOrDefault(),
            A = message.To.Mailboxes.Select(Convertir).ToList(),
            Cc = message.Cc.Mailboxes.Select(Convertir).ToList(),
            Date = message.Date == DateTimeOffset.MinValue ? null : message.Date,
            Objet = message.Subject ?? "",
            Corps = message.TextBody ?? HtmlEnTexte.Convertir(message.HtmlBody),
            PiecesJointes = jointes,
            ReponseAutomatique = ReponsesAutomatiques.Detecter(message.Subject, n => message.Headers[n]),
        };
    }

    private static ContenuImporte LireMsg(string nom, byte[] octets, Dictionary<string, byte[]> pieces)
    {
        using var flux = new MemoryStream(octets, writable: false);
        using var message = new MsgStorage.Message(flux, FileAccess.Read, leaveStreamOpen: true);
        var jointes = new List<PieceJointe>();
        foreach (var jointe in message.Attachments.OfType<MsgStorage.Attachment>())
        {
            jointes.Add(Ranger(jointe.FileName ?? "pièce jointe", jointe.Data ?? [], pieces));
        }

        var destinataires = message.Recipients ?? [];
        Adresse Convertir(MsgStorage.Recipient r) => new(r.DisplayName ?? "", r.Email ?? "");
        var enTetes = message.Headers;
        string? EnTete(string n) => enTetes?.UnknownHeaders?[n] ?? enTetes?.RawHeaders?[n];
        var corps = message.BodyText;
        return new ContenuImporte
        {
            Source = TypeSource.Mail,
            NomFichier = nom,
            MessageId = enTetes?.MessageId ?? message.Id,
            InReplyTo = enTetes?.InReplyTo?.FirstOrDefault(),
            References = enTetes?.References?.ToList() ?? [],
            De = message.Sender is { } s ? new Adresse(s.DisplayName ?? "", s.Email ?? "") : null,
            A = destinataires.Where(r => r.Type == MsgReader.Outlook.RecipientType.To).Select(Convertir).ToList(),
            Cc = destinataires.Where(r => r.Type == MsgReader.Outlook.RecipientType.Cc).Select(Convertir).ToList(),
            Date = message.SentOn ?? message.ReceivedOn,
            Objet = message.Subject ?? "",
            Corps = string.IsNullOrWhiteSpace(corps) ? HtmlEnTexte.Convertir(message.BodyHtml) : corps.Trim(),
            PiecesJointes = jointes,
            ReponseAutomatique = ReponsesAutomatiques.Detecter(message.Subject, EnTete),
        };
    }

    private static List<ContenuImporte> LireIcs(string nom, byte[] octets)
    {
        var calendrier = Calendar.Load(Encoding.UTF8.GetString(octets))
            ?? throw new LectureImpossibleException(nom, "aucun calendrier n'a été trouvé dans le fichier.");
        var contenus = calendrier.Events.Select(e =>
        {
            DateTimeOffset? Instant(Ical.Net.DataTypes.CalDateTime? d) =>
                d is null ? null : new DateTimeOffset(d.AsUtc, TimeSpan.Zero);
            var debut = Instant(e.DtStart) ?? throw new LectureImpossibleException(nom, "une réunion n'a pas de date de début.");
            return new ContenuImporte
            {
                Source = TypeSource.Calendrier,
                NomFichier = nom,
                MessageId = string.IsNullOrWhiteSpace(e.Uid) ? null : $"ics:{e.Uid}",
                De = e.Organizer?.Value is { } org ? new Adresse(e.Organizer.CommonName ?? "", org.ToString().Replace("mailto:", "", StringComparison.OrdinalIgnoreCase)) : null,
                A = e.Attendees.Select(a => new Adresse(a.CommonName ?? "", a.Value?.ToString().Replace("mailto:", "", StringComparison.OrdinalIgnoreCase) ?? "")).ToList(),
                Date = debut,
                Objet = e.Summary ?? "Réunion",
                Corps = e.Description ?? "",
                Reunion = new Reunion(debut, Instant(e.DtEnd), e.Location),
            };
        }).ToList();
        if (contenus.Count == 0)
        {
            throw new LectureImpossibleException(nom, "le fichier ne contient aucune réunion.");
        }

        return contenus;
    }

    /// <summary>Devis ou PV : texte du Word ou du PDF, lu en local. Un PDF scanné (sans texte) est signalé, jamais deviné.</summary>
    private static ContenuImporte LireDocument(string nom, byte[] octets, string extension)
    {
        var texte = extension == ".docx" ? LecteurDocuments.TexteDocx(octets) : LecteurDocuments.TextePdf(octets);
        if (string.IsNullOrWhiteSpace(texte))
        {
            throw new LectureImpossibleException(nom,
                "aucun texte n'a pu être lu (un PDF scanné est une image). L'enregistrer depuis le logiciel d'origine, ou le déposer comme capture (.png, .jpg) pour lire son texte.");
        }

        return new ContenuImporte
        {
            Source = TypeSource.Document,
            NomFichier = nom,
            Objet = Path.GetFileNameWithoutExtension(nom),
            Corps = texte,
            EmpreinteFichier = Empreinte.DepuisOctets(octets),
        };
    }

    private static ContenuImporte LireCsv(string nom, byte[] octets)
    {
        var texte = DecoderTexte(octets);
        var tableau = Csv.Lire(texte);
        return ContenuTableur(nom, octets, tableau);
    }

    private static ContenuImporte LireXlsx(string nom, byte[] octets)
    {
        using var flux = new MemoryStream(octets, writable: false);
        using var lecteur = ExcelReaderFactory.CreateOpenXmlReader(flux);
        var lignes = new List<IReadOnlyList<string>>();
        while (lecteur.Read())
        {
            var ligne = new string[lecteur.FieldCount];
            for (var i = 0; i < lecteur.FieldCount; i++)
            {
                ligne[i] = lecteur.GetValue(i) switch
                {
                    null => "",
                    DateTime d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
                    var v => v.ToString() ?? "",
                };
            }

            lignes.Add(ligne);
        }

        if (lignes.Count == 0)
        {
            throw new LectureImpossibleException(nom, "la première feuille est vide.");
        }

        return ContenuTableur(nom, octets, new Tableau(lignes[0], lignes.Skip(1).ToList()));
    }

    private static ContenuImporte ContenuTableur(string nom, byte[] octets, Tableau tableau) => new()
    {
        Source = TypeSource.Tableur,
        NomFichier = nom,
        Objet = nom,
        Corps = $"Colonnes repérées : {string.Join(", ", tableau.Colonnes)}.",
        Tableau = tableau,
        EmpreinteFichier = Empreinte.DepuisOctets(octets),
    };

    private async Task<ContenuImporte> LireImageAsync(string nom, byte[] octets, CancellationToken annulation)
    {
        var texte = ocr is null ? "" : await ocr.LireTexteAsync(octets, annulation).ConfigureAwait(false);
        return new ContenuImporte
        {
            Source = TypeSource.Capture,
            NomFichier = nom,
            Objet = nom,
            Corps = texte,
            EmpreinteFichier = Empreinte.DepuisOctets(octets),
        };
    }

    private static PieceJointe Ranger(string nom, byte[] donnees, Dictionary<string, byte[]> pieces)
    {
        var empreinte = Empreinte.DepuisOctets(donnees);
        pieces.TryAdd(empreinte, donnees);
        return new PieceJointe(nom, donnees.LongLength, empreinte);
    }

    /// <summary>UTF-8 (avec ou sans BOM), sinon Windows-1252, encodage des CSV d'Excel en français.</summary>
    internal static string DecoderTexte(byte[] octets)
    {
        if (octets.Length >= 3 && octets[0] == 0xEF && octets[1] == 0xBB && octets[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(octets, 3, octets.Length - 3);
        }

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(octets);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1252).GetString(octets);
        }
    }
}
