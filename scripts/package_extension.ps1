# Packages the already-built Release output into pext/RecompNite-<version>.pext
# Build first: dotnet build -c Release

param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
Set-Location $projectRoot

$versionFull = (Get-Content (Join-Path $projectRoot "version.txt") -Raw).Trim()
$version = $versionFull -replace '\.', '_'
$outputDir = Join-Path $projectRoot "src\bin\$Configuration\net462"
$pextDir = Join-Path $projectRoot "pext"
$stageDir = Join-Path $pextDir "staging"
$pextPath = Join-Path $pextDir "RecompNite-$version.pext"

# Playnite ships its own SDK; Newtonsoft.Json 13 ships beside its 10.0.3 (strong-named, loads side by side); SharpCompress needs the rest
$files = @(
    "RecompNite.dll", "Newtonsoft.Json.dll", "extension.yaml", "icon.png", "catalog\curated.json", "catalog\strips\dc.png", "catalog\strips\mobile.png", "catalog\strips\saturn.png", "catalog\strips\3ds.png", "catalog\strips\vita.png",
    "SharpCompress.dll", "Microsoft.Bcl.AsyncInterfaces.dll", "System.Buffers.dll", "System.Memory.dll",
    "System.Numerics.Vectors.dll", "System.Runtime.CompilerServices.Unsafe.dll",
    "System.Text.Encoding.CodePages.dll", "System.Threading.Tasks.Extensions.dll", "System.ValueTuple.dll"
)

# extension.yaml must carry the version.txt version
$yamlVersion = (Select-String -Path (Join-Path $outputDir "extension.yaml") -Pattern '^Version:\s*(.+)$').Matches[0].Groups[1].Value.Trim()
if ($yamlVersion -ne $versionFull) {
    Write-Host "ERROR: extension.yaml Version ($yamlVersion) does not match version.txt ($versionFull)" -ForegroundColor Red
    exit 1
}

# The catalog and RecompHaven snapshots shipped in the add-on, so a first start shows the library without downloading
# them and either source going away leaves a copy. Fetched fresh (compressed) at every package; offline, the last
# snapshot is reused. Either way it must parse with the add-on's own parser.
foreach ($dll in @("Newtonsoft.Json.dll", "RecompNite.dll")) { [void][System.Reflection.Assembly]::LoadFrom((Join-Path $outputDir $dll)) }
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.Net.Http
$handler = New-Object System.Net.Http.HttpClientHandler
$handler.AutomaticDecompression = [System.Net.DecompressionMethods]::GZip -bor [System.Net.DecompressionMethods]::Deflate
$client = New-Object System.Net.Http.HttpClient($handler)
$client.Timeout = [TimeSpan]::FromSeconds(120)
$client.DefaultRequestHeaders.UserAgent.ParseAdd("RecompNite/$versionFull")

function Update-Snapshot([string]$name, [string]$url, [string]$file, [scriptblock]$test) {
    $path = Join-Path $projectRoot "catalog\$file"
    try {
        $body = $client.GetStringAsync($url).GetAwaiter().GetResult()
        if (-not (& $test $body)) { throw "the downloaded $name does not parse" }
        [System.IO.File]::WriteAllText($path, $body, (New-Object System.Text.UTF8Encoding $false))
        Write-Host "$name snapshot downloaded from $url" -ForegroundColor Cyan
    } catch {
        Write-Host "WARNING: could not download the $name snapshot ($($_.Exception.Message)); reusing catalog\$file" -ForegroundColor Yellow
    }
    if (-not (Test-Path $path)) {
        Write-Host "ERROR: no $name snapshot at $path and none could be downloaded from $url - connect and package again" -ForegroundColor Red
        exit 1
    }
    if (-not (& $test ([System.IO.File]::ReadAllText($path)))) {
        Write-Host "ERROR: $path does not parse as the $name" -ForegroundColor Red
        exit 1
    }
}
Update-Snapshot "Catalog" ([RecompNite.Common.Constants]::CatalogUrl) "pc-catalog.json" {
    param($text) try { return ([RecompNite.Catalog.CatalogParser]::Parse($text)).Apps.Count -gt 0 } catch { return $false }
}
Update-Snapshot "RecompHaven" ([RecompNite.Common.Constants]::RecompHavenUrl) "recomps.js" {
    param($text) try { return ([RecompNite.Catalog.RecompHaven]::Parse($text)).Count -gt 0 } catch { return $false }
}

# The curated games' tile covers ship as thumbnails, made by the add-on's own code from the snapshot and curated.json, so
# a first open of the Recomps view downloads none of them. Made only when missing; offline, the last ones are reused.
$thumbDir = Join-Path $projectRoot "catalog\thumbs"
try {
    $thumbs = [RecompNite.UI.Thumbnails]::BundleCurated((Join-Path $projectRoot "catalog"), $thumbDir, "RecompNite/$versionFull")
} catch {
    Write-Host "WARNING: could not make the curated thumbnails ($($_.Exception.Message)); packaging those already in catalog\thumbs" -ForegroundColor Yellow
    $thumbs = if (Test-Path $thumbDir) { @(Get-ChildItem $thumbDir -File | ForEach-Object Name) } else { @() }
}
$thumbBytes = ($thumbs | ForEach-Object { (Get-Item (Join-Path $thumbDir $_)).Length } | Measure-Object -Sum).Sum
Write-Host "Curated thumbnails: $(@($thumbs).Count) files, $([math]::Round($thumbBytes / 1KB, 1)) KB" -ForegroundColor Cyan

if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
New-Item -ItemType Directory -Path $stageDir -Force | Out-Null

foreach ($file in $files) {
    $source = Join-Path $outputDir $file
    if (-not (Test-Path $source)) {
        Write-Host "ERROR: missing $file in $outputDir - build first" -ForegroundColor Red
        exit 1
    }
    $dest = Join-Path $stageDir $file
    New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
    Copy-Item $source $dest
}
foreach ($file in @("pc-catalog.json", "recomps.js")) {
    Copy-Item (Join-Path $projectRoot "catalog\$file") (Join-Path $stageDir "catalog\$file")
    $files += "catalog\$file"
}
if (@($thumbs).Count -gt 0) {
    New-Item -ItemType Directory -Path (Join-Path $stageDir "catalog\thumbs") -Force | Out-Null
    foreach ($name in $thumbs) {
        Copy-Item (Join-Path $thumbDir $name) (Join-Path $stageDir "catalog\thumbs\$name")
        $files += "catalog\thumbs\$name"
    }
}

if (Test-Path $pextPath) { Remove-Item $pextPath -Force }
# Entry names get forward slashes by hand; Windows PowerShell's zip helpers write backslashes
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open($pextPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in $files) {
        $entryName = $file.Replace('\', '/')
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $stageDir $file), $entryName) | Out-Null
    }
} finally {
    $zip.Dispose()
}
Remove-Item $stageDir -Recurse -Force

Write-Host "Packaged $pextPath ($([math]::Round((Get-Item $pextPath).Length / 1KB, 1)) KB, $($files.Count) files)" -ForegroundColor Green
