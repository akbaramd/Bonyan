[CmdletBinding()]
param([string]$ResultsDirectory)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $ResultsDirectory) {
    $ResultsDirectory = Join-Path ([IO.Path]::GetTempPath()) ('bonyan-uow-coverage-' + [guid]::NewGuid().ToString('N'))
}
$ResultsDirectory = [IO.Path]::GetFullPath($ResultsDirectory)
if (Test-Path $ResultsDirectory) { throw 'Coverage output directory must be new.' }
dotnet test (Join-Path $root 'Framework/Tests/Bonyan.UnitOfWork.Tests/Bonyan.UnitOfWork.Tests.csproj') --configuration Debug --collect 'XPlat Code Coverage' --results-directory $ResultsDirectory -- "DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Include=[Bonyan.UnitOfWork]*"
if ($LASTEXITCODE -ne 0) { throw 'UnitOfWork tests failed.' }
$reports = @(Get-ChildItem $ResultsDirectory -Recurse -Filter coverage.cobertura.xml)
if ($reports.Count -ne 1) { throw 'Expected exactly one coverage report.' }
[xml]$coverage = Get-Content $reports[0].FullName -Raw
$package = @($coverage.coverage.packages.package | Where-Object name -eq 'Bonyan.UnitOfWork')
if ($package.Count -ne 1 -or @($package[0].classes.class).Count -eq 0) { throw 'UnitOfWork coverage is missing.' }
$lines = [double]::Parse($package[0].'line-rate', [Globalization.CultureInfo]::InvariantCulture)
$branches = [double]::Parse($package[0].'branch-rate', [Globalization.CultureInfo]::InvariantCulture)
Write-Host "UnitOfWork: lines=$($lines * 100)% branches=$($branches * 100)%"
Write-Host "Report: $($reports[0].FullName)"
$rootCoverage = $coverage.coverage
Write-Host "Lines: $($rootCoverage.'lines-covered') / $($rootCoverage.'lines-valid'); branches: $($rootCoverage.'branches-covered') / $($rootCoverage.'branches-valid')"
if ($lines -ne 1 -or $branches -ne 1 -or
    @($rootCoverage.packages.package).Count -ne 1 -or
    [int]$rootCoverage.'lines-valid' -le 0 -or [int]$rootCoverage.'branches-valid' -le 0 -or
    $rootCoverage.'lines-covered' -ne $rootCoverage.'lines-valid' -or
    $rootCoverage.'branches-covered' -ne $rootCoverage.'branches-valid') { throw 'UnitOfWork requires 100% line and branch coverage.' }
