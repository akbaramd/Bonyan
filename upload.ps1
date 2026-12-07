# Pack the explicit release manifest into a fresh staging directory.
# PackOnly performs every validation without accessing the NuGet publishing key.
param(
    [switch]$PackOnly,
    [switch]$FrameworkOnly,
    [switch]$ModulesOnly,
    [switch]$TemplateOnly,
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$manifest = Join-Path $root 'Bonyan.Upload.slnf'
$source = 'https://api.nuget.org/v3/index.json'
$all = -not ($FrameworkOnly -or $ModulesOnly -or $TemplateOnly)

function Invoke-Dotnet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments[0]) failed with exit code $LASTEXITCODE."
    }
}

if (-not $PackOnly -and [string]::IsNullOrWhiteSpace($env:NugetKey)) {
    throw 'Set NugetKey or use -PackOnly.'
}

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('bonyan-release-' + [Guid]::NewGuid().ToString('N'))
}
$stage = [IO.Path]::GetFullPath($OutputDirectory)
if ((Test-Path $stage) -and @(Get-ChildItem -LiteralPath $stage -Force).Count -ne 0) {
    throw "Package staging directory must be empty: $stage"
}
New-Item -ItemType Directory -Force $stage | Out-Null

Push-Location $root
try {
    $release = Get-Content $manifest -Raw | ConvertFrom-Json
    $projects = @($release.solution.projects)
    foreach ($project in $projects) {
        if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
            throw "Release manifest contains a missing project: $project"
        }
    }

    $selected = @($projects | Where-Object {
        ($all -or $FrameworkOnly) -and $_ -match '^Framework[\\/]Src[\\/]' -or
        ($all -or $ModulesOnly) -and $_ -match '^Modules[\\/]'
    })

    if ($selected.Count -gt 0) {
        Invoke-Dotnet @('restore', $manifest)
        Invoke-Dotnet @('build', $manifest, '-c', 'Release', '--no-restore', '-p:GeneratePackageOnBuild=false')
        foreach ($project in $selected) {
            Invoke-Dotnet @('pack', $project, '-c', 'Release', '--no-build', '--no-restore', '-o', $stage)
        }
    }
    if ($all -or $TemplateOnly) {
        Invoke-Dotnet @('pack', 'Templates/Bonyan.Template.csproj', '-c', 'Release', '-o', $stage)
    }

    $packages = @(Get-ChildItem -LiteralPath $stage -Filter '*.nupkg' -File)
    $expected = $selected.Count + [int]($all -or $TemplateOnly)
    if ($packages.Count -ne $expected -or $expected -eq 0) {
        throw "Expected $expected packages; found $($packages.Count)."
    }

    # Publish only the validated current batch, never stale bin/Release artifacts.
    if (-not $PackOnly) {
        foreach ($package in $packages) {
            & dotnet nuget push $package.FullName --source $source --api-key $env:NugetKey --skip-duplicate
            if ($LASTEXITCODE -ne 0) {
                throw "NuGet push failed for $($package.Name)."
            }
        }
    }
    Write-Host "Validated $($packages.Count) packages in $stage"
}
finally {
    Pop-Location
}
