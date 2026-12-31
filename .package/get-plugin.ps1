<#
.SYNOPSIS
    Downloads plugin packages, including all their dependencies, into plugin folders.

.DESCRIPTION
    Each package is placed in a sub-folder of the output folder, which can be used as the `PluginFolder` of
    Shuttle.Plugins. The sub-folder has the name of the package, and is replaced when it already exists.

    The script is intended for use when an application is packaged or deployed, e.g. in a CI/CD pipeline. It requires the
    .NET SDK and access to the NuGet sources; the application itself requires neither.

.PARAMETER Package
    One or more package names, e.g. Shuttle.Hopper.RabbitMQ.

.PARAMETER Version
    The exact version of the packages. Run the script again for packages that have another version. A NuGet version range or floating version may also be used.

.PARAMETER OutputFolder
    The folder that contains the plugin folders; defaults to `plugins` in the current folder.

.PARAMETER Runtime
    Only includes the files for the given runtime identifier, e.g. linux-x64. The files for all platforms are included
    when this is not specified.

.PARAMETER Source
    One or more NuGet sources to use in addition to those that have been configured.

.PARAMETER Framework
    The target framework of the application; defaults to net10.0.

.EXAMPLE
    ./get-plugin.ps1 -Package Shuttle.Hopper.RabbitMQ -Version 24.0.0

.EXAMPLE
    ./get-plugin.ps1 -Package Shuttle.Hopper.RabbitMQ,Shuttle.Hopper.Kafka -Version 24.0.0 -OutputFolder ./deployment/plugins -Runtime linux-x64
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string[]]$Package,
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$OutputFolder = 'plugins',
    [string]$Runtime,
    [string[]]$Source,
    [string]$Framework = 'net10.0'
)

$ErrorActionPreference = 'Stop'

function ConvertTo-Xml([string]$Value) {
    return [System.Security.SecurityElement]::Escape($Value)
}

# An array is passed as a single value when the script is started using `pwsh -File`.
$packages = @($Package | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$sources = @($Source | Where-Object { $_ } | ForEach-Object { $_ -split '[,;]' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })

foreach ($name in $packages) {
    if ($name -notmatch '^[A-Za-z0-9_][A-Za-z0-9_.-]*$') {
        throw "'$name' is not a valid package name."
    }
}

# NuGet would otherwise use the next available version when the one that is requested does not exist.
$versionRange = if ($Version -match '[*,\[\]()]') { $Version } else { "[$Version]" }

$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputFolder)
$workPath = Join-Path $outputPath ".get-plugin-$([Guid]::NewGuid().ToString('N'))"

try {
    foreach ($name in $packages) {
        $pluginPath = Join-Path $outputPath $name
        $projectPath = Join-Path $workPath $name
        $publishPath = Join-Path $projectPath 'publish'

        if ((Test-Path -LiteralPath $pluginPath) -and
            -not (Test-Path -LiteralPath (Join-Path $pluginPath "$name.dll")) -and
            @(Get-ChildItem -LiteralPath $pluginPath -Force).Count -gt 0) {
            throw "The folder '$pluginPath' exists but does not contain '$name.dll', so it will not be replaced."
        }

        Write-Host "Downloading '$name' version '$Version'..."

        New-Item -ItemType Directory -Force -Path $projectPath | Out-Null

        # Prevents the settings of a repository that contains the output folder from being applied.
        foreach ($file in 'Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props') {
            Set-Content -LiteralPath (Join-Path $projectPath $file) -Value '<Project />'
        }

        Set-Content -LiteralPath (Join-Path $projectPath 'Plugin.csproj') -Value @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>$(ConvertTo-Xml $Framework)</TargetFramework>
    <DebugType>none</DebugType>
    <RestoreAdditionalProjectSources>$(ConvertTo-Xml ($sources -join ';'))</RestoreAdditionalProjectSources>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="$name" Version="$(ConvertTo-Xml $versionRange)" />
  </ItemGroup>
</Project>
"@

        $arguments = @('publish', (Join-Path $projectPath 'Plugin.csproj'), '--configuration', 'Release', '--output', $publishPath, '--nologo', '--verbosity', 'quiet')

        if ($Runtime) {
            $arguments += @('--runtime', $Runtime, '--self-contained', 'false')
        }

        & dotnet @arguments | Out-Host

        if ($LASTEXITCODE -ne 0) {
            throw "Could not download '$name' version '$Version'."
        }

        if (-not (Test-Path -LiteralPath (Join-Path $publishPath "$name.dll"))) {
            throw "The package '$name' does not contain '$name.dll'."
        }

        New-Item -ItemType Directory -Force -Path $pluginPath | Out-Null

        Get-ChildItem -LiteralPath $pluginPath -Force | Remove-Item -Recurse -Force

        Get-ChildItem -LiteralPath $publishPath -Force | Copy-Item -Destination $pluginPath -Recurse -Force

        Write-Host "Created '$pluginPath'."
    }
}
finally {
    if (Test-Path -LiteralPath $workPath) {
        Remove-Item -LiteralPath $workPath -Recurse -Force
    }
}
