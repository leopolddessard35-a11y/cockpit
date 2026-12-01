namespace Cockpit.Infrastructure.Stockage;

/// <summary>
/// La base locale n'a pas pu être déchiffrée ou lue (mauvaise clé, fichier endommagé, version inconnue).
/// Le message est destiné à l'utilisateur : clair, sans reproche, avec une action de reprise.
/// </summary>
public sealed class BaseIllisibleException(string message, Exception? cause = null) : Exception(message, cause);
