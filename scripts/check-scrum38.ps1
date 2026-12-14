param(
    [string]$SqlConnection,
    [string]$ArtifactsPath
)

$ErrorActionPreference = 'Stop'
$workspace = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (!$ArtifactsPath) {
    $ArtifactsPath = Join-Path (Split-Path $workspace -Parent) 'a38-review'
}
$artifacts = [IO.Path]::GetFullPath($ArtifactsPath)
$checks = Join-Path $artifacts 'bin\CyberManagement.API.Checks\debug\CyberManagement.API.Checks.dll'
$priorConnection = $env:AUTH_CHECKS_SQL_CONNECTION

function Invoke-ReviewStep([string]$executable, [string[]]$arguments) {
    & $executable @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Review step failed ($LASTEXITCODE): $executable $($arguments -join ' ')"
    }
}

Push-Location $workspace
try {
    # Only an explicit test SQL connection enables database creation and cleanup.
    $env:AUTH_CHECKS_SQL_CONNECTION = $SqlConnection
    Invoke-ReviewStep '.\scripts\dotnet-local.cmd' @('build', 'Backend\CyberManagement.slnx', '--artifacts-path', $artifacts)
    Invoke-ReviewStep '.\scripts\npm-local.cmd' @('--prefix', 'frontend', 'ci', '--include=dev')
    Invoke-ReviewStep '.\scripts\npm-local.cmd' @('--prefix', 'frontend', 'run', 'build')
    Invoke-ReviewStep '.\scripts\npm-local.cmd' @('--prefix', 'frontend', 'run', 'test:zalopay-payments')
    Invoke-ReviewStep '.\scripts\dotnet-local.cmd' @($checks, '--zalopay-gateway-checks')

    if ($SqlConnection) {
        foreach ($suite in '--order-zalopay-only', '--order-cancellations-only', '--settlement-only') {
            Invoke-ReviewStep '.\scripts\dotnet-local.cmd' @($checks, $suite)
        }
    } else {
        Write-Host 'SQL suites skipped. Pass -SqlConnection for the isolated database checks.'
    }
    Invoke-ReviewStep '.\scripts\dotnet-local.cmd' @($checks)
    Write-Host 'SCRUM-38 review checks completed. ZaloPay tests used fixtures.'
}
finally {
    $env:AUTH_CHECKS_SQL_CONNECTION = $priorConnection
    Pop-Location
}
