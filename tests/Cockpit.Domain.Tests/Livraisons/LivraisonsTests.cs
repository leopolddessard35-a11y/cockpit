using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Livraisons;
using Cockpit.Domain.Projets;
using Cockpit.Domain.Sante;

namespace Cockpit.Domain.Tests.Livraisons;

/// <summary>Règle de l'utilisateur : « livraison » ou « à livrer » implique un PV ; PV signé, on prévient la collègue qui facture.</summary>
public class LivraisonsTests
{
    private static readonly DateOnly Aujourdhui = new(2026, 12, 2);   // mercredi
    private static readonly Guid Projet = Guid.NewGuid();

    private static Jalon J(string libelle, string date = "2026-12-01", TypeEcheance type = TypeEcheance.Jalon) =>
        new() { ProjetId = Projet, Libelle = libelle, Date = DateOnly.Parse(date), Type = type };

    [Theory]
    [InlineData("Livraison lot 2", true)]
    [InlineData("Livraison de la reprise des contrats (lot 2)", true)]
    [InlineData("LIVRAISON DEV", true)]
    [InlineData("Version 1.3 à livrer", true)]
    [InlineData("Version 1.3 a livrer en recette", true)]
    [InlineData("Livrer le correctif", true)]
    [InlineData("COPIL trimestriel", false)]
    [InlineData("Formation des administrateurs", false)]
    [InlineData("Livré en recette", false)]                 // déjà fait : ce n'est plus une livraison à venir
    [InlineData("PV de recette AMS 2026-2", false)]         // c'est le PV lui-même
    [InlineData("Procès-verbal de livraison", false)]
    public void Reconnait_une_livraison_a_son_libelle(string libelle, bool attendu)
    {
        Assert.Equal(attendu, Livrables.EstLivrable(J(libelle)));
    }

    [Fact]
    public void Une_MEP_est_toujours_une_livraison_meme_sans_le_mot()
    {
        Assert.True(Livrables.EstLivrable(J("MEP du correctif « édition des conventions »", type: TypeEcheance.Livraison)));
        Assert.False(Livrables.EstLivrable(J("MEP du correctif")));   // typé jalon et sans le mot : pas deviné
    }

    [Theory]
    [InlineData("Livraison en recette du lot 2", TypeEcheance.Jalon, TypePv.Recette)]
    [InlineData("Recette du lot d'évolutions", TypeEcheance.Livraison, TypePv.Recette)]
    [InlineData("MEP PIFI – lot 2026-2", TypeEcheance.Livraison, TypePv.Mep)]
    [InlineData("Livraison en production", TypeEcheance.Jalon, TypePv.Mep)]
    [InlineData("Mise en production 2027-1", TypeEcheance.Jalon, TypePv.Mep)]
    [InlineData("Livraison lot 2", TypeEcheance.Jalon, TypePv.Recette)]   // sans indice : livré au client pour acceptation
    public void Deduit_le_type_de_pv_du_libelle(string libelle, TypeEcheance type, TypePv attendu)
    {
        Assert.Equal(attendu, Livrables.TypeDePv(J(libelle, type: type)));
    }

    [Fact]
    public void Le_choix_de_l_utilisateur_l_emporte_sur_le_libelle()
    {
        Assert.Equal(TypePv.Mep, Livrables.TypeDePv(J("Livraison en recette") with { TypePv = TypePv.Mep }));
    }

