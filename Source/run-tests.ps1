[CmdletBinding()]
param(
    [switch]$Wsl,
    [string[]]$Projects,
    [string[]]$Runtimes
)

$env:IncludeSharedTests = "true"

$testStats = @()

Function Get-TrxSummary([string]$trxPath) {
    if (-not (Test-Path $trxPath)) {
        return $null
    }

    try {
        [xml]$trx = Get-Content -Raw -Path $trxPath
        $counters = $trx.SelectSingleNode(
            "//*[local-name()='ResultSummary']/*[local-name()='Counters']"
        )

        if (-not $counters) {
            return $null
        }

        return [pscustomobject]@{
            Total = [int]$counters.total
            Passed = [int]$counters.passed
            Skipped = [int]$counters.notExecuted
        }
    }
    catch {
        return $null
    }
}

Function Write-TestSummary {
    if ($testStats.Count -eq 0) {
        return
    }

    Write-Host ""
    Write-Host "Test summary" -ForegroundColor Cyan
    $testStats |
        Format-Table @(
            @{ Label = 'Project'; Expression = { $_.Project } },
            @{ Label = 'Runtime'; Expression = { $_.Runtime } },
            @{ Label = 'SDK'; Expression = { $_.SDK } },
            @{ Label = 'Passed'; Expression = { $_.Passed }; Alignment = 'Right' },
            @{ Label = 'Skipped'; Expression = { $_.Skipped }; Alignment = 'Right' },
            @{ Label = 'Total'; Expression = { $_.Total }; Alignment = 'Right' },
            @{ Label = 'Time'; Expression = { $_.Duration.ToString('hh\:mm\:ss\.fff') }; Alignment = 'Right' }
        ) |
        Out-String -Width 4096 |
        Write-Host

    $totalPassed = ($testStats | Measure-Object -Property Passed -Sum).Sum
    $totalSkipped = ($testStats | Measure-Object -Property Skipped -Sum).Sum
    $totalTests = ($testStats | Measure-Object -Property Total -Sum).Sum
    $totalTime = [TimeSpan]::Zero
    foreach ($stat in $testStats) {
        $totalTime += $stat.Duration
    }

    Write-Host (
        "Total: {0} passed, {1} skipped ({2} tests) in {3}" -f
        $totalPassed, $totalSkipped, $totalTests, $totalTime.ToString('hh\:mm\:ss\.fff')
    )
    Write-Host ""
}

Function Get-InstalledDotnetSdks {
    $sdks = @()

    foreach ($line in (& dotnet --list-sdks)) {
        if ($line -match '^(?<version>\d+\.\d+\.\d+)') {
            $sdks += [version]$Matches['version']
        }
    }

    return $sdks
}

Function Get-WslInstalledDotnetSdks {
    $sdks = @()
    $output = & wsl -- bash -c "dotnet --list-sdks"
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to list .NET SDKs in WSL with exit code $LASTEXITCODE."
    }

    foreach ($line in $output) {
        if ($line -match '^(?<version>\d+\.\d+\.\d+)') {
            $sdks += [version]$Matches['version']
        }
    }

    return $sdks
}

Function Convert-ToWslPath([string]$windowsPath) {
    $normalized = $windowsPath -replace '\\', '/'
    if ($normalized -notmatch '^([A-Za-z]):(/.*)?$') {
        throw "Path '$windowsPath' cannot be converted to a WSL path because it is not on a drive letter."
    }

    return "/mnt/$($Matches[1].ToLower())$($Matches[2])"
}

Function Write-FailedTests([string]$trxPath) {
    if (-not (Test-Path $trxPath)) {
        Write-Host "No TRX result file was produced; the test host may have crashed." -ForegroundColor Red
        return
    }

    try {
        [xml]$trx = Get-Content -Raw -Path $trxPath
        $failedTests = @(
            $trx.SelectNodes("//*[local-name()='UnitTestResult']") | Where-Object {
                $_.outcome -in @('Failed', 'Error', 'Timeout', 'Aborted')
            }
        )

        if ($failedTests.Count -eq 0) {
            Write-Host "No individual failed tests were reported in the TRX file; the test host may have crashed." -ForegroundColor Red
            return
        }

        Write-Host "Failed tests:" -ForegroundColor Red
        foreach ($test in $failedTests) {
            Write-Host "  - $($test.testName)" -ForegroundColor Red
        }
    }
    catch {
        Write-Host "Could not read failed tests from $trxPath : $_" -ForegroundColor Yellow
    }
}

