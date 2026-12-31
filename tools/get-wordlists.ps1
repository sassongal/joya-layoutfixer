$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$data = Join-Path $root 'data'
$test = Join-Path $data 'test'
New-Item -ItemType Directory -Force $data, $test | Out-Null
$base = 'https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018'
foreach ($lang in 'he', 'en') {
    Invoke-WebRequest "$base/$lang/$($lang)_50k.txt" -OutFile (Join-Path $data "$($lang)_50k.txt")
    $full = Join-Path ([IO.Path]::GetTempPath()) "$($lang)_full.txt"
    Invoke-WebRequest "$base/$lang/$($lang)_full.txt" -OutFile $full
    $lines = Get-Content $full -TotalCount 100000 -Encoding utf8
    [IO.File]::WriteAllLines((Join-Path $test "$($lang)_rare.txt"), [string[]]$lines[50000..($lines.Count - 1)])
    Remove-Item $full
}
Write-Host 'word lists ready'