    [Fact]
    public void Suit_une_livraison_de_la_date_prevue_jusqu_a_la_facturation()
    {
        var j = J("Livraison lot 2", "2026-12-04");
        Assert.Equal(EtatLivraison.AVenir, Livrables.Etat(j, Aujourdhui));

        j = j with { Date = new DateOnly(2026, 12, 1) };
        Assert.Equal(EtatLivraison.PvAEmettre, Livrables.Etat(j, Aujourdhui));

        j = j with { PvEnvoyeLe = new DateOnly(2026, 12, 2) };
        Assert.Equal(EtatLivraison.PvAttendu, Livrables.Etat(j, Aujourdhui));

        j = j with { PvSigneLe = new DateOnly(2026, 12, 2) };
        Assert.Equal(EtatLivraison.FacturationADemander, Livrables.Etat(j, Aujourdhui));

        j = j with { FacturationDemandeeLe = Aujourdhui };
        Assert.Equal(EtatLivraison.Terminee, Livrables.Etat(j, Aujourdhui));
    }

    [Fact]
    public void Une_livraison_marquee_atteinte_appelle_le_pv_meme_avant_sa_date()
    {
        Assert.Equal(EtatLivraison.PvAEmettre, Livrables.Etat(J("Livraison lot 3", "2026-12-20") with { Atteint = true }, Aujourdhui));
    }

    [Fact]
    public void Une_livraison_non_facturable_s_arrete_au_pv_signe()
    {
        var j = J("Livraison lot 2") with { PvSigneLe = Aujourdhui, Facturable = false };

        Assert.Equal(EtatLivraison.Terminee, Livrables.Etat(j, Aujourdhui));
    }

    [Fact]
    public void Une_exception_sans_pv_ne_declenche_aucun_rappel()
    {
        var j = J("Livraison lot 2") with { SansPv = true };

        Assert.Equal(EtatLivraison.NonConcernee, Livrables.Etat(j, Aujourdhui));
        Assert.Empty(SuiviLivraisons.Rappels([j], Aujourdhui, new CalendrierTravail(), "Julie"));
    }

    [Fact]
    public void Rappelle_de_prevenir_la_collegue_qui_facture_une_fois_le_pv_signe()
    {
        var signe = J("Livraison lot 2") with { PvSigneLe = new DateOnly(2026, 11, 27) };

        var rappel = Assert.Single(SuiviLivraisons.Rappels([signe], Aujourdhui, new CalendrierTravail(), "Julie"));

        Assert.Equal(EtatLivraison.FacturationADemander, rappel.Etat);
        Assert.Equal("PV de recette signé le 27/11 : dire à Julie de facturer « Livraison lot 2 ».", rappel.Message);
        Assert.Equal(3, rappel.JoursOuvres);   // 27/11 → 02/12 : lundi, mardi, mercredi
    }

    [Fact]
    public void Sans_nom_de_collegue_le_rappel_parle_de_la_facturation()
    {
        var signe = J("MEP lot 2", type: TypeEcheance.Livraison) with { PvSigneLe = Aujourdhui };

        var rappel = Assert.Single(SuiviLivraisons.Rappels([signe], Aujourdhui, new CalendrierTravail(), ""));

        Assert.Equal("PV de MEP signé le 02/12 : dire à la facturation de facturer « MEP lot 2 ».", rappel.Message);
    }

    [Fact]
    public void Rappelle_d_emettre_le_pv_d_une_livraison_faite_et_classe_le_plus_ancien_d_abord()
    {
        var recent = J("Livraison lot 3", "2026-12-01");
        var ancien = J("Livraison lot 1", "2026-11-18");
        var avenir = J("Livraison lot 4", "2026-12-10");
        var enAttente = J("Livraison lot 2", "2026-11-20") with { PvEnvoyeLe = new DateOnly(2026, 11, 21) };

        var rappels = SuiviLivraisons.Rappels([recent, avenir, ancien, enAttente], Aujourdhui, new CalendrierTravail(), "Julie");

        Assert.Equal(["Livraison lot 1", "Livraison lot 3"], rappels.Select(r => r.Libelle));   // lot 4 à venir, lot 2 attend le client (c'est une attente)
        Assert.StartsWith("PV de recette à émettre pour « Livraison lot 1 », livré le 18/11.", rappels[0].Message, StringComparison.Ordinal);
    }
}
