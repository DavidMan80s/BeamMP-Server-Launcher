<#
Builds the Microsoft Store package into artifacts\store.
The identity comes from src\BeamMPServerLauncher\Store\identity.json. Copy its values from Partner Center:
your app > Product management > View app identity details. They aren't secret, but must match exactly.

-Test builds a package for trying out on this PC. It can't be uploaded. Install it from an administrator PowerShell:
  Add-AppxPackage -Path <the .msix> -AllowUnsigned
#>
param([switch]$Test, [string]$TestVersion)
$ErrorActionPreference = 'Stop'
$proj = Join-Path $PSScriptRoot 'src\BeamMPServerLauncher'
$id = Get-Content "$proj\Store\identity.json" -Raw | ConvertFrom-Json
[xml]$csproj = Get-Content "$proj\BeamMPServerLauncher.csproj" -Raw
$version = @($csproj.Project.PropertyGroup.Version | Where-Object { $_ })[0]
if ($version -notmatch '^[1-9]\d*\.\d+\.\d+$') { throw "The Store needs a version like 1.2.3 that doesn't start with 0. It's $version." }

if ($Test) {
    # Windows only installs unsigned packages whose publisher carries this marker.
    $id.Name = 'BeamMPServerLauncher.LocalTest'
    $id.Publisher = 'CN=LocalTest, OID.2.25.311729368913984317654407730594956997722=1'
    $id.PublisherDisplayName = 'Local test'
    $id.DisplayName += ' (test)'
    if ($TestVersion) { $version = $TestVersion }
} elseif ("$($id.Name) $($id.Publisher) $($id.PublisherDisplayName)" -match 'PLACEHOLDER') {
    throw 'Fill in Store\identity.json from Partner Center first, or use -Test for a local test package.'
}

$gen = "$proj\obj\store-manifest"
New-Item -ItemType Directory -Force $gen | Out-Null
$text = [IO.File]::ReadAllText("$proj\Store\Package.appxmanifest")
$values = @{ NAME = $id.Name; PUBLISHER = $id.Publisher; PUBLISHERDISPLAYNAME = $id.PublisherDisplayName; DISPLAYNAME = $id.DisplayName; VERSION = "$version.0" }
foreach ($k in $values.Keys) { $text = $text.Replace("__${k}__", [Security.SecurityElement]::Escape($values[$k])) }
[IO.File]::WriteAllText("$gen\Package.appxmanifest", $text)

$out = Join-Path $PSScriptRoot ('artifacts\store' + $(if ($Test) { '-test' }))
if (Test-Path $out) { Remove-Item -Recurse -Force $out }
$mode = if ($Test) { 'SideloadOnly' } else { 'StoreUpload' }
dotnet publish $proj -c Release -nologo -v q -p:StorePackage=true "-p:Version=$version" "-p:UapAppxPackageBuildMode=$mode" "-p:AppxPackageDir=$out\"
if ($LASTEXITCODE) { throw 'The build failed.' }
Get-ChildItem $out -Recurse -Include *.msix, *.msixupload | ForEach-Object { '{0}  {1:N1} MB' -f $_.FullName, ($_.Length / 1MB) }