Function Add-TestResult {
    param(
        [string]$Project,
        [string]$Runtime,
        [string]$SdkVersion,
        [string]$TrxPath,
        [TimeSpan]$Duration,
        [int]$ExitCode
    )

    $summary = Get-TrxSummary $TrxPath
    $script:testStats += [pscustomobject]@{
        Project = $Project
        Runtime = $Runtime
        SDK = $SdkVersion
        Passed = if ($summary) { $summary.Passed } else { 0 }
        Skipped = if ($summary) { $summary.Skipped } else { 0 }
        Total = if ($summary) { $summary.Total } else { 0 }
        Duration = $Duration
    }

    if ($ExitCode -ne 0) {
        Write-Host "Tests failed for $Project on $Runtime with exit code $ExitCode." -ForegroundColor Red
        Write-FailedTests $TrxPath
        throw "Tests failed for $Project on $Runtime with exit code $ExitCode."
    }
}

Function Invoke-LocalTests {
    param(
        [string]$Project,
        [string]$SdkVersion,
        [string[]]$RuntimeList
    )

    if ($RuntimeList.Count -eq 0) {
        return
    }

    Write-Host "Going to run tests for ""$RuntimeList"" in $Project using SDK $SdkVersion"

    Push-Location (Join-Path $sourceDirectory $Project)
    try {
        dotnet new globaljson --sdk-version $SdkVersion --force | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to create global.json for SDK $SdkVersion in $Project with exit code $LASTEXITCODE."
        }

        New-Item -ItemType Directory -Force -Path $resultsDirectory | Out-Null

        foreach ($item in $RuntimeList) {
            $trxFileName = "$Project-$item.trx"
            $trxPath = Join-Path $resultsDirectory $trxFileName
            Remove-Item -Force $trxPath -ErrorAction SilentlyContinue

            $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
            dotnet test -c Release -v m --nologo --no-build -f $item --results-directory $resultsDirectory --logger "trx;LogFileName=$trxFileName"
            $exitCode = $LASTEXITCODE
            $stopwatch.Stop()

            Add-TestResult -Project $Project -Runtime $item -SdkVersion $SdkVersion -TrxPath $trxPath -Duration $stopwatch.Elapsed -ExitCode $exitCode
        }
    }
    finally {
        Remove-Item -Force .\global.json -ErrorAction SilentlyContinue | Out-Null
        Pop-Location
    }
}

Function Invoke-WslTests {
    param(
        [string]$Project,
        [string]$SdkVersion,
        [string[]]$RuntimeList
    )

    if ($RuntimeList.Count -eq 0) {
        return
    }

    Write-Host "Going to run tests for ""$RuntimeList"" in $Project using SDK $SdkVersion in WSL"

    $projectPath = "$wslSourcePath/$Project"
    New-Item -ItemType Directory -Force -Path $resultsDirectory | Out-Null

    foreach ($runtime in $RuntimeList) {
        $trxFileName = "$Project-$runtime.trx"
        $trxPath = Join-Path $resultsDirectory $trxFileName
        Remove-Item -Force $trxPath -ErrorAction SilentlyContinue

        $bashCommand = "cd '$projectPath' && trap 'rm -f global.json' EXIT && dotnet new globaljson --sdk-version $SdkVersion --force > /dev/null && mkdir -p '$wslResultsPath' && dotnet test -c Release -v m --nologo --no-build -f $runtime --results-directory '$wslResultsPath' --logger 'trx;LogFileName=$trxFileName' -p:AllowMissingPrunePackageData=true"

        $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
        & wsl -- bash -c $bashCommand
        $exitCode = $LASTEXITCODE
        $stopwatch.Stop()

        Add-TestResult -Project $Project -Runtime $runtime -SdkVersion $SdkVersion -TrxPath $trxPath -Duration $stopwatch.Elapsed -ExitCode $exitCode
    }
}

Function Invoke-Tests {
    param(
        [string]$Project,
        [string]$SdkVersion,
        [string[]]$RuntimeList
    )

    if ($Wsl) {
        Invoke-WslTests -Project $Project -SdkVersion $SdkVersion -RuntimeList $RuntimeList
    }
    else {
        Invoke-LocalTests -Project $Project -SdkVersion $SdkVersion -RuntimeList $RuntimeList
    }
}

Function Build-Locally {
    Write-Host "Building tests"

    # Build all once as this will still build for all runtimes. Ignore warning that some runtimes are EOL, contains known issues and that .NET Standard 1.3 is not recommended.
    dotnet build -c release -v q -nowarn:NETSDK1138 -nowarn:NU1902 -nowarn:NU1903 -nowarn:NETSDK1215 -nowarn:NU1904
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed with exit code $LASTEXITCODE."
    }
}

