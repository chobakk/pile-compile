# Builds out\PileViewer.apk with the plain Android build tools (no Gradle): javac -> d8 -> aapt2 link -> zipalign -> apksigner.
# Same toolchain as D:\CLAUDE\UniversalMobile (D:\CLAUDE\_sdk). The GitHub token comes from ..\dotnet\usage.key (asset "k", never in git);
# the signing key is made once in keys\ (never in git). Keep the same key: a phone only installs an update signed with it.
# -Publish: also puts the APK on release «viewer-app» of the private usage repo, where About > «بررسی به‌روزرسانی» finds it.
# Raise -Code (and -Version) for every published build: phones compare the code. Never put the APK in the public repo.
param([string]$Version = '0.3.0', [int]$Code = 4, [switch]$Publish)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $sdk = 'D:\CLAUDE\_sdk'
$env:JAVA_HOME = (Get-ChildItem "$sdk\jdk" -Directory | Select-Object -First 1).FullName
$env:PATH = "$env:JAVA_HOME\bin;$env:PATH"; $env:TMP = $env:TEMP = 'D:\CLAUDE\_tmp\android'
$bt = "$sdk\android\build-tools\android-14"; $jar = "$sdk\android\platforms\android-34\android.jar"
$obj = "$root\obj"; $out = "$root\out"
Remove-Item -Recurse -Force $obj -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$obj\classes", "$obj\dex", "$obj\assets", $out, "$root\keys", $env:TMP | Out-Null
function Run($exe) { & $exe @args; if ($LASTEXITCODE) { throw "$(Split-Path $exe -Leaf) failed ($LASTEXITCODE)" } }

$key = "$root\..\dotnet\usage.key"
if (-not (Test-Path $key)) { throw "dotnet\usage.key is missing: the viewer could not read the data" }
Copy-Item -Recurse "$root\app\assets\*" "$obj\assets"
Copy-Item $key "$obj\assets\k"

$ks = "$root\keys\release.jks"; $kp = "$root\keys\keystore.txt"
if (-not (Test-Path $ks)) {
    $pw = -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 24 | ForEach-Object { [char]$_ })
    Set-Content -Path $kp -Value $pw -NoNewline -Encoding ascii
    Run keytool -genkeypair -keystore $ks -alias pile -keyalg RSA -keysize 3072 -validity 10000 -storepass $pw -keypass $pw -dname "CN=Pile Compile Viewer" | Out-Null
}
$pw = Get-Content $kp -Raw

$src = Get-ChildItem "$root\app\java" -Recurse -Filter *.java | ForEach-Object FullName
Run javac -nowarn '-Xlint:-options' --release 8 -encoding UTF-8 -cp $jar -d "$obj\classes" @src
$classes = Get-ChildItem "$obj\classes" -Recurse -Filter *.class | ForEach-Object FullName
Run "$bt\d8.bat" --release --min-api 26 --lib $jar --output "$obj\dex" @classes
Run "$bt\aapt2.exe" link -o "$obj\base.apk" -I $jar --manifest "$root\app\AndroidManifest.xml" `
    --min-sdk-version 26 --target-sdk-version 34 --version-code $Code --version-name $Version

Add-Type -AssemblyName System.IO.Compression.FileSystem
$z = [IO.Compression.ZipFile]::Open("$obj\base.apk", 'Update')
[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, "$obj\dex\classes.dex", 'classes.dex') | Out-Null
# assets go in here, not with aapt2 -A: on Windows that stored 'assets/web\index.html' (backslash), so the phone found no page (0.1.1)
foreach ($f in Get-ChildItem "$obj\assets" -Recurse -File) {
    $rel = 'assets/' + $f.FullName.Substring("$obj\assets\".Length).Replace('\', '/')
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $f.FullName, $rel) | Out-Null
}
if (-not $z.GetEntry('assets/web/index.html')) { throw 'assets/web/index.html is missing from the APK' }
$z.Dispose()
Run "$bt\zipalign.exe" -f -p 4 "$obj\base.apk" "$obj\aligned.apk"
Run "$bt\apksigner.bat" sign --ks $ks --ks-pass "pass:$pw" --ks-key-alias pile --out "$out\PileViewer.apk" "$obj\aligned.apk"
Run "$bt\apksigner.bat" verify "$out\PileViewer.apk"
Remove-Item -Recurse -Force $obj
"built $out\PileViewer.apk $Version ($([math]::Round((Get-Item "$out\PileViewer.apk").Length / 1KB)) KB)"

if ($Publish) {
    $h = @{ Authorization = "token $((Get-Content $key -Raw).Trim())"; 'User-Agent' = 'pile-viewer-build'; Accept = 'application/vnd.github+json' }
    $api = 'https://api.github.com/repos/chobakk/pile-compile-usage'
    try { $rel = Invoke-RestMethod "$api/releases/tags/viewer-app" -Headers $h }
    catch { $rel = Invoke-RestMethod "$api/releases" -Method Post -Headers $h -ContentType 'application/json' -Body (@{ tag_name = 'viewer-app'; name = 'Phone viewer app'; body = 'PileViewer APK for About > check for update' } | ConvertTo-Json) }
    $name = "PileViewer-$Code-$Version.apk"
    $up = $rel.upload_url -replace '\{.*$', ''
    Invoke-RestMethod "$($up)?name=$name" -Method Post -Headers $h -ContentType 'application/vnd.android.package-archive' -InFile "$out\PileViewer.apk" | Out-Null
    foreach ($a in $rel.assets) { if ($a.name -ne $name) { Invoke-RestMethod "$api/releases/assets/$($a.id)" -Method Delete -Headers $h | Out-Null } }  # keep only the newest
    "published $name"
}
