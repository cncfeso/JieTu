# Offline regression suite. Generated images and logs stay in a new QA directory.
param([switch]$Large, [switch]$Full)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $project ('QA\check-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
Write-Host "Output $dir"
& (Join-Path $project 'build.ps1') -Test
$exe = Join-Path $project 'bin\Check.exe'
function Invoke-JieTuCheck {
    & $exe @args
    if ($LASTEXITCODE -ne 0) { throw "Test failed ($args)" }
}

Invoke-JieTuCheck self "$dir\self"
Invoke-JieTuCheck privacy "$dir\privacy"
Invoke-JieTuCheck ui "$dir\ui"
if ($Large) {
    Invoke-JieTuCheck big "$dir\large"
    Invoke-JieTuCheck mixed "$dir\mixed" "$dir\large"
} else {
    Invoke-JieTuCheck mixed "$dir\mixed"
}

if ($Full) {
    $total = 0
    $matched = 0
    $incorrect = 0
    foreach ($seed in 589,880) {
        $path = Join-Path $dir "cases-$seed"
        Invoke-JieTuCheck cases $path $seed
        Invoke-JieTuCheck evaluate $path "$path.tsv"
        $rows = @(Import-Csv -Encoding UTF8 -LiteralPath "$path.tsv" -Delimiter ([char]9))
        $inputs = @($rows | Where-Object { $_.kind -in 'lossless','jpeg' })
        if ($rows.Count -ne 384 -or $inputs.Count -ne 248) { throw 'Unexpected test set size' }
        $total += $inputs.Count
        $matched += @($inputs | Where-Object { $_.result -eq 'correct' }).Count
        $incorrect += @($rows | Where-Object { $_.result -eq 'wrong' }).Count
    }
    Write-Host "Correct automatic results $matched/$total, incorrect automatic results $incorrect (including controls)"
    if ($incorrect -gt 0) { throw 'Unexpected automatic results in regression cases' }
    if ($matched -lt 421) {
        Write-Warning 'Fewer automatic results than on the reference PC. Compare the TSVs and local JPEG codec.'
    }
}
Write-Host 'All checks passed.'
