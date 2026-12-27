[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Lease,
    [Parameter(Mandatory=$true)][string]$Measurements,
    [string]$Reference,
    [switch]$Video,
    [switch]$Legacy001,
    [switch]$XModels,
    [switch]$Intro
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
if (!$Reference) {
    $Reference=Join-Path $root 'demake-harness\output\private\coletanea-20261226\primeira-hora\cod2'
}
$Lease=(Resolve-Path -LiteralPath $Lease).Path
if ((Split-Path $Lease -Parent) -ne 'C:\sweet-temp' -or
    ((Get-Item -LiteralPath $Lease).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Expected your own active Sweet Storage lease'
}
$Reference=(Resolve-Path -LiteralPath $Reference).Path
$Measurements=(Resolve-Path -LiteralPath $Measurements).Path
$work=Join-Path $Lease ('cod2-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $work
$env:TEMP=$env:TMP=$env:TMPDIR=$env:DOTNET_CLI_HOME=$Lease
$env:DOTNET_CLI_TELEMETRY_OPTOUT=$env:DOTNET_NOLOGO=$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:DOTNET_PROCESSOR_COUNT='1'
$env:NUGET_HTTP_CACHE_PATH=Join-Path $Lease 'nuget'
if (!$env:NUGET_PACKAGES) {$env:NUGET_PACKAGES=Join-Path $env:USERPROFILE '.nuget\packages'}
$gameRoot=$PSScriptRoot
if ($Legacy001 -and ($XModels -or $Intro)) {throw 'The 001 replay predates XModel placement'}
$suffix=if ($Legacy001) {'-001'} elseif ($Intro) {'-004'} elseif ($XModels) {'-003'} else {''}
$project=Join-Path $gameRoot 'Campanha\Partida.csproj'
$cli=Join-Path $Lease 'build\bin\Partida\release\Partida.dll'
function Invoke-Cod2ReplayStep([string]$Name,[string[]]$Arguments) {
    $ErrorActionPreference='Continue'
    dotnet @Arguments 1> "$work\$Name.out" 2> "$work\$Name.err"
    $status=$LASTEXITCODE
    if ($status -ne 0) {
        Get-Content "$work\$Name.out" -Tail 15
        Get-Content "$work\$Name.err" -Tail 15
        throw "$Name exited with $status"
    }
}
& "$root\Invoke-QuietTask.ps1" {
    Invoke-Cod2ReplayStep 'build' @('build',$project,'-c','Release','--artifacts-path',"$Lease\build",
        '--disable-build-servers','-m:1','-p:UseSharedCompilation=false','-p:NuGetAudit=false',
        "-p:RestoreSources=$env:NUGET_PACKAGES",'-p:HelengineSceneCook=true','-p:HelengineCharacterPhysics=true',
        '-p:HelengineFloat3=true','-p:HelengineRealStorageBits=64','-p:HelengineRealArithmeticBits=64')
    Invoke-Cod2ReplayStep 'checks' @($cli,'checks')
    Invoke-Cod2ReplayStep 'estimate' @($cli,"estimate$suffix",$gameRoot,$Reference,$Measurements,"$work\estimate")
    $play=@($cli,"replay$suffix",$gameRoot,$Reference,"$work\estimate\commands.hctp","$work\replay")
    if ($Video) {$play+='video'}
    Invoke-Cod2ReplayStep 'replay' $play
    $proof=Get-Content -LiteralPath "$work\replay\proof.json" -Raw | ConvertFrom-Json
    if ($proof.kind -ne 'diagnostico' -or $proof.validatedSeconds -ne 0 -or !$proof.unlit -or
        $proof.fps -ne 30 -or $proof.ticks*$proof.fps -ne $proof.frames*$proof.physicsHz) {
        throw 'Unexpected campaign status, lighting or timebase'
    }
    foreach ($file in 'trajectory.csv','commands.hctp') {
        $actual=(Get-FileHash -LiteralPath "$work\replay\$file").Hash
        if ($actual -ne (Get-FileHash -LiteralPath "$work\estimate\$file").Hash) {
            throw "Mismatch in $file"
        }
    }
    # Two deterministic passes can agree even if the implementation changed.
    # A published clip also supplies an independent baseline in the same directory.
    $baseline=Join-Path (Split-Path -Parent $Measurements) 'proof.json'
    if (Test-Path -LiteralPath $baseline -PathType Leaf) {
        $expected=Get-Content -LiteralPath $baseline -Raw | ConvertFrom-Json
        foreach ($key in 'game','map','sourceSha256','profileSha256','levelSha256','contactSha256',
            'instanceSha256','truckTriangles','doorChanges','scriptTicksBeforeClip','commandSha256','trajectorySha256','physicsHz','ticks','frames','fps','supported','stage') {
            if ($null -ne $expected.$key -and $proof.$key -ne $expected.$key) {
                throw "Published replay mismatch in $key"
            }
        }
        if (($proof.events -join [char]10) -cne ($expected.events -join [char]10)) {
            throw 'Published event sequence changed'
        }
        if (($proof.setupEvents -join [char]10) -cne ($expected.setupEvents -join [char]10)) {
            throw 'Published startup sequence changed'
        }
    }
    if ($Video) {
        $ErrorActionPreference='Continue'
        & ffprobe.exe -loglevel error -show_entries stream=codec_name,codec_type,width,height,avg_frame_rate,nb_frames:format=duration -of json "$work\replay\partida.mp4" 1> "$work\video.json" 2> "$work\video.err"
        $status=$LASTEXITCODE
        $ErrorActionPreference='Stop'
        if ($status -ne 0) {throw "ffprobe exited with $status"}
        $metadata=Get-Content -LiteralPath "$work\video.json" -Raw | ConvertFrom-Json
        $streams=$metadata.streams
        $duration=[double]::Parse($metadata.format.duration,[Globalization.CultureInfo]::InvariantCulture)
        if ($streams.Count -ne 1 -or $streams[0].codec_type -ne 'video' -or $streams[0].codec_name -ne 'h264' -or
            $streams[0].width -ne 640 -or $streams[0].height -ne 360 -or
            [Math]::Abs($duration-$proof.seconds) -gt 0.001 -or $proof.rendered -ne $proof.frames -or
            $streams[0].avg_frame_rate -ne '30/1' -or [int]$streams[0].nb_frames -ne $proof.frames) {
            throw 'Unexpected video stream'
        }
        Write-Output ('COD2_VIDEO_SHA256 '+(Get-FileHash -LiteralPath "$work\replay\partida.mp4").Hash)
    }
    Write-Output "COD2_PLAY_VERIFIED $work\replay"
}
