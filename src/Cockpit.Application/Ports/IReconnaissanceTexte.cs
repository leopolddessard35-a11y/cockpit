namespace Cockpit.Application.Ports;

/// <summary>
/// OCR local d'une image (CDC §3) : implémenté par l'hôte Windows avec <c>Windows.Media.Ocr</c>.
/// Aucune image ne quitte le poste.
/// </summary>
public interface IReconnaissanceTexte
{
    /// <summary>Texte reconnu, ou chaîne vide si aucun texte n'est lisible.</summary>
    /// <exception cref="InvalidOperationException">OCR indisponible (pack de langue français absent, par exemple), avec un message de reprise.</exception>
    Task<string> LireTexteAsync(byte[] image, CancellationToken annulation);
}
