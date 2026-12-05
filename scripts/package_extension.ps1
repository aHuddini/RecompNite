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

# Playnite ships its own SDK and Newtonsoft.Json; SharpCompress needs the rest
$files = @(
    "RecompNite.dll", "extension.yaml", "icon.png", "catalog\curated.json",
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

# The catalog snapshot shipped in the add-on, so a first start shows the library without downloading it. Fetched fresh
# (compressed) at every package; offline, the last snapshot is reused. Either way it must parse with the add-on's parser.
$snapshot = Join-Path $projectRoot "catalog\pc-catalog.json"
foreach ($dll in @("Newtonsoft.Json.dll", "RecompNite.dll")) { [void][System.Reflection.Assembly]::LoadFrom((Join-Path $outputDir $dll)) }
function Test-Catalog([string]$text) {
    try { return ([RecompNite.Catalog.CatalogParser]::Parse($text)).Apps.Count -gt 0 } catch { return $false }
}

$catalogUrl = [RecompNite.Common.Constants]::CatalogUrl
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Add-Type -AssemblyName System.Net.Http
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AutomaticDecompression = [System.Net.DecompressionMethods]::GZip -bor [System.Net.DecompressionMethods]::Deflate
    $client = New-Object System.Net.Http.HttpClient($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(120)
    $client.DefaultRequestHeaders.UserAgent.ParseAdd("RecompNite/$versionFull")
    $body = $client.GetStringAsync($catalogUrl).GetAwaiter().GetResult()
    if (-not (Test-Catalog $body)) { throw "the downloaded catalog does not parse" }
    [System.IO.File]::WriteAllText($snapshot, $body, (New-Object System.Text.UTF8Encoding $false))
    Write-Host "Catalog snapshot downloaded from $catalogUrl" -ForegroundColor Cyan
} catch {
    Write-Host "WARNING: could not download the catalog snapshot ($($_.Exception.Message)); reusing catalog\pc-catalog.json" -ForegroundColor Yellow
}
if (-not (Test-Path $snapshot)) {
    Write-Host "ERROR: no catalog snapshot at $snapshot and none could be downloaded from $catalogUrl - connect and package again" -ForegroundColor Red
    exit 1
}
if (-not (Test-Catalog ([System.IO.File]::ReadAllText($snapshot)))) {
    Write-Host "ERROR: $snapshot does not parse as a RecompLauncher catalog" -ForegroundColor Red
    exit 1
}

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
Copy-Item $snapshot (Join-Path $stageDir "catalog\pc-catalog.json")
$files += "catalog\pc-catalog.json"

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
