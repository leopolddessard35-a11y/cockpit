namespace Cockpit.Hote;

/// <summary>
/// Macro Outlook (décision A58) : chaque mail reçu ou envoyé est enregistré dans le dossier de dépôt de Cockpit, qui le trie.
/// Tout reste sur le PC : la macro n'ouvre aucune connexion ; Cockpit ne lit que ce dossier.
/// </summary>
public static class MacroOutlook
{
    public const string NomFichier = "CockpitOutlook.bas.txt";

    /// <summary>Code VBA à coller dans « ThisOutlookSession » (Alt+F11). Le dossier de dépôt est déduit de %USERPROFILE%, sans chemin figé.</summary>
    public const string Texte = """
        ' === Cockpit : envoi des mails reçus et envoyés vers le dossier de dépôt de Cockpit ===
        ' À coller dans ThisOutlookSession (Alt+F11, Projet, Microsoft Outlook Objects, ThisOutlookSession), puis enregistrer et relancer Outlook.
        Option Explicit

        Private WithEvents EnvoyesItems As Outlook.Items

        Private Function RacineCockpit() As String
            RacineCockpit = Environ("USERPROFILE") & "\Cockpit\"
        End Function

        ' %USERPROFILE%\Cockpit\Dépôt : les accents sont écrits en code pour ne pas dépendre de l'encodage du collage.
        Private Function DossierDepot() As String
            DossierDepot = RacineCockpit() & "D" & ChrW(233) & "p" & ChrW(244) & "t\"
        End Function

        Private Sub Application_Startup()
            On Error Resume Next
            Set EnvoyesItems = Application.Session.GetDefaultFolder(olFolderSentMail).Items
        End Sub

        ' Mail reçu
        Private Sub Application_NewMailEx(ByVal EntryIDCollection As String)
            Dim ids() As String, i As Long
            On Error Resume Next
            ids = Split(EntryIDCollection, ",")
            For i = LBound(ids) To UBound(ids)
                Deposer Application.Session.GetItemFromID(ids(i))
            Next i
        End Sub

        ' Mail envoyé
        Private Sub EnvoyesItems_ItemAdd(ByVal Item As Object)
            Deposer Item
        End Sub

        Private Sub Deposer(ByVal Item As Object)
            Dim nom As String
            On Error Resume Next
            If Item Is Nothing Then Exit Sub
            If TypeName(Item) <> "MailItem" Then Exit Sub
            MkDir RacineCockpit()
            MkDir DossierDepot()
            nom = DossierDepot() & Format(Now, "yyyymmdd-hhnnss") & "-" & Right(Item.EntryID, 16)
            Item.SaveAs nom & ".part", olMSGUnicode
            Name nom & ".part" As nom & ".msg"
        End Sub

        ' À lancer à la main (Alt+F8) pour envoyer à Cockpit les mails du mois dernier et du mois en cours déjà présents dans Outlook.
        ' Les mails déjà connus de Cockpit sont reconnus et ne sont jamais créés deux fois.
        Public Sub CockpitRattraper()
            Dim limite As Date, n As Long, racine As Outlook.Folder, f As Outlook.Folder
            limite = DateSerial(Year(Date), Month(Date) - 1, 1)
            Set racine = Application.Session.DefaultStore.GetRootFolder
            For Each f In racine.Folders
                ParcourirDossier f, limite, n
            Next f
            MsgBox n & " mails envoyés à Cockpit. Ils sont triés dans quelques secondes.", vbInformation, "Cockpit"
        End Sub

        Private Sub ParcourirDossier(ByVal dossier As Outlook.Folder, ByVal limite As Date, ByRef n As Long)
            Dim elements As Outlook.Items, i As Long, element As Object, sous As Outlook.Folder
            On Error Resume Next
            If dossier.EntryID = Application.Session.GetDefaultFolder(olFolderDeletedItems).EntryID Then Exit Sub
            If dossier.EntryID = Application.Session.GetDefaultFolder(olFolderJunk).EntryID Then Exit Sub
            If dossier.DefaultItemType = olMailItem Then
                Set elements = dossier.Items
                elements.Sort "[CreationTime]", True
                For i = 1 To elements.Count
                    Set element = elements(i)
                    If element.CreationTime < limite Then Exit For
                    If TypeName(element) = "MailItem" Then
                        Deposer element
                        n = n + 1
                        If n Mod 25 = 0 Then DoEvents
                    End If
                Next i
            End If
            For Each sous In dossier.Folders
                ParcourirDossier sous, limite, n
            Next sous
        End Sub
        """;
}
