using Cockpit.Application.Ports;
using Cockpit.Domain.Import;
using XstReader;
using XstReader.ElementProperties;

namespace Cockpit.Infrastructure.Lecture;

/// <summary>Un dossier d'une archive Outlook, avec le nombre de messages qu'il contient directement.</summary>
public sealed record DossierPst(string Chemin, string Nom, int Profondeur, int Messages);

/// <summary>Contenu d'une archive : ses dossiers, pour que l'utilisateur choisisse ceux à importer.</summary>
public sealed record ApercuPst(string NomFichier, long Taille, int TotalMessages, IReadOnlyList<DossierPst> Dossiers);

/// <summary>Un message lu dans l'archive, avec les pièces jointes à ranger dans le coffre.</summary>
public sealed record MessagePst(ContenuImporte Contenu, IReadOnlyDictionary<string, byte[]> PiecesJointes);

/// <summary>
/// Lecture 100 % locale d'une archive Outlook (.pst, .ost) : l'archive reste intacte et sur le poste, rien n'est envoyé.
/// L'archive n'est jamais copiée dans le coffre (elle peut peser plusieurs Go) : seuls les messages importés le sont (décision A48).
/// </summary>
public sealed class LecteurPst
{
    /// <summary>Taille maximale d'une pièce jointe conservée ; au-delà, seul son nom est gardé.</summary>
    public const long PieceJointeMax = 20 * 1024 * 1024;

    private static readonly string[] ExtensionsAcceptees = [".pst", ".ost"];

    public static bool EstUneArchive(string chemin) =>
        ExtensionsAcceptees.Contains(Path.GetExtension(chemin), StringComparer.OrdinalIgnoreCase);

    /// <summary>Dossiers de l'archive et nombre de messages de chacun, sans lire les messages.</summary>
    public ApercuPst Analyser(string chemin)
    {
        Verifier(chemin);
        try
        {
            using var archive = new XstFile(chemin);
            var dossiers = new List<DossierPst>();
            Parcourir(archive.RootFolder, "", 0, dossiers);
            return new ApercuPst(Path.GetFileName(chemin), new FileInfo(chemin).Length, dossiers.Sum(d => d.Messages), dossiers);
        }
        catch (Exception e) when (e is not LectureImpossibleException)
        {
            throw Traduire(chemin, e);
        }
    }

