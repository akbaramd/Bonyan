# Pack the explicit release manifest into a fresh staging directory.
# PackOnly performs every validation without accessing the NuGet publishing key.
param(
    [switch]$PackOnly,
    [switch]$FrameworkOnly,
    [switch]$ModulesOnly,
    [switch]$TemplateOnly,
    [string]$OutputDirectory,
    [string]$RestoreSource
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$manifest = Join-Path $root 'Bonyan.Upload.slnf'
$source = 'https://api.nuget.org/v3/index.json'
$all = -not ($FrameworkOnly -or $ModulesOnly -or $TemplateOnly)
if ($RestoreSource -and -not $PackOnly) { throw "Custom restore sources are allowed only for PackOnly." }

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
        (($all -or $FrameworkOnly) -and $_ -match '^Framework[\\/]Src[\\/]') -or
        (($all -or $ModulesOnly) -and $_ -match '^Modules[\\/]')
    })

    if ($selected.Count -gt 0) {
        $restoreArguments = @('restore', $manifest)
        if ($RestoreSource) { $restoreArguments += @('--source', $RestoreSource, '-p:NuGetAudit=false') }
        Invoke-Dotnet $restoreArguments
        Invoke-Dotnet @('build', $manifest, '-c', 'Release', '--no-restore', '-p:GeneratePackageOnBuild=false')
        foreach ($project in $selected) {
            Invoke-Dotnet @('pack', $project, '-c', 'Release', '--no-build', '--no-restore', '-o', $stage)
        }
    }
    if ($all -or $TemplateOnly) {
        $template = 'Templates/Bonyan.Template.csproj'
        $restoreArguments = @('restore', $template)
        if ($RestoreSource) { $restoreArguments += @('--source', $RestoreSource, '-p:NuGetAudit=false') }
        Invoke-Dotnet $restoreArguments
        Invoke-Dotnet @('pack', $template, '-c', 'Release', '--no-restore', '-o', $stage)
    }

    $packages = @(Get-ChildItem -LiteralPath $stage -Filter '*.nupkg' -File)
    $expected = $selected.Count + [int]($all -or $TemplateOnly)
    if ($packages.Count -ne $expected -or $expected -eq 0) {
        throw "Expected $expected packages; found $($packages.Count)."
    }

    # Verify coordinated versions and internal dependency closure before any push.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [xml]$versionProps = Get-Content 'package.props' -Raw
    $version = [string]$versionProps.Project.PropertyGroup.Version
    $ids = @{}
    $dependencies = @()
    foreach ($package in $packages) {
        $archive = [IO.Compression.ZipFile]::OpenRead($package.FullName)
        try {
            $entry = @($archive.Entries | Where-Object { $_.FullName.EndsWith('.nuspec') })
            if ($entry.Count -ne 1) { throw "Invalid package manifest: $($package.Name)" }
            $reader = [IO.StreamReader]::new($entry[0].Open())
            try { [xml]$nuspec = $reader.ReadToEnd() } finally { $reader.Dispose() }
            $metadata = $nuspec.package.metadata
            $id = [string]$metadata.id
            if ($ids.ContainsKey($id) -or $id -match '^Bonyan\.Layer\.') { throw "Invalid or duplicate package identity: $id" }
            if ([string]$metadata.version -ne $version) { throw "Unexpected version for $id" }
            $ids[$id] = $true
            foreach ($dependency in $nuspec.SelectNodes("//*[local-name()='dependency']")) {
                if ($dependency.id -match '^Bonyan(\.|$)') {
                    if ($dependency.id -match '^Bonyan\.Layer\.') { throw "Obsolete dependency: $($dependency.id)" }
                    $dependencies += @{Owner=$id; Id=[string]$dependency.id; Version=[string]$dependency.version}
                }
            }
        }
        finally { $archive.Dispose() }
    }
    foreach ($dependency in $dependencies) {
        if ($all -and -not $ids.ContainsKey($dependency.Id)) {
            throw "$($dependency.Owner) depends on missing package $($dependency.Id)"
        }
        if ($dependency.Version -notin @($version, "[$version]", "[$version, )")) {
            throw "$($dependency.Owner) depends on $($dependency.Id) at $($dependency.Version), expected $version"
        }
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
