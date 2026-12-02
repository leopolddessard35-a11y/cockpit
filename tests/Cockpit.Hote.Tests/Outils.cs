using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Cockpit.Application.Ports;
using Cockpit.Hote;
using Cockpit.Hote.Cle;
using Cockpit.Hote.Pont;

namespace Cockpit.Hote.Tests;

/// <summary>Remplace DPAPI dans les tests : « protège » en inversant les octets et refuse ce qu'il n'a pas protégé.</summary>
public sealed class ProtecteurDeTest(byte marque = 0x5A) : IProtecteurSecret
{
    public byte[] Proteger(byte[] secret) => [marque, .. secret.Reverse()];

    public byte[] Deproteger(byte[] secretProtege) =>
        secretProtege.Length > 1 && secretProtege[0] == marque ? [.. secretProtege.Skip(1).Reverse()] : throw new CryptographicException("Autre compte.");
}

public sealed class HorlogeFixe(DateTimeOffset t) : IHorloge
{
    public DateTimeOffset Maintenant { get; set; } = t;
}

/// <summary>Dossier de données temporaire avec une vraie base chiffrée et le répartiteur du pont.</summary>
public sealed class Poste : IDisposable
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1));

    public Poste()
    {
        Dossier = Directory.CreateTempSubdirectory("cockpit-hote-").FullName;
        Emplacements = new Emplacements(Dossier, Path.Combine(Dossier, "Dépôt"));
        Horloge = new HorlogeFixe(T0);
        Cle = new GestionnaireCle(Dossier, new ProtecteurDeTest()).ObtenirOuCreer();
        Ouvrir();
    }

    public string Dossier { get; }
    public Emplacements Emplacements { get; }
    public HorlogeFixe Horloge { get; }
    public byte[] Cle { get; }
    public ContexteCockpit Contexte { get; private set; } = null!;
    public RepartiteurPont Pont { get; private set; } = null!;
    public List<JsonNode> Evenements { get; } = [];
    private int _id;

    public void Ouvrir()
    {
        Contexte = ContexteCockpit.Ouvrir(Emplacements, Cle, Horloge);
        Pont = new RepartiteurPont(Contexte);
        Pont.Evenement += json => Evenements.Add(JsonNode.Parse(json)!);
    }

    public void Fermer()
    {
        Pont.Dispose();
        Contexte.Dispose();
    }

    /// <summary>Appelle le pont comme le fait l'interface et renvoie la réponse décodée.</summary>
    public async Task<JsonObject> Appeler(string methode, object? parametres = null)
    {
        var requete = new JsonObject
        {
            ["id"] = ++_id,
            ["methode"] = methode,
            ["parametres"] = System.Text.Json.JsonSerializer.SerializeToNode(parametres ?? new { }),
        };
        return JsonNode.Parse(await Pont.TraiterAsync(requete.ToJsonString()))!.AsObject();
    }

    public Task<JsonObject> Executer(object commande) => Appeler("executer", new { commande });

    public void Dispose()
    {
        Fermer();
        Directory.Delete(Dossier, recursive: true);
    }
}