    /// <summary>
    /// Messages des dossiers choisis (chemins renvoyés par <see cref="Analyser"/>), du plus récent au plus ancien dans chaque dossier,
    /// à partir de la date donnée. Un message illisible est signalé dans <paramref name="erreurs"/> et ne bloque pas les autres.
    /// </summary>
    public IEnumerable<MessagePst> Lire(string chemin, IReadOnlySet<string> dossiers, DateOnly? depuis, List<string> erreurs, CancellationToken annulation = default)
    {
        Verifier(chemin);
        XstFile archive;
        try
        {
            archive = new XstFile(chemin);
        }
        catch (Exception e)
        {
            throw Traduire(chemin, e);
        }

        using (archive)
        {
            var aLire = new List<(string Chemin, XstFolder Dossier)>();
            Collecter(archive.RootFolder, "", dossiers, aLire);
            var limite = depuis is { } d ? new DateTimeOffset(d.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : (DateTimeOffset?)null;
            foreach (var (cheminDossier, dossier) in aLire)
            {
                IEnumerable<XstMessage> messages;
                try
                {
                    messages = dossier.Messages.ToList();
                }
                catch (Exception e)
                {
                    erreurs.Add($"Le dossier « {cheminDossier} » n'a pas pu être lu : {e.Message}");
                    continue;
                }

                foreach (var message in messages)
                {
                    annulation.ThrowIfCancellationRequested();
                    MessagePst? lu = null;
                    try
                    {
                        lu = Convertir(message, Path.GetFileName(chemin), cheminDossier, limite);
                    }
                    catch (Exception e)
                    {
                        erreurs.Add($"Un message du dossier « {cheminDossier} » n'a pas pu être lu ({e.GetType().Name}) : il est ignoré.");
                    }
                    finally
                    {
                        message.ClearContents();
                    }

                    if (lu is not null)
                    {
                        yield return lu;
                    }
                }
            }
        }
    }

    private static void Verifier(string chemin)
    {
        var nom = Path.GetFileName(chemin);
        if (!EstUneArchive(chemin))
        {
            throw new LectureImpossibleException(nom, "ce n'est pas une archive Outlook (.pst ou .ost).");
        }

        if (!File.Exists(chemin))
        {
            throw new LectureImpossibleException(nom, "le fichier est introuvable. Vérifier qu'il n'a pas été déplacé, puis le choisir de nouveau.");
        }
    }

    private static LectureImpossibleException Traduire(string chemin, Exception e) => new(Path.GetFileName(chemin),
        e is IOException
            ? "il est utilisé par un autre programme, sans doute Outlook. Fermer Outlook ou en faire une copie, puis réessayer."
            : "ce n'est pas une archive Outlook lisible, ou elle est protégée par un mot de passe. Exporter de nouveau les mails depuis Outlook.",
        e);

    private static readonly string[] ClassesHorsCourrier =
        ["IPF.Appointment", "IPF.Contact", "IPF.Task", "IPF.StickyNote", "IPF.Journal", "IPF.Configuration", "IPF.ShortcutFolder", "IPF.RssFeed"];

    /// <summary>
    /// Dossier de courrier : « IPF.Note », « IPF.Imap » (comptes IMAP) ou sans type (racine, dossiers techniques).
    /// Calendrier, contacts, tâches, notes, journal et réglages sont exclus.
    /// </summary>
    private static bool EstDossierDeCourrier(XstFolder dossier)
    {
        var classe = dossier.PropertyValue(PropertyCanonicalName.PidTagContainerClass) as string;
        return string.IsNullOrEmpty(classe) || !ClassesHorsCourrier.Any(c => classe.StartsWith(c, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Message de courrier : « IPM.Note » (et ses variantes), pas un contact, un rendez-vous ou une tâche.</summary>
    private static bool EstUnCourrier(XstMessage message)
    {
        var classe = message.PropertyValue(PropertyCanonicalName.PidTagMessageClass) as string;
        return string.IsNullOrEmpty(classe) || classe.StartsWith("IPM.Note", StringComparison.OrdinalIgnoreCase);
    }

    private static void Parcourir(XstFolder dossier, string parent, int profondeur, List<DossierPst> sortie)
    {
        foreach (var sous in dossier.Folders.Where(EstDossierDeCourrier))
        {
            var chemin = parent.Length == 0 ? sous.DisplayName : $"{parent}/{sous.DisplayName}";
            sortie.Add(new DossierPst(chemin, sous.DisplayName, profondeur, sous.ContentCount));
            Parcourir(sous, chemin, profondeur + 1, sortie);
        }
    }

    private static void Collecter(XstFolder dossier, string parent, IReadOnlySet<string> voulus, List<(string, XstFolder)> sortie)
    {
        foreach (var sous in dossier.Folders.Where(EstDossierDeCourrier))
        {
            var chemin = parent.Length == 0 ? sous.DisplayName : $"{parent}/{sous.DisplayName}";
            if (voulus.Contains(chemin))
            {
                sortie.Add((chemin, sous));
            }

            Collecter(sous, chemin, voulus, sortie);
        }
    }

    /// <summary>En-tête Internet d'un message (« Auto-Submitted: auto-replied »), lu dans les en-têtes de transport.</summary>
    private static string? EnTeteTransport(XstMessage message, string nom)
    {
        var entetes = message.PropertyValue(PropertyCanonicalName.PidTagTransportMessageHeaders) as string;
        return entetes?.Split('\n').FirstOrDefault(l => l.StartsWith(nom + ":", StringComparison.OrdinalIgnoreCase))?[(nom.Length + 1)..].Trim();
    }

    private static MessagePst? Convertir(XstMessage message, string nomArchive, string dossier, DateTimeOffset? limite)
    {
        if (message.IsDraft || !EstUnCourrier(message))
        {
            return null;
        }

        var instant = message.Date ?? message.ReceivedTime ?? message.SubmittedTime;
        DateTimeOffset? date = instant is { } i ? new DateTimeOffset(DateTime.SpecifyKind(i, DateTimeKind.Utc)) : null;
        if (limite is { } l && date is { } d && d < l)
        {
            return null;
        }

        // Exchange range souvent l'expéditeur en adresse interne « /O=… » : on préfère l'adresse SMTP quand l'archive la donne.
        static string Smtp(XstElement e, PropertyCanonicalName propriete)
        {
            var valeur = (e.PropertyValue(propriete) as string)?.Trim() ?? "";
            return valeur.Contains('@', StringComparison.Ordinal) ? valeur : "";
        }

        Adresse Adr(XstRecipient r)
        {
            var adresse = Smtp(r, PropertyCanonicalName.PidTagSmtpAddress);
            if (adresse.Length == 0 && (r.Address ?? "").Contains('@', StringComparison.Ordinal))
            {
                adresse = r.Address!;
            }

            return new Adresse(r.DisplayName ?? "", adresse);
        }

        var ensemble = message.Recipients;
        var expediteurSmtp = Smtp(message, PropertyCanonicalName.PidTagSenderSmtpAddress);
        Adresse? de = ensemble?.Sender is { } sender
            ? Adr(sender) with { Email = expediteurSmtp.Length > 0 ? expediteurSmtp : Adr(sender).Email }
            : !string.IsNullOrWhiteSpace(message.From) ? new Adresse(message.From, expediteurSmtp) : null;
        var pieces = new Dictionary<string, byte[]>();
        var jointes = new List<PieceJointe>();
        foreach (var jointe in message.Attachments?.Where(a => a.IsFile) ?? [])
        {
            var nom = string.IsNullOrWhiteSpace(jointe.LongFileName) ? jointe.FileName ?? "pièce jointe" : jointe.LongFileName;
            if (jointe.Size > 0 && jointe.Size <= PieceJointeMax)
            {
                using var flux = new MemoryStream();
                jointe.SaveToStream(flux);
                var octets = flux.ToArray();
                var empreinte = Empreinte.DepuisOctets(octets);
                pieces[empreinte] = octets;
                jointes.Add(new PieceJointe(nom, octets.Length, empreinte));
            }
        }

        var corps = message.Body?.Text ?? "";
        corps = message.Body?.Format == XstMessageBodyFormat.Html ? HtmlEnTexte.Convertir(corps) : corps.Trim();
        var contenu = new ContenuImporte
        {
            Source = TypeSource.Mail,
            NomFichier = $"{nomArchive} › {dossier}",
            MessageId = string.IsNullOrWhiteSpace(message.InternetMessageId) ? null : message.InternetMessageId,
            InReplyTo = (message.PropertyValue(PropertyCanonicalName.PidTagInReplyToId) as string)?.Trim() is { Length: > 0 } reponse ? reponse : null,
            References = ((message.PropertyValue(PropertyCanonicalName.PidTagInternetReferences) as string) ?? "")
                .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).ToList(),
            De = de,
            A = ensemble?.To?.Select(Adr).ToList() ?? [],
            Cc = ensemble?.Cc?.Select(Adr).ToList() ?? [],
            Date = date,
            Objet = message.Subject ?? "",
            Corps = corps,
            PiecesJointes = jointes,
            ReponseAutomatique = ReponsesAutomatiques.Detecter(message.Subject, nom => EnTeteTransport(message, nom)),
        };
        return new MessagePst(contenu, pieces);
    }
}
