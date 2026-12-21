function setVersionInfo() {
	$assemblyVersion = git describe --abbrev=0 --tags
	$assemblyInformationalVersion = git describe --tags --long
	$file = '.\tusdotnet\Properties\AssemblyInfo.cs'
	$content = Get-Content $file -Raw
	$content = $content -replace '\[assembly: AssemblyInformationalVersion\("[^"]*"\)\]', "[assembly: AssemblyInformationalVersion(""$assemblyVersion, $assemblyInformationalVersion"")]"
	$content = $content -replace '\[assembly: AssemblyVersion\("[^"]*"\)\]', "[assembly: AssemblyVersion(""$assemblyVersion"")]"
	$content = $content -replace '\[assembly: AssemblyFileVersion\("[^"]*"\)\]', "[assembly: AssemblyFileVersion(""$assemblyVersion"")]"
	Set-Content $file $content -Encoding utf8 -NoNewline
}

function removeInternalVisibleTo() {
	# Remove all InternalsVisibleTo attributes regardless of the friend assembly name.
	$file = '.\tusdotnet\Properties\AssemblyInfo.cs'
	$content = Get-Content $file | Where-Object { $_ -notmatch '^\s*\[assembly:\s*InternalsVisibleTo\(' }
	Set-Content $file $content -Encoding utf8
}

function verifyNuget() {
	if (![bool](Get-Command dotnet -errorAction SilentlyContinue)) {
		Throw "Could not find dotnet command"
	}
}

function verifyCode() {

	if ((dotnet tool update csharpier) -like "*updated from version*") {
		throw "A new version of CSharpier exist and has been automatically installed. Format the code before building the nuget"
	}

	dotnet csharpier check .
	if ($LASTEXITCODE -eq 1) {
		throw "CSharpier check failed"
	}
}

function createPackage() {
	Push-Location tusdotnet\
	$version = git describe --abbrev=0 --tags
	& dotnet pack -c Release tusdotnet.csproj /p:Version=$version -o ..\
	Pop-Location
}

function movePackage() {
	Move-Item *.*nupkg ..\tools\
}

function cleanup() {
	# Reset InternalVisibleTo and Assembly version
	& git checkout -- tusdotnet/Properties/AssemblyInfo.cs
}

$toolsLocation = Get-Location

verifyNuget
Write-Host Moving to source folder for build...
Set-Location ..\Source\
Write-Host Verifying source using CSharpier...
verifyCode
Write-Host Setting version info...
setVersionInfo
Write-Host Version info set
Write-Host Removing InternalsVisibleTo attributes...
removeInternalVisibleTo
Write-Host Creating package...
createPackage
movePackage
Write-Host Package created
Write-Host Cleaning up...
cleanup
Write-Host Done!

Set-Location $toolsLocation
