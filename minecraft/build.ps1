# Builds the Minecraft jars into dist\minecraft. Needs a JDK 17+ (JAVA_HOME or PATH) and nothing else.
# Run ..\build.ps1 first to bundle the app in the mods. -Test runs the tests before packaging.
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$version = '3.2.1'
$license = 'Unlicense'
$root = $PSScriptRoot
$out = Join-Path $root 'build'
$dist = Join-Path (Split-Path $root) 'dist\minecraft'
$bin = if ($env:JAVA_HOME) { Join-Path $env:JAVA_HOME 'bin\' } else { '' }

function Invoke-Tool($name) {
    # javac warns on stderr that Java 8 output is old; only the exit code matters.
    $ErrorActionPreference = 'Continue'
    & "$bin$name" @args
    if ($LASTEXITCODE) { throw "$name failed" }
}
function Get-Sources { Get-ChildItem $args -Recurse -Filter *.java | ForEach-Object FullName }
function Build-Classes($to, $classpath, [string[]]$sources) {
    New-Item -ItemType Directory -Force $to | Out-Null
    Invoke-Tool javac --release 8 '-Xlint:-options' -encoding UTF-8 -d $to -cp $classpath @sources
}
$utf8 = New-Object Text.UTF8Encoding $false
function Copy-Resources($from, $to) {
    foreach ($f in Get-ChildItem $from -Recurse -File) {
        $target = Join-Path $to $f.FullName.Substring((Resolve-Path $from).Path.Length + 1)
        New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
        $text = [IO.File]::ReadAllText($f.FullName, $utf8).Replace('@VERSION@', $version).Replace('@LICENSE@', $license)
        [IO.File]::WriteAllText($target, $text, $utf8)
    }
}
function Build-Jar($name, $folder) {
    $jar = Join-Path $dist "$name.jar"
    Invoke-Tool jar --create --file $jar -C $folder .
    Get-Item $jar | Select-Object Name, Length
}

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out, $dist | Out-Null

function Get-Dependency($url, $sha256) {
    $file = Join-Path $root (".cache\" + ($url -split '/')[-1])
    if (-not (Test-Path $file)) {
        New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
        [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
        Invoke-WebRequest -UseBasicParsing $url -OutFile $file
    }
    if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $sha256) { Remove-Item $file; throw "$url is not the expected file." }
    $file
}

# The oldest supported server API: what compiles against it works on every newer server too.
$api = Get-Dependency 'https://hub.spigotmc.org/nexus/content/repositories/snapshots/org/spigotmc/spigot-api/1.8.8-R0.1-SNAPSHOT/spigot-api-1.8.8-R0.1-20160221.082514-43.jar' 'BC50BBC4D8226D75D0D75460828567B4580841D5987CAE5C1D89B321F8FFC071'
Build-Classes "$out\plugin" $api (Get-Sources "$root\common" "$root\damagecurl\src")
Build-Classes "$out\core" $out (Get-Sources "$root\common" "$root\damagebuzz\core")
if ($Test) {
    Build-Classes "$out\tests" "$out\core;$out\plugin;$api" (Get-Sources "$root\tests")
    Invoke-Tool java -cp "$out\tests;$out\core" com.hapticdeck.damagebuzz.ModTest
    $central = 'https://repo1.maven.org/maven2'
    $libs = @(
        $api
        Get-Dependency "$central/org/yaml/snakeyaml/1.15/snakeyaml-1.15.jar" '79EA8AAC6590F49EE8390C2F17ED9343079E85B44158A097B301DFEE42AF86EC'
        Get-Dependency "$central/commons-lang/commons-lang/2.6/commons-lang-2.6.jar" '50F11B09F877C294D56F24463F47D28F929CF5044F648661C0F0CFBAE9A2F49C'
        Get-Dependency "$central/com/google/guava/guava/17.0/guava-17.0.jar" '8C36A80EA613D0B6B8040A17CF837C5BBE3677BC1B06A058A6C174FDB787EBBC'
    ) -join ';'
    Invoke-Tool java -cp "$out\tests;$out\plugin;$libs" com.hapticdeck.damagecurl.PluginTest
}

Copy-Resources "$root\damagecurl\resources" "$out\plugin"
Build-Jar "DamageCurl-$version" "$out\plugin"

$exe = Join-Path (Split-Path $root) 'dist\HDVC-release-V3.exe'
foreach ($loader in 'fabric', 'neoforge', 'forge', 'forge-1.12.2') {
    $from = "$root\damagebuzz\$loader"; $to = "$out\$loader"
    New-Item -ItemType Directory -Force "$out\gen" | Out-Null
    Get-ChildItem "$out\gen" | Remove-Item -Recurse -Force
    Copy-Resources "$from\src" "$out\gen"
    Build-Classes "$out\stubs-$loader" $out (Get-Sources "$from\stubs")
    Build-Classes $to "$out\core;$out\stubs-$loader" (Get-Sources "$out\gen")
    Copy-Item "$out\core\*" $to -Recurse -Force
    Copy-Resources "$from\resources" $to
    Copy-Item "$root\damagebuzz\icon.png" $to
    New-Item -ItemType Directory -Force "$to\META-INF" | Out-Null
    Copy-Item (Join-Path (Split-Path $root) 'LICENSE'), (Join-Path (Split-Path $root) 'THIRD-PARTY-NOTICES.txt') "$to\META-INF"
    if (Test-Path $exe) { Copy-Item $exe "$to\HapticDeck.exe" } else { Write-Warning "The app is not bundled in $loader" }
    Build-Jar "DamageBuzz-$version-$loader" $to
}
