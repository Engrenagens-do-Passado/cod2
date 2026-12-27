# Reproduce the two headless simulations without starting the desktop host.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Lease)

$ErrorActionPreference='Stop'
$w=(Resolve-Path -LiteralPath $Lease).Path
if((Split-Path $w -Parent) -ne 'C:\sweet-temp' -or
   ((Get-Item -LiteralPath $w).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Pass the absolute path of your own temporary Sweet Storage lease.'
}
$env:TEMP=$env:TMP=$env:TMPDIR=$env:DOTNET_CLI_HOME=$w
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$work=Join-Path $w 'cod2-check'
$null=New-Item -ItemType Directory -Force -Path $work
$root=Split-Path $PSScriptRoot -Parent
$scene=Join-Path $PSScriptRoot 'private\moscow'
$profile=Join-Path $PSScriptRoot 'scene.json'
if(!(Test-Path -LiteralPath "$scene\level.json")){throw 'The cod2-moscow HELE map is required.'}
function Invoke-Cod2Managed([string]$Name,[string[]]$Arguments) {
    $ErrorActionPreference='Continue'
    dotnet @Arguments 1> "$work\$Name.out" 2> "$work\$Name.err"
    $code=$LASTEXITCODE
    if($code -ne 0) {
        Get-Content "$work\$Name.out" -Tail 12
        Get-Content "$work\$Name.err" -Tail 12
        throw "$Name failed with exit code $code"
    }
}
& "$root\Invoke-QuietTask.ps1" {
    $tests="$root\helengine.plugins\helengine.character.tests\helengine.character.tests.csproj"
    Invoke-Cod2Managed 'build' @('build',$tests,'-c','Release','--artifacts-path',"$work\physics",
        '--disable-build-servers','-m:1','-p:HelengineCharacterPhysics=true','-p:NuGetAudit=false',
        '-p:UseSharedCompilation=false')
    $dir="$work\physics\bin\helengine.character.tests\release"
    $net=Split-Path (Get-Command dotnet.exe).Source -Parent
    Invoke-Cod2Managed 'sdk' @('--version')
    $sdk=(Get-Content "$work\sdk.out" -Tail 1).Trim()
    $ref=Get-ChildItem -Directory "$net\packs\Microsoft.NETCore.App.Ref" -Filter '9.0.*' |
        Where-Object {$_.Name -match '^9\.0\.\d+$'} | Sort-Object {[version]$_.Name} | Select-Object -Last 1
    if(!$ref){throw '.NET 9 reference assemblies are required.'}
    $compile=@("$net\sdk\$sdk\Roslyn\bincore\csc.dll",'-nologo','-noconfig','-nostdlib',
        '-nullable:enable','-define:COD2_ROUTE_CHECK','-optimize+','-target:exe',"-out:$dir\route.dll")
    $compile+=Get-ChildItem "$($ref.FullName)\ref\net9.0\*.dll","$dir\helengine.*.dll" | ForEach-Object {"-r:$($_.FullName)"}
    foreach($source in 'RussianCampaign','CampaignChecks','MoscowReplay','MoscowTraining') {
        $compile+="$PSScriptRoot\$source.cs"
    }
    Invoke-Cod2Managed 'compile' $compile
    foreach($run in 1,2) {
        Invoke-Cod2Managed "run-$run" @('exec','--runtimeconfig',"$dir\helengine.character.tests.runtimeconfig.json",
            "$dir\route.dll",$scene,$profile,"$work\walk-$run.json","$work\proof-$run.json")
    }
    foreach($file in 'walk','proof') {
        $first=(Get-FileHash "$work\$file-1.json").Hash
        if($first -ne (Get-FileHash "$work\$file-2.json").Hash){throw "$file is not reproducible"}
        Write-Output "$file $first"
    }
    $proof=Get-Content "$work\proof-1.json" -Raw | ConvertFrom-Json
    Write-Output "COD2_DETERMINISTIC_OK ticks=$($proof.ticks) frames=$($proof.frames) supported=$($proof.supported)"
}
