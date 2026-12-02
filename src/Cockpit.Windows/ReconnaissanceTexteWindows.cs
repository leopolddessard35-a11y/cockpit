using Cockpit.Application.Ports;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Cockpit.Windows;

/// <summary>
/// OCR local des captures d'écran avec <c>Windows.Media.Ocr</c> : l'image ne quitte jamais le poste (CDC §3).
/// Utilise le français, sinon les langues du profil Windows.
/// </summary>
public sealed class ReconnaissanceTexteWindows : IReconnaissanceTexte
{
    public async Task<string> LireTexteAsync(byte[] image, CancellationToken annulation)
    {
        var moteur = OcrEngine.TryCreateFromLanguage(new Language("fr-FR")) ?? OcrEngine.TryCreateFromUserProfileLanguages()
            ?? throw new InvalidOperationException(
                "La lecture du texte des images n'est pas disponible : aucun pack de langue n'est installé pour la reconnaissance de texte. " +
                "Installer le français dans Paramètres Windows, Heure et langue, Langue et région, puis réessayer.");

        using var flux = new InMemoryRandomAccessStream();
        using (var ecriture = new DataWriter(flux))
        {
            ecriture.WriteBytes(image);
            await ecriture.StoreAsync().AsTask(annulation).ConfigureAwait(false);
            ecriture.DetachStream();
        }

        flux.Seek(0);
        BitmapDecoder decodeur;
        try
        {
            decodeur = await BitmapDecoder.CreateAsync(flux).AsTask(annulation).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new InvalidOperationException("Cette image n'a pas pu être lue. Vérifier qu'il s'agit bien d'une capture PNG ou JPEG, puis réessayer.", e);
        }

        using var bitmap = await decodeur.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied).AsTask(annulation).ConfigureAwait(false);
        var resultat = await moteur.RecognizeAsync(bitmap).AsTask(annulation).ConfigureAwait(false);
        return resultat.Text.Trim();
    }
}
