param(
    [Parameter(Mandatory=$true)][string]$App,
    [Parameter(Mandatory=$true)][string]$Photos
)
$ErrorActionPreference = 'Stop'
$App = (Resolve-Path -LiteralPath $App).Path
$Photos = (Resolve-Path -LiteralPath $Photos).Path
$verified = Get-Content -LiteralPath "$PSScriptRoot/../verified.json" -Raw -Encoding utf8 | ConvertFrom-Json
$cases = Get-Content -LiteralPath "$PSScriptRoot/../casa_cases.json" -Raw -Encoding utf8 | ConvertFrom-Json
$run = Join-Path $env:TEMP ("casa-replay-" + [guid]::NewGuid())
$work = (New-Item -ItemType Directory -Path "$run/work" -Force).FullName
$rows = foreach ($board in $cases.boards) {
    $day = $board.date
    $review = $verified.$day._Bxebxon
    $id = $review.post.Split('/')[-1]
    $photo = Join-Path $Photos "$id.jpg"
    if ($review.post -ne $board.post -or $review.slide -ne $board.slide -or $review.menu -ne $board.menu) {
        throw "Review mismatch $day"
    }
    if (!(Test-Path -LiteralPath $photo)) {
        $photo = Join-Path $Photos "$day.jpg"
    }
    if ((Get-FileHash -LiteralPath $photo).Hash -ne $board.sha256) { throw "Photo mismatch $day" }
    [IO.File]::Copy($photo, (Join-Path $work "$day.jpg"))
    [ordered]@{date=$day;post=$review.post;slide=$review.slide;menu=$review.menu}
}
Copy-Item -LiteralPath "$PSScriptRoot/../casa_cases.json" -Destination $run
ConvertTo-Json -InputObject @($rows) | Set-Content -LiteralPath "$work/casa-fixtures.json" -Encoding utf8
$check = Start-Process -FilePath $App -ArgumentList casacheck -WorkingDirectory $run -WindowStyle Hidden -PassThru -Wait
Get-Content -LiteralPath "$work/casa-log.txt" -Encoding utf8
if ($check.ExitCode) { throw "Casa replay failed ($($check.ExitCode))" }
Write-Output $run
