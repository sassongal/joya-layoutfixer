# Builds the Microsoft Store package from a self-contained publish folder.
#   store\build-msix.ps1 -Version 2.2.0 -IdentityName <...> -Publisher "CN=..." -PublisherDisplayName "..."
# The Store signs the package itself. -TestSign signs it with a throwaway certificate so it can be installed for testing.
param(
  [Parameter(Mandatory)][string]$Version,
  [string]$IdentityName = 'JoyaTech.Joya-layoutfixer',
  [string]$Publisher = 'CN=JoyaTech Test',
  [string]$PublisherDisplayName = 'JoyaTech',
  [string]$From = 'artifacts\selfcontained',
  [switch]$TestSign
)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$sdk = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe" | Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1 | ForEach-Object Directory
$layout = Join-Path $PWD 'artifacts\msix'
Remove-Item $layout -Recurse -ErrorAction Ignore
New-Item -ItemType Directory "$layout\Assets" | Out-Null
$exe = Resolve-Path "$From\Joya-layoutfixer.exe"
Copy-Item $exe, LICENSE, data\ATTRIBUTION.md $layout

$icons = @{ 'StoreLogo.png' = 50; 'Square150x150Logo.png' = 150; 'Square150x150Logo.scale-200.png' = 300; 'Square44x44Logo.png' = 44; 'Square44x44Logo.scale-200.png' = 88 }
foreach ($size in 16, 24, 32, 48, 256) { $icons["Square44x44Logo.targetsize-${size}_altform-unplated.png"] = $size }
foreach ($icon in $icons.GetEnumerator()) { Start-Process $exe "--write-icon `"$layout\Assets\$($icon.Key)`" $($icon.Value)" -Wait }

$manifest = Get-Content store\AppxManifest.xml -Raw -Encoding utf8
foreach ($name in 'IdentityName', 'Publisher', 'PublisherDisplayName', 'Version') { $manifest = $manifest.Replace("`$$name`$", [Security.SecurityElement]::Escape((Get-Variable $name -ValueOnly))) }
[IO.File]::WriteAllText("$layout\AppxManifest.xml", $manifest)

& "$sdk\makepri.exe" createconfig /cf artifacts\priconfig.xml /dq he-IL /o | Out-Null
& "$sdk\makepri.exe" new /pr $layout /cf artifacts\priconfig.xml /mn "$layout\AppxManifest.xml" /of "$layout\resources.pri" /o | Out-Null
if ($LASTEXITCODE) { throw 'makepri failed' }
New-Item -ItemType Directory -Force artifacts\release | Out-Null
$package = "artifacts\release\Joya-layoutfixer-Store.msix"
& "$sdk\makeappx.exe" pack /d $layout /p $package /o | Select-Object -Last 2
if ($LASTEXITCODE) { throw 'makeappx failed' }

if ($TestSign) {
  $certificate = New-SelfSignedCertificate -Type Custom -Subject $Publisher -KeyUsage DigitalSignature -CertStoreLocation Cert:\CurrentUser\My `
    -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
  & "$sdk\signtool.exe" sign /fd SHA256 /sha1 $certificate.Thumbprint $package | Select-Object -Last 1
  if ($LASTEXITCODE) { throw 'signtool failed' }
  Export-Certificate -Cert $certificate -FilePath artifacts\test-certificate.cer | Out-Null
}
Get-Item $package | ForEach-Object { "$($_.FullName) $([math]::Round($_.Length / 1MB, 1)) MB" }
