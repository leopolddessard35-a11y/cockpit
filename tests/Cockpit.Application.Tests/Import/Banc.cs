using System.Text;
using Cockpit.Application.Evenements;
using Cockpit.Application.Import;
using Cockpit.Domain.Calendrier;
using Cockpit.Domain.Projets;
using Cockpit.Infrastructure.Lecture;
using Cockpit.Infrastructure.Tests.Outils;

namespace Cockpit.Application.Tests.Import;

/// <summary>Services de la boîte d'entrée branchés sur une vraie base chiffrée, avec deux clients fictifs.</summary>
public sealed class Banc : IDisposable
{
    public const string Moi = "leopold@cabinet-conseil.example";

    public Banc()
    {
        Base = new BaseTemporaire();
        Bus.Abonner(Recus.Add);
        Import = new ServiceImport(Base.Entrepot, Base.Coffre, new LecteurFichiers(), Base.Horloge, Bus, () => new CalendrierTravail());
        Boite = new ServiceBoiteEntree(Base.Entrepot, Base.Horloge, Bus, Import.Reclasser);

        var cordier = new Client { Nom = "Cordier Logistique", Domaines = ["cordier-logistique.example"], Poids = 4 };
        var verdier = new Client { Nom = "Maison Verdier", Domaines = ["maison-verdier.example"] };
        Portail = new Projet { Nom = "Portail Fournisseurs", ClientId = cordier.Id, BudgetInitial = 120, MotsCles = ["DC-07"] };
        Commandes = new Projet { Nom = "Gestion des commandes", ClientId = verdier.Id, BudgetInitial = 130 };
        foreach (var e in new IEntite[] { cordier, verdier, Portail, Commandes })
        {
            Enregistrer(e);
        }

        Base.Entrepot.Enregistrer(new Profil { Nom = "Léopold", Adresses = [Moi] });
    }

    public BaseTemporaire Base { get; }
    public BusEvenements Bus { get; } = new();
    public List<EvenementCockpit> Recus { get; } = [];
    public ServiceImport Import { get; }
    public ServiceBoiteEntree Boite { get; }
    public Projet Portail { get; }
    public Projet Commandes { get; }

    private void Enregistrer(IEntite e)
    {
        switch (e)
        {
            case Client c: Base.Entrepot.Enregistrer(c); break;
            case Projet p: Base.Entrepot.Enregistrer(p); break;
        }
    }

    public Task<CompteRenduImport> ImporterEml(string nom, string eml) =>
        Import.ImporterFichierAsync(nom, Encoding.UTF8.GetBytes(eml.Replace("\r\n", "\n").Replace("\n", "\r\n")));

    public static string Mail(string id, string de, string a, string objet, string corps, string date = "Mon, 30 Nov 2026 09:12:00 +0100", string? inReplyTo = null, string enTetes = "") => $"""
        Message-ID: <{id}>
        {(inReplyTo is null ? "" : $"In-Reply-To: <{inReplyTo}>\n")}Date: {date}
        From: {de}
        To: {a}
        Subject: {objet}
        {enTetes}Content-Type: text/plain; charset=utf-8

        {corps}
        """;

    public void Dispose() => Base.Dispose();
}
