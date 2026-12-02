<#
  Produit le paquet Cockpit autonome (aucune installation de .NET requise) dans le dossier « publication ».
  À lancer depuis la racine du dépôt, dans PowerShell, avec le SDK .NET 10 et Node.js 22 installés :
      pwsh scripts/publier-windows.ps1
#>
$ErrorActionPreference = 'Stop'
Push-Location ui
npm ci
npm test
npm run build
Pop-Location
dotnet test Cockpit.slnx -c Release
dotnet publish src/Cockpit.Windows -c Release -r win-x64 --self-contained true -o publication
Write-Host "Paquet prêt : publication\Cockpit.exe"
