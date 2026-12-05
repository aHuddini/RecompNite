# Opens a local page to curate catalog/curated.json.
# The catalog sends no CORS header, so this script reads it and bakes the game list into the page.
# Game grouping comes from the add-on's own LibraryBuilder, so the page shows what the add-on shows.
# Catalog source, in order: catalog/pc-catalog.json, the add-on's Playnite cache, a download. -Refresh forces the download.

param([switch]$Refresh)

$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$bin = Join-Path $root "src\bin\Release\net462"
$out = Join-Path $root "scripts\out"
$curatedPath = Join-Path $root "catalog\curated.json"
$snapshot = Join-Path $root "catalog\pc-catalog.json"
$cacheDir = Join-Path $env:APPDATA "Playnite\ExtensionsData\6fd4556b-d593-4b98-b932-c8c149fcb888\cache"
$catalogUrl = "https://recomplauncher.com/pc-catalog.json"

$sw = [Diagnostics.Stopwatch]::StartNew()
function Lap($stage) { Write-Host ("  {0,-10}{1,6:N2}s" -f $stage, $sw.Elapsed.TotalSeconds); $sw.Restart() }

if (-not (Test-Path (Join-Path $bin "RecompNite.dll"))) {
    Push-Location $root
    try { dotnet build -c Release; if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" } } finally { Pop-Location }
}

function Test-CatalogBody($path) {
    $r = New-Object IO.StreamReader($path)
    try { $buf = New-Object char[] 300; $n = $r.Read($buf, 0, 300); $head = New-Object string($buf, 0, $n) } finally { $r.Dispose() }
    return $head.Contains('"catalogVersion"') -and $head.Contains('"apps"')
}

$catalogFile = $null
$source = $null
if (-not $Refresh) {
    if (Test-Path $snapshot) { $catalogFile = $snapshot; $source = "snapshot catalog\pc-catalog.json" }
    elseif (Test-Path $cacheDir) {
        $catalogFile = Get-ChildItem $cacheDir -Filter *.body | Sort-Object LastWriteTime -Descending |
            Where-Object { Test-CatalogBody $_.FullName } | Select-Object -First 1 -ExpandProperty FullName
        if ($catalogFile) { $source = "Playnite cache" }
    }
}
if (-not $catalogFile) {
    $catalogFile = $snapshot
    $source = "download"
    New-Item -ItemType Directory -Force (Split-Path $snapshot) | Out-Null
    # gzip is 3 MB against 11 MB plain
    $req = [Net.HttpWebRequest]::Create($catalogUrl)
    $req.UserAgent = "RecompNite-curator"
    $req.AutomaticDecompression = [Net.DecompressionMethods]::GZip -bor [Net.DecompressionMethods]::Deflate
    $resp = $req.GetResponse()
    try {
        $in = $resp.GetResponseStream(); $fs = [IO.File]::Create($catalogFile)
        try { $in.CopyTo($fs) } finally { $fs.Dispose(); $in.Dispose() }
    } finally { $resp.Dispose() }
}
$age = (Get-Date) - (Get-Item $catalogFile).LastWriteTime
Write-Host ("Catalog: {0}, {1:N0} min old" -f $source, $age.TotalMinutes)
Lap "catalog"

New-Item -ItemType Directory -Force $out | Out-Null
foreach ($dll in "Newtonsoft.Json", "Playnite.SDK", "RecompNite") { [void][Reflection.Assembly]::LoadFrom((Join-Path $bin "$dll.dll")) }
Lap "dlls"

$utf8 = New-Object Text.UTF8Encoding $false
$catalog = [RecompNite.Catalog.CatalogParser]::Parse([IO.File]::ReadAllText($catalogFile, $utf8))
$curatedText = [IO.File]::ReadAllText($curatedPath, $utf8)
$curated = [Newtonsoft.Json.JsonConvert]::DeserializeObject($curatedText, [RecompNite.Curated.CuratedList])
Lap "parse"

$entries = [RecompNite.Library.LibraryBuilder]::Build($catalog, $curated, $true)
# the same build without the list shows what each game picks on its own
$auto = @{}
foreach ($e in [RecompNite.Library.LibraryBuilder]::Build($catalog, (New-Object RecompNite.Curated.CuratedList), $true)) { $auto[$e.GameId] = $e.DefaultProjectId }
Lap "build x2"

# plain loops and .NET collections: pipelines per game cost seconds over ~1,500 games
$dictT = [Collections.Generic.Dictionary[string,object]]; $dictList = [Collections.Generic.List[Collections.Generic.Dictionary[string,object]]]; $appList = [Collections.Generic.List[RecompNite.Catalog.RlApp]]
$games = $dictList::new()
foreach ($e in $entries) {
    $apps = $appList::new($e.Projects)
    $keys = [long[]]::new($apps.Count)
    for ($i = 0; $i -lt $apps.Count; $i++) { $keys[$i] = -[long]$apps[$i].Stars * 100000 + $i }
    $sorted = $apps.ToArray()
    [Array]::Sort($keys, $sorted)

    $projects = $dictList::new()
    $leadCover = $null
    $defaultApp = $null
    foreach ($a in $sorted) {
        $scan = ""
        foreach ($k in $a.Files.Keys) { if ($k -ieq "windows") { $scan = [string]$a.Files[$k].Scan; break } }
        $cover = [RecompNite.Library.SafeUrl]::Https($a.Cover)
        if ($a.Id -eq $e.DefaultProjectId) { $defaultApp = $a; $leadCover = $cover }
        $p = $dictT::new()
        $p["id"] = [string]$a.Id; $p["name"] = [string]$a.Name; $p["stars"] = [int]$a.Stars
        $p["scan"] = $scan; $p["repo"] = [string]$a.Repo
        $p["ai"] = [RecompNite.Library.AiUsageFormatter]::Describe($a, $null).PillText
        $projects.Add($p)
        if (-not $leadCover) { $leadCover = $cover }
    }
    # the sub-game's own cover, else the default project's, else any project's
    $cover = [RecompNite.Library.SafeUrl]::Https($e.SubGame.Cover)
    if (-not $cover) { $cover = $leadCover }

    # a title-less group is curated through one of its own projects, never a multi-game port's
    $titleId = $null
    $appId = $null
    if ($e.Title) { $titleId = [string]$e.Title.Id }
    else {
        foreach ($a in $sorted) {
            if ($a.Games -and $a.Games.Count -gt 0) { continue }
            if (("g:" + $a.Origin + ":" + [RecompNite.Library.GameNameKey]::Normalize($a.Game)) -ne $e.GameId) { continue }
            if (-not $appId -or $a.Id -eq $e.DefaultProjectId) { $appId = [string]$a.Id }
        }
    }

    $autoId = $null
    if ($auto.ContainsKey($e.GameId)) { $autoId = $auto[$e.GameId] } elseif (-not $e.IsCurated) { $autoId = $e.DefaultProjectId }
    $g = $dictT::new()
    $g["gameId"] = [string]$e.GameId; $g["name"] = [string]$e.Name; $g["origin"] = [string]$e.Origin
    $g["titleId"] = $titleId; $g["appId"] = $appId; $g["cover"] = $cover
    $g["curatedIndex"] = $(if ($e.IsCurated) { $curated.Titles.IndexOf($e.Curated) } else { -1 })
    $g["defaultProjectId"] = [string]$e.DefaultProjectId; $g["autoProjectId"] = $autoId
    $g["projects"] = $projects
    $games.Add($g)
}
Lap "loop"

$data = $dictT::new()
$data["games"] = $games; $data["curated"] = $curatedText
$json = [Newtonsoft.Json.JsonConvert]::SerializeObject($data)
$json = $json.Replace("</", "<\/").Replace([string][char]0x2028, " ").Replace([string][char]0x2029, " ")
Lap "json"

$template = [IO.File]::ReadAllText((Join-Path $root "scripts\curator.template.html"), $utf8)
$page = Join-Path $out "curator.html"
[IO.File]::WriteAllText($page, $template.Replace("/*DATA*/null", $json), $utf8)
Lap "write"

Write-Host ("{0} games, {1} curated entries -> {2}" -f $games.Count, $curated.Titles.Count, $page)
Start-Process $page
