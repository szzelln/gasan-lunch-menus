param(
    [Parameter(Mandatory=$true)][string]$App,
    [Parameter(Mandatory=$true)][string]$Photos
)
$ErrorActionPreference = 'Stop'
$App = (Resolve-Path -LiteralPath $App).Path
$Photos = (Resolve-Path -LiteralPath $Photos).Path
$verified = Get-Content -LiteralPath "$PSScriptRoot/../verified.json" -Raw -Encoding utf8 | ConvertFrom-Json
$hashes = @{
    '2026-12-17' = '53B6E824023E8934DDD5811375EEA6CC8AA08BDE6342324F5D90E6DAFE23B390'
    '2026-12-21' = '31B76D0503E0ED7DD653319B8B753BCD277297DF07790C08EA6974632BC65682'
}
$run = Join-Path $env:TEMP ("casa-replay-" + [guid]::NewGuid())
$work = (New-Item -ItemType Directory -Path "$run/work" -Force).FullName
$rows = foreach ($day in $hashes.Keys) {
    $review = $verified.$day._Bxebxon
    $id = $review.post.Split('/')[-1]
    $photo = Join-Path $Photos "$id.jpg"
    if ((Get-FileHash -LiteralPath $photo).Hash -ne $hashes[$day]) { throw "Photo mismatch $day" }
    [IO.File]::Copy($photo, (Join-Path $work "$day.jpg"))
    [ordered]@{date=$day;post=$review.post;slide=$review.slide;menu=$review.menu}
}
ConvertTo-Json -InputObject @($rows) | Set-Content -LiteralPath "$work/casa-fixtures.json" -Encoding utf8
$check = Start-Process -FilePath $App -ArgumentList casacheck -WorkingDirectory $run -WindowStyle Hidden -PassThru -Wait
Get-Content -LiteralPath "$work/casa-log.txt" -Encoding utf8
if ($check.ExitCode) { throw "Casa replay failed ($($check.ExitCode))" }
Write-Output $run
