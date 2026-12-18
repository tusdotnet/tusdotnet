# Run the shared test suite in every integration project when running the full matrix.
$env:IncludeSharedTests = "true"

$net6sdk = "6.0";
$net10sdk = "10.0"

# Test projects and the runtimes that are run using the .NET 6 SDK (older runtimes
# do not work with the .NET 7+ SDK) and the .NET 10 SDK respectively.
$testProjects = @(
    @{
        Project = "tusdotnet.tests.usetus"
        RuntimesOnNet6 = "net452", "netcoreapp2.1", "netcoreapp2.2", "netcoreapp3.0"
        RuntimesOnNet10 = "netcoreapp3.1", "net6.0", "net7.0", "net8.0", "net9.0", "net10.0"
    },
    @{
        Project = "tusdotnet.tests.maptus"
        RuntimesOnNet6 = @()
        RuntimesOnNet10 = "netcoreapp3.1", "net6.0", "net7.0", "net8.0", "net9.0", "net10.0"
    },
    @{
        Project = "tusdotnet.tests.protocolhandler.controller"
        RuntimesOnNet6 = @()
        RuntimesOnNet10 = "net6.0", "net8.0", "net10.0"
    },
    @{
        Project = "tusdotnet.tests.protocolhandler.minimalapi"
        RuntimesOnNet6 = @()
        RuntimesOnNet10 = "net6.0", "net8.0", "net10.0"
    }
);

$sourceDirectory = $PSScriptRoot

Push-Location $sourceDirectory
try {
    Function RunTests([string]$project, [string]$sdkVersion, [string[]]$runtimes)
    {
        if ($runtimes.Count -eq 0) {
            return
        }

        Write-Host "Going to run tests for ""$runtimes"" in $project using SDK $sdkVersion"

        Push-Location (Join-Path $sourceDirectory $project)
        try {
            dotnet new globaljson --sdk-version $sdkVersion --force | Out-Null
            if ($LASTEXITCODE -ne 0) {
                throw "Failed to create global.json for SDK $sdkVersion in $project with exit code $LASTEXITCODE."
            }

            foreach ($item in $runtimes) {
                dotnet test -c Release -v m --nologo --no-build -f $item
                if ($LASTEXITCODE -ne 0) {
                    throw "Tests failed for $project on $item with exit code $LASTEXITCODE."
                }
            }
        }
        finally {
            Remove-Item -Force .\global.json -ErrorAction SilentlyContinue | Out-Null
            Pop-Location
        }
    }

    # Build all once as this will still build for all runtimes. Ignore warning that some runtimes are EOL, contains known issues and that .NET Standard 1.3 is not recommended.
    dotnet build -c release -v q -nowarn:NETSDK1138 -nowarn:NU1902 -nowarn:NU1903 -nowarn:NETSDK1215 -nowarn:NU1904
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed with exit code $LASTEXITCODE."
    }

    # Older runtimes (<3.0) need the .NET 6 SDK as the .NET 7+ SDK does not work with them:
    # Unhandled Exception: System.IO.FileLoadException: Could not load file or assembly 'System.Runtime, Version=4.2.2.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a'. The located assembly's manifest definition does not match the assembly reference. (Exception from HRESULT: 0x80131040)
    foreach ($testProject in $testProjects) {
        RunTests $testProject.Project $net6sdk $testProject.RuntimesOnNet6
        RunTests $testProject.Project $net10sdk $testProject.RuntimesOnNet10
    }
}
finally {
    Pop-Location
}
