param(
    [Parameter(Mandatory)]
    [string]$Archive
)

$ErrorActionPreference = 'Stop'
$file = Get-Item -LiteralPath $Archive
$limit = 1000000000
if ($file.PSIsContainer -or $file.Extension -ne '.zip') {
    throw 'Indiquez le fichier ZIP a envoyer sur itch.io.'
}
if ($file.Length -ge $limit) {
    throw "Archive trop grande : $($file.Length) octets. Maximum strict : $limit octets."
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($file.FullName)
try {
    $diagnostic = $zip.Entries | Where-Object { $_.Name -match '^OpenEsport\.LoadTest($|\.)' } | Select-Object -First 1
    if ($diagnostic) { throw "Le client de test est present dans l'archive du jeu : $($diagnostic.FullName)" }
} finally {
    $zip.Dispose()
}

Write-Output ("Archive valide : {0} octets, {1} octets de marge." -f $file.Length, ($limit - $file.Length))
