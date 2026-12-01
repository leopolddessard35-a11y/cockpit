using System.Security.Cryptography;
using Cockpit.Application.Ports;
using Cockpit.Domain.Journal;
using Cockpit.Infrastructure.Stockage;

namespace Cockpit.Infrastructure.Tests.Outils;

/// <summary>Horloge réglable pour les tests.</summary>
public sealed class HorlogeReglable(DateTimeOffset depart) : IHorloge
{
    public DateTimeOffset Maintenant { get; set; } = depart;

    public void Avancer(TimeSpan duree) => Maintenant += duree;
}

/// <summary>Base chiffrée, entrepôt et coffre dans un dossier temporaire, supprimé à la fin du test.</summary>
public sealed class BaseTemporaire : IDisposable
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1));

    public BaseTemporaire()
    {
        Dossier = Directory.CreateTempSubdirectory("cockpit-tests-").FullName;
        Cle = RandomNumberGenerator.GetBytes(32);
        Horloge = new HorlogeReglable(T0);
        Base = BaseLocale.Ouvrir(CheminBase, Cle);
        Entrepot = new EntrepotSqlite(Base, new HorlogeHybride("poste-test", () => Horloge.Maintenant), Horloge);
        Coffre = new CoffreFichiers(Path.Combine(Dossier, "coffre"), Cle);
    }

    public string Dossier { get; }
    public byte[] Cle { get; }
    public string CheminBase => Path.Combine(Dossier, "cockpit.db");
    public HorlogeReglable Horloge { get; }
    public BaseLocale Base { get; private set; }
    public EntrepotSqlite Entrepot { get; private set; }
    public CoffreFichiers Coffre { get; }

    /// <summary>Ferme puis rouvre la base, pour vérifier que les données sont bien sur le disque.</summary>
    public void Rouvrir()
    {
        Base.Dispose();
        Base = BaseLocale.Ouvrir(CheminBase, Cle);
        Entrepot = new EntrepotSqlite(Base, new HorlogeHybride("poste-test", () => Horloge.Maintenant), Horloge);
    }

    public void Dispose()
    {
        Base.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(Dossier, recursive: true);
    }
}
