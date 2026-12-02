using System.IO;
using System.Windows;
using Cockpit.Hote;
using Cockpit.Hote.Pont;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Cockpit.Windows;

/// <summary>
/// Fenêtre unique : un WebView2 qui affiche l'interface locale (dossier <c>ui</c> à côté de l'exécutable) et relaie ses
/// messages au répartiteur du pont. Aucun accès réseau : tout ce qui n'est pas l'interface locale est bloqué.
/// </summary>
public partial class MainWindow : Window
{
    private const string Hote = "cockpit.local";
    private readonly WebView2 Vue = new() { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x1B, 0x1A, 0x19) };
    private readonly RepartiteurPont _pont;
    private readonly Emplacements _emplacements;
    private readonly Action<string> _journaliser;
    private readonly bool _verification;

    private const int IdRaccourci = 0x434B;
    private const int WmHotkey = 0x0312;
    private const uint ModControl = 0x0002;
    private const uint ModAlt = 0x0001;
    private const uint ToucheN = 0x4E;

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint modificateurs, uint touche);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    public MainWindow(ContexteCockpit contexte, Emplacements emplacements, Action<string> journaliser, bool verification = false)
    {
        _verification = verification;
        InitializeComponent();
        Racine.Children.Add(Vue);
        _emplacements = emplacements;
        _journaliser = journaliser;
        _pont = new RepartiteurPont(contexte, journaliser, ChoisirArchiveAsync);
        _pont.Evenement += json => Dispatcher.BeginInvoke(() => Vue.CoreWebView2?.PostWebMessageAsJson(json));
        Loaded += async (_, _) => await InitialiserAsync();
        // Rappel d'import de 9 h : vérifié chaque minute, une seule fois par jour ouvré.
        var minuteur = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        minuteur.Tick += async (_, _) =>
        {
            try
            {
                await _pont.VerifierRappelAsync();
            }
            catch (Exception e)
            {
                _journaliser("Rappel : " + e);
            }
        };
        minuteur.Start();

        // Dossier de dépôt surveillé : un passage toutes les 15 secondes (CDC §3).
        var depot = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        depot.Tick += async (_, _) =>
        {
            try
            {
                await _pont.ScannerDepotAsync();
            }
            catch (Exception e)
            {
                _journaliser("Dépôt : " + e);
            }
        };
        depot.Start();

        // Ctrl+Alt+N : saisie rapide depuis n'importe quelle application (CDC §5).
        SourceInitialized += (_, _) =>
        {
            var poignee = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (!RegisterHotKey(poignee, IdRaccourci, ModControl | ModAlt, ToucheN))
            {
                _journaliser("Raccourci Ctrl+Alt+N déjà pris par une autre application : saisie rapide disponible dans la fenêtre seulement.");
                return;
            }

            System.Windows.Interop.HwndSource.FromHwnd(poignee)?.AddHook((nint h, int msg, nint w, nint l, ref bool traite) =>
            {
                if (msg == WmHotkey && w == IdRaccourci)
                {
                    traite = true;
                    if (WindowState == WindowState.Minimized)
                    {
                        WindowState = WindowState.Normal;
                    }

                    Activate();
                    _pont.Emettre("saisie.rapide");
                }

                return nint.Zero;
            });
        };
        Closed += (_, _) =>
        {
            UnregisterHotKey(new System.Windows.Interop.WindowInteropHelper(this).Handle, IdRaccourci);
            _pont.Dispose();
        };
    }

    /// <summary>Sélecteur de fichier de Windows pour une archive Outlook : le chemin choisi est le seul que le pont acceptera de lire.</summary>
    private Task<string?> ChoisirArchiveAsync() => Dispatcher.InvokeAsync<string?>(() =>
    {
        var fenetre = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choisir une archive Outlook",
            Filter = "Archives Outlook (*.pst;*.ost)|*.pst;*.ost",
            CheckFileExists = true,
            Multiselect = false,
        };
        return fenetre.ShowDialog(this) == true ? fenetre.FileName : null;
    }).Task;

    private async Task InitialiserAsync()
    {
        var dossierUi = Path.Combine(AppContext.BaseDirectory, "ui");
        if (!File.Exists(Path.Combine(dossierUi, "index.html")))
        {
            App.Afficher("L'interface de Cockpit est introuvable : le dossier « ui » manque à côté de Cockpit.exe. Réinstaller Cockpit.");
            Close();
            return;
        }

        try
        {
            var environnement = await CoreWebView2Environment.CreateAsync(null, Path.Combine(_emplacements.Racine, "WebView2"),
                new CoreWebView2EnvironmentOptions
                {
                    // Pas de synchronisation, de mise à jour de composants, de traduction ni de service de réputation Microsoft :
                    // l'application ne fait aucun appel réseau non prévu (CDC §9).
                    AdditionalBrowserArguments = "--disable-background-networking --disable-sync --disable-component-update --no-pings --disable-domain-reliability " +
                        "--disable-features=msSmartScreenProtection,Translate,OptimizationHints,msEdgeShoppingUI,msEdgeSidebar",
                    Language = "fr-FR",
                });
            await Vue.EnsureCoreWebView2Async(environnement);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            App.Afficher("Le composant Microsoft Edge WebView2 n'est pas installé sur ce PC. Le demander au support informatique (« Microsoft Edge WebView2 Runtime, Evergreen »), puis relancer Cockpit.");
            Close();
            return;
        }

        var web = Vue.CoreWebView2;
        web.Settings.AreDevToolsEnabled = false;
        web.Settings.AreDefaultContextMenusEnabled = false;
        web.Settings.IsStatusBarEnabled = false;
        web.Settings.IsZoomControlEnabled = false;
        web.Settings.IsGeneralAutofillEnabled = false;
        web.Settings.IsPasswordAutosaveEnabled = false;
        web.Settings.AreBrowserAcceleratorKeysEnabled = false;
        web.SetVirtualHostNameToFolderMapping(Hote, dossierUi, CoreWebView2HostResourceAccessKind.Deny);

        // Seule l'interface locale peut être chargée : toute autre adresse est refusée, requête comprise.
        web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        web.WebResourceRequested += (_, e) =>
        {
            if (!EstLocale(e.Request.Uri))
            {
                e.Response = web.Environment.CreateWebResourceResponse(null, 403, "Refusé", "");
                _journaliser($"Requête réseau refusée : {e.Request.Uri}");
            }
        };
        web.NavigationStarting += (_, e) =>
        {
            if (!EstLocale(e.Uri))
            {
                e.Cancel = true;
            }
        };
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        // Si le moteur d'affichage s'arrête (page trop lourde, mémoire), on le consigne et on recharge l'interface :
        // les données sont dans la base, rien n'est perdu.
        web.ProcessFailed += (_, e) =>
        {
            _journaliser($"Affichage interrompu ({e.ProcessFailedKind}, {e.Reason}) : rechargement de l'interface.");
            Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    web.Reload();
                }
                catch (Exception ex)
                {
                    _journaliser("Rechargement : " + ex);
                }
            });
        };

        web.WebMessageReceived += async (_, e) =>
        {
            var requete = e.WebMessageAsJson;
            var reponse = await Task.Run(() => _pont.TraiterAsync(requete));
            web.PostWebMessageAsJson(reponse);
            if (_verification && requete.Contains("\"instantane\"", StringComparison.Ordinal) && !reponse.Contains("\"erreur\"", StringComparison.Ordinal))
            {
                var demarrage = DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime;
                Terminer(0, $"OK : fenêtre ouverte, interface chargée, base chiffrée lue par le pont, en {demarrage.TotalSeconds:0.0} s depuis le lancement (objectif du cahier des charges : moins de 3 s sur machine courante).");
            }
        };

        if (_verification)
        {
            // Mode de vérification automatique (CI) : succès dès que l'interface a interrogé la base par le pont, échec au bout de 90 s.
            var delai = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(90) };
            delai.Tick += (_, _) => Terminer(1, "ÉCHEC : l'interface n'a pas interrogé la base dans les 90 secondes.");
            delai.Start();
            web.NavigationCompleted += (_, e) =>
            {
                if (!e.IsSuccess)
                {
                    Terminer(1, $"ÉCHEC : l'interface n'a pas pu être chargée ({e.WebErrorStatus}).");
                }
            };
        }

        // Après une mise à jour, l'interface affichée doit être celle du dossier « ui » de cette version, jamais une copie en cache.
        try
        {
            await web.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
        }
        catch (Exception e)
        {
            _journaliser("Cache de l'interface : " + e.Message);
        }

        web.Navigate($"https://{Hote}/index.html?v={App.Version()}");
    }

    private void Terminer(int code, string message)
    {
        try
        {
            File.WriteAllText(Path.Combine(_emplacements.Racine, "verification.txt"), message);
        }
        catch (IOException)
        {
            // Sans effet sur le code de sortie.
        }

        _journaliser(message);
        System.Windows.Application.Current.Shutdown(code);
    }

    private static bool EstLocale(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && (u.Host == Hote || u.Scheme is "data" or "blob" or "about");
}
