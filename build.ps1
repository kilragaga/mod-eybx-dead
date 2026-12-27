param(
    [string]$GameDirectory = 'C:\SteamLibrary\steamapps\common\NoRestForTheWicked',
    [string]$DotnetPath = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.build/dotnet-home'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.build/nuget-packages'
$env:APPDATA = Join-Path $PSScriptRoot '.build/appdata'
$env:LOCALAPPDATA = Join-Path $PSScriptRoot '.build/localappdata'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
& $DotnetPath build (Join-Path $PSScriptRoot 'src/Necromancer.Experimental/Necromancer.Experimental.csproj') -c Release -o (Join-Path $PSScriptRoot '.build/mod') --configfile (Join-Path $PSScriptRoot 'NuGet.Config') "-p:GameDirectory=$GameDirectory" --nologo
if ($LASTEXITCODE -ne 0) { throw 'Mod build failed' }
