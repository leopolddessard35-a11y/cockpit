using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cockpit.Application.Import;
using Cockpit.Application.Saisie;
using Cockpit.Application.TableauDeBord;

namespace Cockpit.Application.Tests.TableauDeBord;

/// <summary>
/// Le contrat C# et le contrat TypeScript de l'interface (ui/src/pont/contrat.ts) doivent porter
/// exactement les mêmes champs : ce test échoue dès que l'un évolue sans l'autre.
/// </summary>
public partial class ContratInterfaceTests
{
    private static readonly JsonSerializerOptions CamelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [GeneratedRegex(@"^\s{2}(\w+)\??:", RegexOptions.Multiline)]
    private static partial Regex Champ();

    private static readonly Lazy<string> Contrat = new(() =>
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        while (dossier is not null && !File.Exists(Path.Combine(dossier.FullName, "Cockpit.slnx")))
        {
            dossier = dossier.Parent;
        }

        return File.ReadAllText(Path.Combine(dossier!.FullName, "ui", "src", "pont", "contrat.ts"));
    });

    /// <summary>Champs de premier niveau d'une interface TypeScript (les objets imbriqués sont ignorés).</summary>
    private static HashSet<string> ChampsTs(string nom)
    {
        var texte = Contrat.Value;
        var debut = texte.IndexOf($"export interface {nom} {{", StringComparison.Ordinal);
        Assert.True(debut >= 0, $"Interface {nom} introuvable dans contrat.ts");
        var i = texte.IndexOf('{', debut) + 1;
        var profondeur = 1;
        var corps = new System.Text.StringBuilder();
        for (; profondeur > 0; i++)
        {
            var c = texte[i];
            profondeur += c == '{' ? 1 : c == '}' ? -1 : 0;
            if (profondeur == 1 || (profondeur == 2 && c == '{'))
            {
                corps.Append(c);
            }
            else if (c == '\n')
            {
                corps.Append(c);
            }
        }

        return Champ().Matches(corps.ToString()).Select(m => m.Groups[1].Value).ToHashSet();
    }

    private static HashSet<string> ChampsCs(object exemple) =>
        JsonSerializer.SerializeToNode(exemple, exemple.GetType(), CamelCase)!.AsObject().Select(p => p.Key).ToHashSet();

    private static readonly BudgetVue Budget = new(1, 1, 1, 1, 0, 0, 100, "aucun", null, []);
    private static readonly SanteVue Sante = new("vert", "r", "i");

    [Fact]
    public void Instantane_a_les_memes_champs_des_deux_cotes()
    {
        var instantane = new InstantaneVue("2026-12-01", "hier 17 h", [], [], [], [], [], [], [], [], "2026-11-30");
        Assert.Equal(ChampsTs("Instantane"), ChampsCs(instantane));
    }

    [Fact]
    public void Projet_budget_et_sante_ont_les_memes_champs_des_deux_cotes()
    {
        var projet = new ProjetResumeVue("id", "n", "c", "run", [], Sante, null, Budget, true, "", "", "", "", [], []);
        Assert.Equal(ChampsTs("ProjetResume"), ChampsCs(projet));
        Assert.Equal(ChampsTs("Budget"), ChampsCs(Budget));
        Assert.Equal(ChampsTs("Sante"), ChampsCs(Sante));
        Assert.Equal(ChampsTs("Echange"), ChampsCs(new EchangeVue("", "Reçu", "", "", "", [])));
    }

    [Fact]
    public void Actions_echeances_jalons_relances_et_feries_ont_les_memes_champs()
    {
        Assert.Equal(ChampsTs("Action"), ChampsCs(new ActionVue("", "", null, "Tâche", null, false)));
        Assert.Equal(ChampsTs("EcheanceProche"), ChampsCs(new EcheanceProcheVue("", "", "", "")));
        Assert.Equal(ChampsTs("Jalon"), ChampsCs(new JalonVue("", "", "", "jalon")));
        Assert.Equal(ChampsTs("JourFerie"), ChampsCs(new JourFerieVue("", "")));
        Assert.Equal(ChampsTs("Relance"), ChampsCs(new RelanceVue("", "", "", "", "", 0, "Rappel courtois", 0, new ScoreVue(0, 0, 0, 0), "", "")));
    }

    [Fact]
    public void Recette_a_les_memes_champs_des_deux_cotes()
    {
        Assert.Equal(ChampsTs("TestFiche"), ChampsCs(new TestVue("", "", "", "", "", null, null, "ok", null, null, null, null, [])));
        Assert.Equal(ChampsTs("LivraisonAVenir"), ChampsCs(new LivraisonAVenirVue("", "", "", "", "", "recette", 0, 0, 0, "", null, null, null, false, "")));
        Assert.Equal(ChampsTs("SaisieTest"), ChampsCs(new SaisieTest(null, Guid.Empty, null, "", "", "", "", null, null)));
        Assert.Equal(ChampsTs("SaisieStatutTest"), ChampsCs(new SaisieStatutTest(Guid.Empty, "ok")));
        Assert.Equal(ChampsTs("SaisieLivraisonPrete"), ChampsCs(new SaisieLivraisonPrete(Guid.Empty)));
    }

    [Fact]
    public void Livraison_a_les_memes_champs_des_deux_cotes()
    {
        Assert.Equal(ChampsTs("Livraison"), ChampsCs(new LivraisonVue("", "", "", "facturation", "", "", "", 0, null, "")));
    }

    [Fact]
    public void Apercu_d_archive_outlook_a_les_memes_champs_des_deux_cotes()
    {
        Assert.Equal(ChampsTs("DossierArchive"), ChampsCs(new Cockpit.Infrastructure.Lecture.DossierPst("", "", 0, 0)));
        Assert.Equal(ChampsTs("ApercuArchive"), ChampsCs(new Cockpit.Infrastructure.Lecture.ApercuPst("", 0, 0, [])));
    }

    [Fact]
    public void Initialisation_du_suivi_a_les_memes_champs_des_deux_cotes()
    {
        Assert.Equal(ChampsTs("ProjetSuivi"), ChampsCs(new ProjetSuiviVue("", false, 0, 0, 0)));
        Assert.Equal(ChampsTs("ApercuSuivi"), ChampsCs(new ApercuSuiviVue("", "", [], 0, 0, 0, 0, 0, 0, 0, "")));
        Assert.Equal(ChampsTs("ResultatSuivi"), ChampsCs(new ResultatSuiviVue("", 0, 0, 0)));
    }

    [Fact]
    public void Boite_d_entree_a_les_memes_champs_des_deux_cotes()
    {
        var element = new ElementBoiteVue("", "Mail reçu", "", "", null, "", null, "", [], false, false, "", "", []);
        Assert.Equal(ChampsTs("ElementBoite"), ChampsCs(element));
        Assert.Equal(ChampsTs("VueBoite"), ChampsCs(new VueBoite([], [], 0, 0, 0, 0, 0, 0)));
        Assert.Equal(ChampsTs("ResultatTraitement"), ChampsCs(new ResultatTraitement(Guid.Empty, "", null)).Where(c => c != "elementId").ToHashSet());
    }

    [Fact]
    public void Fiche_projet_et_referentiel_ont_les_memes_champs_des_deux_cotes()
    {
        var resume = new ProjetResumeVue("id", "n", "c", "", [], Sante, null, Budget, true, "", "", "", "", [], []);
        var seuils = new SeuilsVue(85, 100, 5, true);
        Assert.Equal(ChampsTs("Seuils"), ChampsCs(seuils));
        Assert.Equal(ChampsTs("FicheProjet"), ChampsCs(new FicheProjetVue("", "", "", "Libre", "run", ["AMS"], "actif", 0, [], null, seuils, resume, [], [], [], [], [], [])));
        Assert.Equal(ChampsTs("JalonFiche"), ChampsCs(new JalonSaisiVue("", "", "", "jalon", false, null, false, null, null, false, true, null, null, null, null, null, null, "non-concernee", 0, 0, 0, null, null, null)));
        Assert.Equal(ChampsTs("Lot"), ChampsCs(new LotVue("", "", 0, 0, 0, "", null, "signe", null, 0)));
        Assert.Equal(ChampsTs("AvenantFiche"), ChampsCs(new AvenantVue("", "", 0, false, "avenant", null, null, null)));
        Assert.Equal(ChampsTs("TacheFiche"), ChampsCs(new TacheVue("", "", null, "normale", false, null, null, null)));
        Assert.Equal(ChampsTs("ClientFiche"), ChampsCs(new ClientVue("", "", [], 3, 3, 0)));
        Assert.Equal(ChampsTs("RegleFiche"), ChampsCs(new RegleVue("", "expediteur", "", "", "", "")));
        Assert.Equal(ChampsTs("ImportFiche"), ChampsCs(new ImportVue("", "", "", "", false, true)));
        Assert.Equal(ChampsTs("AbsenceFiche"), ChampsCs(new AbsenceVue("", "", "", "conge", false, false, "")));
        Assert.Equal(ChampsTs("Reglages"), ChampsCs(new ReglagesVue("", [], false, false, [], "", "probables", true)));
        Assert.Equal(ChampsTs("ProjetListe"), ChampsCs(new ProjetListeVue("", "", "", "actif", "")));
        Assert.Equal(ChampsTs("Methode"), ChampsCs(new MethodeVue("Libre", true, "")));
        Assert.Equal(ChampsTs("Referentiel"), ChampsCs(new ReferentielVue([], [], [], [], new ReglagesVue("", [], false, false, [], "", "probables", true), [])));
        Assert.Equal(ChampsTs("ResultatRecherche"), ChampsCs(new ResultatRechercheVue("", "", "", "", "", null)));
        Assert.Equal(ChampsTs("ResultatSaisie"), ChampsCs(new ResultatSaisie("")));
    }

    [Fact]
    public void Saisies_ont_les_memes_champs_des_deux_cotes()
    {
        Assert.Equal(ChampsTs("SaisieProjet"), ChampsCs(new SaisieProjet(null, "", Guid.Empty, "Libre", "actif", 0, [], null, 85, 100, 5, true, "run", [])));
        Assert.Equal(ChampsTs("SaisieClient"), ChampsCs(new SaisieClient(null, "", [], 3, 3)));
        Assert.Equal(ChampsTs("SaisieJalon"), ChampsCs(new SaisieJalon(null, Guid.Empty, "", default, "jalon", false, false)));
        Assert.Equal(ChampsTs("SaisieLot"), ChampsCs(new SaisieLot(null, Guid.Empty, "", 0, 0, 0)));
        Assert.Equal(ChampsTs("SaisieAvenant"), ChampsCs(new SaisieAvenant(null, Guid.Empty, "", 1, false)));
        Assert.Equal(ChampsTs("SaisieTache"), ChampsCs(new SaisieTache(null, null, "", null, "normale", false, false)));
        Assert.Equal(ChampsTs("SaisieReglages"), ChampsCs(new SaisieReglages("", [], false, false)));
        Assert.Equal(ChampsTs("SaisieAbsence"), ChampsCs(new SaisieAbsence(null, default, default, "conge", false, false)));
    }
}
