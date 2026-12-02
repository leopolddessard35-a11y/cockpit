using System.Security.Cryptography;
using System.Text;
using Cockpit.Hote.Cle;

namespace Cockpit.Windows;

/// <summary>
/// Protège la clé de la base avec DPAPI, pour le compte Windows courant : la clé n'est lisible que par cet
/// utilisateur, sur ce poste, sans mot de passe à saisir (CDC §9).
/// </summary>
public sealed class ProtecteurDpapi : IProtecteurSecret
{
    private static readonly byte[] Entropie = Encoding.UTF8.GetBytes("Cockpit/AidImpact/cle-base/v1");

    public byte[] Proteger(byte[] secret) => ProtectedData.Protect(secret, Entropie, DataProtectionScope.CurrentUser);

    public byte[] Deproteger(byte[] secretProtege) => ProtectedData.Unprotect(secretProtege, Entropie, DataProtectionScope.CurrentUser);
}
