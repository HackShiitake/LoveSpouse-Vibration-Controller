# Builds dist\HapticDeck.exe (one file, nothing else to ship). Use -Test to run the tests first.
param([switch]$Test)
$ErrorActionPreference = 'Stop'
if ($Test) {
    dotnet test "$PSScriptRoot\tests\LoveSpouse.Tests" -c Release -nologo
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
dotnet build "$PSScriptRoot\src\LoveSpouse" -c Release -nologo -v q
if ($LASTEXITCODE) { exit $LASTEXITCODE }
New-Item -ItemType Directory -Force "$PSScriptRoot\dist" | Out-Null
Copy-Item "$PSScriptRoot\src\LoveSpouse\bin\Release\net48\HapticDeck.exe" "$PSScriptRoot\dist\HapticDeck.exe" -Force
Get-Item "$PSScriptRoot\dist\HapticDeck.exe" | Select-Object FullName, Length
