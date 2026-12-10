# The Excel/Word templates in src\web (gatepass, inbound, letter, statement) stay out of git as plain files (public repo).
# -Pack (office PC): zips them, AES-256 encrypts with the password in templates.pass (gitignored) -> templates.enc (committed).
# -Unpack (GitHub Actions, env TEMPLATES_PASS): restores them into src\web before build.ps1.
param([switch]$Pack, [switch]$Unpack, [string]$To = '')      # -To: unpack into another folder (tests)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $web = "$root\src\web"; $enc = "$root\templates.enc"
$names = 'gatepass.xlsx', 'inbound.xlsx', 'letter.docx', 'statement.xlsx'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
function Key($pass, $salt) { (New-Object Security.Cryptography.Rfc2898DeriveBytes([Text.Encoding]::UTF8.GetBytes($pass), $salt, 200000, [Security.Cryptography.HashAlgorithmName]::SHA256)).GetBytes(32) }
if ($Pack) {
    $pass = (Get-Content "$root\templates.pass" -Raw).Trim()
    $ms = New-Object IO.MemoryStream; $z = New-Object IO.Compression.ZipArchive($ms, 'Create', $true)
    foreach ($n in $names) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, "$web\$n", $n) }
    $z.Dispose()
    $salt = New-Object byte[] 16; $iv = New-Object byte[] 16; $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($salt); $rng.GetBytes($iv)
    $aes = [Security.Cryptography.Aes]::Create(); $aes.Key = Key $pass $salt; $aes.IV = $iv
    $data = $ms.ToArray(); $c = $aes.CreateEncryptor().TransformFinalBlock($data, 0, $data.Length)
    [IO.File]::WriteAllBytes($enc, [byte[]]($salt + $iv + $c)); "packed $($names.Count) templates -> $enc"
}
elseif ($Unpack) {
    if (-not $env:TEMPLATES_PASS) { throw 'TEMPLATES_PASS is not set' }
    $b = [IO.File]::ReadAllBytes($enc); $salt = $b[0..15]; $iv = $b[16..31]
    $aes = [Security.Cryptography.Aes]::Create(); $aes.Key = Key $env:TEMPLATES_PASS.Trim() ([byte[]]$salt); $aes.IV = [byte[]]$iv
    $p = $aes.CreateDecryptor().TransformFinalBlock($b, 32, $b.Length - 32)
    $z = New-Object IO.Compression.ZipArchive((New-Object IO.MemoryStream(, $p)), 'Read')
    foreach ($e in $z.Entries) { [IO.Compression.ZipFileExtensions]::ExtractToFile($e, "$(if ($To) { $To } else { $web })\$($e.Name)", $true) }
    "unpacked $($z.Entries.Count) templates"
}
else { throw 'give -Pack or -Unpack' }
