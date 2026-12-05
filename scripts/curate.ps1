# Opens a local page to curate catalog/curated.json.
# The catalog sends no CORS header, so this script fetches it and bakes the game list into the page.
# Game grouping comes from the add-on's own LibraryBuilder, so the page shows what the add-on shows.

$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$bin = Join-Path $root "src\bin\Release\net462"
$out = Join-Path $root "scripts\out"
$curatedPath = Join-Path $root "catalog\curated.json"
$catalogUrl = "https://recomplauncher.com/pc-catalog.json"

if (-not (Test-Path (Join-Path $bin "RecompNite.dll"))) {
    Push-Location $root
    try { dotnet build -c Release; if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" } } finally { Pop-Location }
}

New-Item -ItemType Directory -Force $out | Out-Null
$catalogFile = Join-Path $out "pc-catalog.json"
Invoke-WebRequest $catalogUrl -UserAgent "RecompNite-curator" -UseBasicParsing -OutFile $catalogFile

foreach ($dll in "Newtonsoft.Json", "Playnite.SDK", "RecompNite") { [void][Reflection.Assembly]::LoadFrom((Join-Path $bin "$dll.dll")) }

$utf8 = New-Object Text.UTF8Encoding $false
$catalog = [RecompNite.Catalog.CatalogParser]::Parse([IO.File]::ReadAllText($catalogFile, $utf8))
$curatedText = [IO.File]::ReadAllText($curatedPath, $utf8)
$curated = [Newtonsoft.Json.JsonConvert]::DeserializeObject($curatedText, [RecompNite.Curated.CuratedList])

$entries = [RecompNite.Library.LibraryBuilder]::Build($catalog, $curated, $true)
# the same build without the list shows what each game picks on its own
$auto = @{}
foreach ($e in [RecompNite.Library.LibraryBuilder]::Build($catalog, (New-Object RecompNite.Curated.CuratedList), $true)) { $auto[$e.GameId] = $e.DefaultProjectId }

function Get-Scan($app) {
    foreach ($k in $app.Files.Keys) { if ($k -ieq "windows") { return [string]$app.Files[$k].Scan } }
    return ""
}

$games = New-Object 'Collections.Generic.List[object]'
foreach ($e in $entries) {
    $projects = New-Object 'Collections.Generic.List[object]'
    foreach ($a in ($e.Projects | Sort-Object Stars -Descending)) {
        $projects.Add([ordered]@{
            id = [string]$a.Id; name = [string]$a.Name; game = [string]$a.Game; stars = [int]$a.Stars
            scan = Get-Scan $a; repo = [string]$a.Repo
            ai = [RecompNite.Library.AiUsageFormatter]::Describe($a, $null).PillText
            cover = [RecompNite.Library.SafeUrl]::Https($a.Cover)
        })
    }
    $lead = $e.Projects | Where-Object { $_.Id -eq $e.DefaultProjectId } | Select-Object -First 1
    $cover = [RecompNite.Library.SafeUrl]::Https($e.SubGame.Cover)
    if (-not $cover -and $lead) { $cover = [RecompNite.Library.SafeUrl]::Https($lead.Cover) }
    if (-not $cover) { $cover = ($projects | Where-Object { $_.cover } | Select-Object -First 1).cover }

    # a title-less group is curated through one of its own projects, never a multi-game port's
    $titleId = if ($e.Title) { [string]$e.Title.Id } else { $null }
    $appId = $null
    if (-not $titleId) {
        $own = $e.Projects | Where-Object { -not $_.Games -and ("g:" + $_.Origin + ":" + [RecompNite.Library.GameNameKey]::Normalize($_.Game)) -eq $e.GameId }
        $appId = ($own | Sort-Object { $_.Id -ne $e.DefaultProjectId }, { -$_.Stars } | Select-Object -First 1).Id
    }

    $autoId = if ($auto.ContainsKey($e.GameId)) { $auto[$e.GameId] } elseif (-not $e.IsCurated) { $e.DefaultProjectId } else { $null }
    $games.Add([ordered]@{
        gameId = [string]$e.GameId; name = [string]$e.Name; origin = [string]$e.Origin
        titleId = $titleId; appId = [string]$appId; cover = $cover
        curatedIndex = $(if ($e.IsCurated) { $curated.Titles.IndexOf($e.Curated) } else { -1 })
        defaultProjectId = [string]$e.DefaultProjectId; autoProjectId = $autoId
        projects = $projects
    })
}

$data = [ordered]@{ games = $games; curated = $curatedText }
$json = $data | ConvertTo-Json -Depth 8 -Compress
$json = $json.Replace("</", "<\/").Replace([string][char]0x2028, " ").Replace([string][char]0x2029, " ")

$template = [IO.File]::ReadAllText((Join-Path $root "scripts\curator.template.html"), $utf8)
$page = Join-Path $out "curator.html"
[IO.File]::WriteAllText($page, $template.Replace("/*DATA*/null", $json), $utf8)

Write-Host ("{0} games, {1} curated entries -> {2}" -f $games.Count, $curated.Titles.Count, $page)
Start-Process $page
