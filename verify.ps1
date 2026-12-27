param(
    [string]$GameDirectory = 'C:\SteamLibrary\steamapps\common\NoRestForTheWicked',
    [string]$DotnetPath = 'dotnet'
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1') -GameDirectory $GameDirectory -DotnetPath $DotnetPath
$config = Join-Path $PSScriptRoot 'NuGet.Config'
$test = Join-Path $PSScriptRoot 'tests/AutoTests/AutoTests.csproj'
& $DotnetPath restore $test --configfile $config
if ($LASTEXITCODE -ne 0) { throw 'Test restore failed' }
& $DotnetPath run --project $test --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Policy regression tests failed' }
& $DotnetPath build (Join-Path $PSScriptRoot 'tools/ApiAudit/ApiAudit.csproj') -c Release --configfile $config "-p:GameDirectory=$GameDirectory" --nologo
if ($LASTEXITCODE -ne 0) { throw 'API audit build failed' }
& $DotnetPath (Join-Path $PSScriptRoot 'tools/ApiAudit/bin/Release/net8.0/ApiAudit.dll') (Join-Path $PSScriptRoot '.build/mod/Necromancer.Experimental.dll') (Join-Path $GameDirectory 'MelonLoader/Il2CppAssemblies')
if ($LASTEXITCODE -ne 0) { throw 'API audit failed' }
$legacy = Join-Path $PSScriptRoot 'releases/0.5.1/Mods/Necromancer.Experimental.dll'
if (Test-Path -LiteralPath $legacy) {
    $regression = & $DotnetPath (Join-Path $PSScriptRoot 'tools/ApiAudit/bin/Release/net8.0/ApiAudit.dll') $legacy (Join-Path $GameDirectory 'MelonLoader/Il2CppAssemblies')
    if ($LASTEXITCODE -ne 1 -or ($regression -join "`n") -notmatch 'truncated inline buffer:.*HeroComponent') {
        throw 'API audit regression: previous unsafe HeroComponent copy was not detected'
    }
    Write-Output 'PASS API audit rejects the unsafe HeroComponent inline-buffer copy in prior 0.5.1 release.'
}
