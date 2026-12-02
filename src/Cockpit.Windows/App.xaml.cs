using System.IO;
using System.Windows;
using Cockpit.Hote;
using Cockpit.Hote.Cle;
using Cockpit.Infrastructure.Stockage;

namespace Cockpit.Windows;

public partial class App : System.Windows.Application
{
    private Mutex? _instanceUnique;
    private ContexteCockpit? _contexte;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var emplacements = Emplacements.ParDefaut();
        Directory.CreateDirectory(emplacements.Racine);

        DispatcherUnhandledException += (_, ex) =>
        {
            Journaliser(emplacements, ex.Exception.ToString());
            Afficher("Une erreur imprévue est survenue. Vos données sont intactes. Relancer Cockpit ; si cela se reproduit, joindre le fichier journal.log du dossier %LOCALAPPDATA%\\Cockpit à votre message.");
            ex.Handled = true;
        };

        // Une panne hors du fil de l'interface (import en tâche de fond, par exemple) ne passe pas par le gestionnaire ci-dessus :
        // on la consigne dans journal.log pour pouvoir l'expliquer, sans contenu de mails.
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Journaliser(emplacements, "Arrêt imprévu : " + ex.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, ex) =>
        {
            Journaliser(emplacements, "Tâche en échec : " + ex.Exception);
            ex.SetObserved();
        };

        // Une seule fenêtre par session Windows : deux instances ouvriraient deux fois la même base.
        _instanceUnique = new Mutex(true, $"Cockpit-{Environment.UserName}", out var premiere);
        if (!premiere)
        {
            Afficher("Cockpit est déjà ouvert. Le chercher dans la barre des tâches.");
            Shutdown();
            return;
        }

        var version = Version();
        try
        {
            if (MiseAJour.SauvegarderAvantMiseAJour(emplacements, version) is { } copie)
            {
                Journaliser(emplacements, $"Nouvelle version {version} : copie de sécurité de la base dans {copie}");
            }

            var cle = new GestionnaireCle(emplacements.Racine, new ProtecteurDpapi()).ObtenirOuCreer();
            // Restauration demandée dans Réglages : appliquée ici, avant l'ouverture de la base.
            if (RestaurationEnAttente.AppliquerSiDemandee(emplacements, cle, new Cockpit.Infrastructure.Stockage.HorlogeSysteme()) is { } restauration)
            {
                Journaliser(emplacements, "Restauration : " + restauration);
                Afficher(restauration);
            }

            _contexte = ContexteCockpit.Ouvrir(emplacements, cle, ocr: new ReconnaissanceTexteWindows());
            Array.Clear(cle);
        }
        catch (Exception ex) when (ex is CleIllisibleException or BaseIllisibleException)
        {
            // Message écrit pour l'utilisateur, avec l'action à faire ; rien n'est modifié sur le disque.
            Afficher(ex.Message);
            Shutdown();
            return;
        }

        var verification = e.Args.Contains("--verifier", StringComparer.OrdinalIgnoreCase);
        var fenetre = new MainWindow(_contexte, emplacements, m => Journaliser(emplacements, m), verification) { Title = $"Cockpit {version}" };
        MainWindow = fenetre;
        fenetre.Show();

        // Sauvegarde chiffrée quotidienne, en arrière-plan : un échec est journalisé, jamais bloquant.
        _ = Task.Run(() =>
        {
            try
            {
                _contexte.SauvegarderSiNecessaire();
            }
            catch (Exception ex)
            {
                Journaliser(emplacements, "Sauvegarde : " + ex);
            }
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _contexte?.Dispose();
        _instanceUnique?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Numéro de version du paquet (« 0.1.12 »), sans l'empreinte de compilation.</summary>
    internal static string Version() =>
        (System.Reflection.Assembly.GetExecutingAssembly()
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "0.0.0").Split('+')[0];

    internal static void Afficher(string message) =>
        MessageBox.Show(message, "Cockpit", MessageBoxButton.OK, MessageBoxImage.Information);

    private static void Journaliser(Emplacements emplacements, string message)
    {
        try
        {
            File.AppendAllText(emplacements.Journal, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Le journal ne doit jamais faire tomber l'application.
        }
    }
}