Function Build-InWsl {
    Write-Host "Building tests in WSL"

    foreach ($testProject in $selectedProjects) {
        $projectPath = "$wslSourcePath/$($testProject.Project)"
        foreach ($runtime in $testProject.Runtimes) {
            $bashCommand = "cd '$projectPath' && trap 'rm -f global.json' EXIT && dotnet new globaljson --sdk-version $modernSdkVersion --force > /dev/null && IncludeSharedTests=true dotnet build -c release -f $runtime -v q --nologo -nowarn:NETSDK1138 -nowarn:NU1902 -nowarn:NU1903 -nowarn:NETSDK1215 -nowarn:NU1904 -nowarn:NU1510 -nowarn:ASPDEPR004 -p:AllowMissingPrunePackageData=true"
            & wsl -- bash -c $bashCommand
            if ($LASTEXITCODE -ne 0) {
                throw "Build failed for $($testProject.Project) on $runtime with exit code $LASTEXITCODE."
            }
        }
    }
}

# Default runtimes and the SDK major version needed to run tests on each runtime.
# Older runtimes (<3.1) need the .NET 6 SDK because .NET 7+ does not work with them.
# For SDK major 10, the highest installed SDK >= 10 is used.
$defaultRuntimes = @(
    @{ Runtime = "net452"; SdkMajor = 6 }
    @{ Runtime = "netcoreapp2.1"; SdkMajor = 6 }
    @{ Runtime = "netcoreapp2.2"; SdkMajor = 6 }
    @{ Runtime = "netcoreapp3.0"; SdkMajor = 6 }
    @{ Runtime = "netcoreapp3.1"; SdkMajor = 10 }
    @{ Runtime = "net6.0"; SdkMajor = 10 }
    @{ Runtime = "net7.0"; SdkMajor = 10 }
    @{ Runtime = "net8.0"; SdkMajor = 10 }
    @{ Runtime = "net9.0"; SdkMajor = 10 }
    @{ Runtime = "net10.0"; SdkMajor = 10 }
)

$runtimeDefinitions = @{}
foreach ($runtime in $defaultRuntimes) {
    $runtimeDefinitions[$runtime.Runtime] = $runtime
}

$testProjects = @(
    @{
        Project = "tusdotnet.tests.usetus"
        Runtimes = "net452", "netcoreapp2.1", "netcoreapp2.2", "netcoreapp3.0", "netcoreapp3.1", "net6.0", "net7.0", "net8.0", "net9.0", "net10.0"
    },
    @{
        Project = "tusdotnet.tests.maptus"
        Runtimes = "netcoreapp3.1", "net6.0", "net7.0", "net8.0", "net9.0", "net10.0"
    },
    @{
        Project = "tusdotnet.tests.protocolhandler.controller"
        Runtimes = "net6.0", "net8.0", "net10.0"
    },
    @{
        Project = "tusdotnet.tests.protocolhandler.minimalapi"
        Runtimes = "net6.0", "net8.0", "net10.0"
    },
    @{
        Project = "tusdotnet.integrationtests"
        Runtimes = "net6.0", "net8.0", "net10.0"
    }
);

$knownProjects = @($testProjects | ForEach-Object { $_.Project })
if ($Projects) {
    $unknownProjects = @($Projects | Where-Object { $_ -notin $knownProjects })
    if ($unknownProjects.Count -gt 0) {
        throw "Unknown project(s): $($unknownProjects -join ', '). Valid projects: $($knownProjects -join ', ')."
    }
}

$availableRuntimes = @($defaultRuntimes | ForEach-Object { $_.Runtime })
if ($Runtimes) {
    $unknownRuntimes = @($Runtimes | Where-Object { $_ -notin $availableRuntimes })
    if ($unknownRuntimes.Count -gt 0) {
        throw "Unknown runtime(s): $($unknownRuntimes -join ', '). Available runtimes: $($availableRuntimes -join ', ')."
    }
}

$selectedRuntimes = @(
    $defaultRuntimes | Where-Object { -not $Runtimes -or $_.Runtime -in $Runtimes }
)
$selectedRuntimeNames = @($selectedRuntimes | ForEach-Object { $_.Runtime })

$selectedProjects = @(
    foreach ($testProject in $testProjects) {
        if ($Projects -and $testProject.Project -notin $Projects) {
            continue
        }

        $projectRuntimes = @(
            $testProject.Runtimes | Where-Object { $_ -in $selectedRuntimeNames }
        )

        if ($projectRuntimes.Count -eq 0) {
            continue
        }

        [pscustomobject]@{
            Project = $testProject.Project
            Runtimes = $projectRuntimes
        }
    }
)

