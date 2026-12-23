param([string]$Bin=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$Bin=(Resolve-Path -LiteralPath $Bin).Path
$game=Join-Path $Bin 'GHPC_Data\Managed'
$ml=Join-Path $Bin 'MelonLoader\net35'
$out=Join-Path $PSScriptRoot 'Staging'
[IO.Directory]::CreateDirectory($out)|Out-Null
$sdk=(& dotnet --list-sdks | Select-Object -Last 1) -replace '^([^ ]+) \[(.*)\]$','$2\$1'
$compiler=Join-Path $sdk 'Roslyn\bincore\csc.dll'
$dll=Join-Path $out 'GHPCModBridge.dll'
$lines=@('/nologo','/target:library','/langversion:latest','/deterministic+','/nostdlib+','/optimize+',('/out:"'+$dll+'"'))
foreach($ref in 'mscorlib','System','System.Core','netstandard','Assembly-CSharp','UnityEngine','UnityEngine.CoreModule','UnityEngine.PhysicsModule','UnityEngine.ParticleSystemModule','UnityEngine.UI','UnityEngine.UIModule','Unity.TextMeshPro','Boxophobic.TheVisualEngine.Runtime','Boxophobic.Utils.Scripts'){
    $lines+='/reference:"'+(Join-Path $game "$ref.dll")+'"'
}
foreach($ref in 'MelonLoader','0Harmony','Mono.Cecil'){
    $lines+='/reference:"'+(Join-Path $ml "$ref.dll")+'"'
}
$lines+=Get-ChildItem -LiteralPath "$PSScriptRoot/src" -Filter "*.cs" -File |Sort-Object Name|ForEach-Object {'"'+$_.FullName+'"'}
$rsp=Join-Path $out "compile.rsp"
$lines | Set-Content -LiteralPath $rsp -Encoding utf8
& dotnet $compiler /noconfig ('@'+$rsp)
if($LASTEXITCODE){throw "Build failed"}
$asm=[Reflection.AssemblyName]::GetAssemblyName($dll)
if($asm.Name -ne 'GHPCModBridge'){throw 'Unexpected assembly'}
(Get-FileHash -LiteralPath $dll).Hash
