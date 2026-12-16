param([switch]$CheckNow,[string]$GitExecutable)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$api = 'https://api.github.com/repos/szzelln/gasan-lunch-menus/actions/workflows/menu.yml'
$now = [DateTimeOffset]::UtcNow.ToOffset([TimeSpan]::FromHours(9))
if (!$CheckNow -and ($now.TimeOfDay -lt [TimeSpan]::FromHours(8) -or
    $now.TimeOfDay -ge [TimeSpan]::Parse('20:31'))) { return }

# Use the existing Windows GitHub sign-in for this request only.
$env:GIT_TERMINAL_PROMPT = '0'
$env:GCM_INTERACTIVE = 'Never'
$git = if ($GitExecutable -and (Test-Path -LiteralPath $GitExecutable)) {
    $GitExecutable
} else {
    (Get-Command git.exe -ErrorAction SilentlyContinue).Source
}
if (!$git) {
    $git = Join-Path $env:ProgramFiles 'Git\cmd\git.exe'
    if (!(Test-Path -LiteralPath $git)) {
        $runtime = Get-AppxPackage -Name OpenAI.CodexPrimaryRuntime |
            Sort-Object Version -Descending | Select-Object -First 1
        if (!$runtime) { throw 'Git is unavailable.' }
        $git = Join-Path $runtime.InstallLocation 'dependencies\native\git\cmd\git.exe'
    }
}
$credential = ("protocol=https`nhost=github.com`n`n" | & $git credential fill) | ConvertFrom-StringData
if (!$credential.password) { throw 'GitHub sign-in is unavailable.' }
$githubHeaders = @{
    Authorization = "Bearer $($credential.password)"
    Accept = 'application/vnd.github+json'
    'X-GitHub-Api-Version' = '2022-11-28'
}
$runs = Invoke-RestMethod "${api}/runs?branch=main&per_page=10" -Headers $githubHeaders -TimeoutSec 10
if ($runs.workflow_runs | Where-Object { $_.status -in 'queued','in_progress','pending','waiting','requested' }) { return }

$params = @{
    Uri = "$api/dispatches"
    Headers = $githubHeaders
    Method = 'Post'
    ContentType = 'application/json'
    Body = '{"ref":"main"}'
    MaximumRedirection = 0
    UseBasicParsing = $true
    TimeoutSec = 20
}
$response = Invoke-WebRequest @params
if ($response.StatusCode -ne 204) { throw 'The menu workflow was not started.' }
Write-Output 'Menu collection requested.'