if ($selectedProjects.Count -eq 0) {
    throw "No tests matched the selected projects and runtimes."
}

if ($Runtimes) {
    $matchedRuntimeNames = @(
        $selectedProjects | ForEach-Object { $_.Runtimes } | Sort-Object -Unique
    )
    $unmatchedRuntimes = @($Runtimes | Where-Object { $_ -notin $matchedRuntimeNames })
    if ($unmatchedRuntimes.Count -gt 0) {
        Write-Warning "No selected project targets runtime(s): $($unmatchedRuntimes -join ', ')."
    }
}

$sourceDirectory = (Get-Item $PSScriptRoot).FullName
$resultsDirectory = Join-Path $sourceDirectory "TestResults"
$wslSourcePath = $null
$wslResultsPath = $null
if ($Wsl) {
    $wslSourcePath = Convert-ToWslPath $sourceDirectory
    $wslResultsPath = "$wslSourcePath/TestResults"
}

if ($Wsl) {
    $installedSdks = @(Get-WslInstalledDotnetSdks)
}
else {
    $installedSdks = @(Get-InstalledDotnetSdks)
}

if ($installedSdks.Count -eq 0) {
    if ($Wsl) {
        throw "No .NET SDKs were found in WSL using 'dotnet --list-sdks'."
    }
    throw "No .NET SDKs were found using 'dotnet --list-sdks'."
}

# Building always uses the highest installed SDK >= 10. Tests use the SDK
# configured for each runtime in $defaultRuntimes.
$neededSdkMajors = @(
    (@($selectedRuntimes | ForEach-Object { $_.SdkMajor }) + 10) |
        Sort-Object -Unique
)
$sdkVersionByMajor = @{}
foreach ($sdkMajor in $neededSdkMajors) {
    if ($sdkMajor -ge 10) {
        $sdk = $installedSdks |
            Where-Object { $_.Major -ge $sdkMajor } |
            Sort-Object -Descending |
            Select-Object -First 1
    }
    else {
        $sdk = $installedSdks |
            Where-Object { $_.Major -eq $sdkMajor } |
            Sort-Object -Descending |
            Select-Object -First 1
    }

    if (-not $sdk) {
        if ($Wsl) {
            if ($sdkMajor -eq 6) {
                throw "No .NET 6 SDK is installed in WSL. Older test runtimes require the .NET 6 SDK."
            }
            throw "No .NET SDK $sdkMajor or newer is installed in WSL."
        }
        if ($sdkMajor -eq 6) {
            throw "No .NET 6 SDK is installed. Older test runtimes require the .NET 6 SDK."
        }
        throw "No .NET SDK $sdkMajor or newer is installed. Install a .NET SDK $sdkMajor+ to run the modern test runtimes."
    }

    $sdkVersionByMajor[$sdkMajor] = $sdk.ToString()
}

$modernSdkVersion = $sdkVersionByMajor[10]

foreach ($sdkMajor in ($neededSdkMajors | Sort-Object)) {
    $version = $sdkVersionByMajor[$sdkMajor]
    $target = if ($Wsl) { " in WSL" } else { "" }
    if ($sdkMajor -eq 6) {
        Write-Host "Using .NET SDK $version$target for legacy runtimes"
    }
    else {
        Write-Host "Using .NET SDK $version$target for modern runtimes"
    }
}

Push-Location $sourceDirectory
try {
    if ($Wsl) {
        Build-InWsl
    }
    else {
        Build-Locally
    }

    foreach ($testProject in $selectedProjects) {
        $runtimesBySdkVersion = @{}
        foreach ($runtime in $testProject.Runtimes) {
            $sdkMajor = $runtimeDefinitions[$runtime].SdkMajor
            $sdkVersion = $sdkVersionByMajor[$sdkMajor]
            if (-not $runtimesBySdkVersion.ContainsKey($sdkVersion)) {
                $runtimesBySdkVersion[$sdkVersion] = @()
            }
            $runtimesBySdkVersion[$sdkVersion] += $runtime
        }

        foreach ($sdkVersion in ($runtimesBySdkVersion.Keys | Sort-Object)) {
            Invoke-Tests -Project $testProject.Project -SdkVersion $sdkVersion -RuntimeList ([string[]]$runtimesBySdkVersion[$sdkVersion])
        }
    }

    Write-TestSummary
}
finally {
    Pop-Location
}
