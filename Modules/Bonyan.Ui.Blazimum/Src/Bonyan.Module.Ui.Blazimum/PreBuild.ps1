$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    # Install the exact locked dependency set on a clean checkout or after a lockfile change.
    $lockHash = (Get-FileHash package-lock.json -Algorithm SHA256).Hash
    $stamp = 'node_modules/.bonyan-lock.sha256'
    $sass = Join-Path $PSScriptRoot 'node_modules/.bin/sass.cmd'
    $tailwind = Join-Path $PSScriptRoot 'node_modules/.bin/tailwindcss.cmd'
    if (!(Test-Path $stamp) -or !(Test-Path $sass) -or !(Test-Path $tailwind) -or
        (Get-Content $stamp -Raw).Trim() -ne $lockHash) {
        & npm ci --no-fund
        if ($LASTEXITCODE -ne 0) { throw "npm ci failed ($LASTEXITCODE)." }
        [IO.File]::WriteAllText((Join-Path $PSScriptRoot $stamp), $lockHash)
    }

    function Convert-Stylesheet([string]$InputFile, [string]$OutputFile) {
        $temporary = Join-Path ([IO.Path]::GetTempPath()) ('bonyan-css-' + [Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory $temporary | Out-Null
        try {
            $intermediate = Join-Path $temporary 'sass.css'
            $compiled = Join-Path $temporary 'tailwind.css'
            & $sass --no-source-map --load-path "$PSScriptRoot/Styles" $InputFile $intermediate
            if ($LASTEXITCODE -ne 0) { throw "Sass failed for $InputFile ($LASTEXITCODE)." }
            & $tailwind -c "$PSScriptRoot/tailwind.config.js" -i $intermediate -o $compiled
            if ($LASTEXITCODE -ne 0) { throw "Tailwind failed for $InputFile ($LASTEXITCODE)." }
            New-Item -ItemType Directory -Force (Split-Path $OutputFile) | Out-Null
            Copy-Item $compiled $OutputFile -Force
            Write-Host "Compiled $OutputFile"
        }
        finally {
            Remove-Item -LiteralPath $temporary -Recurse -Force
        }
    }

    Get-ChildItem 'Components','Bases','Feedback','Shell' -Recurse -File -Filter '*.razor.scss' |
        ForEach-Object {
            Convert-Stylesheet $_.FullName ($_.FullName -replace '\.razor\.scss$', '.razor.css')
        }
    Convert-Stylesheet (Join-Path $PSScriptRoot 'Styles/tailwind.scss') (Join-Path $PSScriptRoot 'wwwroot/css/blazimum.css')
}
finally {
    Pop-Location
}