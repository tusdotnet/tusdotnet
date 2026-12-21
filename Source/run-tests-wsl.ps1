[CmdletBinding()]
param(
    [string[]]$Projects,
    [string[]]$Runtimes = @("net10.0")
)

$arguments = @{
    Wsl = $true
    Runtimes = $Runtimes
}

if ($Projects) {
    $arguments.Projects = $Projects
}

& (Join-Path $PSScriptRoot "run-tests.ps1") @arguments
