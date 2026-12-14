# Run from a clone with Docker Compose, or from the extracted delivery package after docker load.
param([ValidateSet('up','stop','ps','restart')][string]$Action = 'up')
$ErrorActionPreference = 'Stop'
$settingsFile = Join-Path $PSScriptRoot '.env.demo'
$compose = @('compose', '--project-name', 'heritagetrail-demo', '--env-file', $settingsFile,
    '--file', (Join-Path $PSScriptRoot 'compose.yaml'))

# Keep this local assessment separate from existing Compose projects and their settings.
if (!(Test-Path -LiteralPath $settingsFile)) {
    if ($Action -ne 'up') { throw 'Run demo.ps1 first.' }
    $bytes = New-Object byte[] 32
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $secret = [BitConverter]::ToString($bytes).Replace('-', '')
    $lines = @('HT_DEMO_SEED=true', 'HT_S3_KEY=heritagetrail-demo', "HT_S3_SECRET=$secret")
    # CreateNew prevents a simultaneous start from replacing an existing storage key.
    $stream = [IO.File]::Open($settingsFile, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try {
        $data = [Text.Encoding]::ASCII.GetBytes(($lines -join "`n") + "`n")
        $stream.Write($data, 0, $data.Length)
    } finally { $stream.Dispose() }
}

# Shell variables override --env-file. Isolate them for this command and restore them on exit.
$saved = @{}
try {
    foreach ($key in 'HT_S3_KEY','HT_S3_SECRET','HT_ADMIN_EMAIL','HT_ADMIN_PASSWORD','HT_DEMO_SEED') {
        if (Test-Path -LiteralPath "Env:$key") {
            $saved[$key] = [Environment]::GetEnvironmentVariable($key)
            Remove-Item -LiteralPath "Env:$key"
        }
    }
    if ($Action -eq 'up') {
        $mode = if (Test-Path (Join-Path $PSScriptRoot 'docker/Dockerfile.api')) { '--build' } else { '--no-build' }
        docker @compose up $mode -d --wait --wait-timeout 180
    } else {
        docker @compose $Action
    }
    if ($LASTEXITCODE -ne 0) { throw "Docker Compose failed ($Action). Check Docker, available ports and .env.demo." }
    if ($Action -eq 'up') {
        Write-Output 'Web http://127.0.0.1:3200   Admin http://127.0.0.1:5382/auth/login   Mail http://127.0.0.1:8225'
    }
} finally {
    foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key]) }
}
