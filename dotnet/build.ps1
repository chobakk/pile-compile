# Builds dist\PileCompile.exe: one file. Web page, fonts and the WebView2 DLLs are embedded resources.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$src = Join-Path $root 'src'
$res = @("-resource:$src\icon.ico,icon.ico", "-resource:$src\icon.ico,web/icon.ico", "-resource:$src\fresh.sql,fresh.sql")
Get-ChildItem "$src\web" -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($src.Length + 1).Replace('\', '/')
    $res += "-resource:$($_.FullName),$rel"
}
# data package (DataPack.cs): data-src\ zipped, AES-256 encrypted with the password in data.pass (both gitignored), embedded
if (Test-Path "$root\data-src") {
    if (-not (Test-Path "$root\data.pass")) { throw "data-src exists but data.pass (package password) is missing" }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = "$root\data.zip"; if (Test-Path $zip) { Remove-Item $zip }
    [IO.Compression.ZipFile]::CreateFromDirectory("$root\data-src", $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
    $salt = New-Object byte[] 16; $iv = New-Object byte[] 16
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($salt); $rng.GetBytes($iv)
    $pass = [Text.Encoding]::UTF8.GetBytes((Get-Content "$root\data.pass" -Raw -Encoding UTF8).Trim())
    $kdf = New-Object Security.Cryptography.Rfc2898DeriveBytes($pass, $salt, 200000, [Security.Cryptography.HashAlgorithmName]::SHA256)
    $aes = [Security.Cryptography.Aes]::Create(); $aes.Key = $kdf.GetBytes(32); $aes.IV = $iv
    $out = [IO.File]::Create("$root\data.pcdata")
    $out.Write([Text.Encoding]::ASCII.GetBytes('PCD1'), 0, 4); $out.Write($salt, 0, 16); $out.Write($iv, 0, 16)
    $cs = New-Object Security.Cryptography.CryptoStream($out, $aes.CreateEncryptor(), 'Write')
    $in = [IO.File]::OpenRead($zip); $in.CopyTo($cs); $in.Close(); $cs.FlushFinalBlock(); $cs.Close()
    Remove-Item $zip
    $res += "-resource:$root\data.pcdata,data.pcdata"
}
elseif (Test-Path "$root\data.pcdata") {  # no data-src here: re-use the package already built (taken out of the last release), so updates keep carrying the data
    $res += "-resource:$root\data.pcdata,data.pcdata" }
else { Write-Warning "no data package: this exe will not bring the company data to a new PC" }

if (Test-Path "$root\usage.key") { $res += "-resource:$root\usage.key,usage.key" }  # usage report token (Usage.cs), never in git
Get-ChildItem "$root\lib\*.dll" | ForEach-Object { $res += "-resource:$($_.FullName),lib/$($_.Name)" }
New-Item -ItemType Directory -Force "$root\dist" | Out-Null
& $csc -nologo -optimize -target:winexe -platform:x64 -out:"$root\dist\PileCompile.exe" -win32icon:"$src\icon.ico" `
    -r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll -r:System.Web.Extensions.dll -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -r:System.Xml.dll -r:System.Security.dll `
    -r:"$root\lib\Microsoft.Web.WebView2.Core.dll" -r:"$root\lib\Microsoft.Web.WebView2.WinForms.dll" `
    @res (Get-ChildItem "$src\*.cs").FullName
if ($LASTEXITCODE) { throw "build failed" }
Get-Item "$root\dist\PileCompile.exe" | Select-Object Name, Length, LastWriteTime
