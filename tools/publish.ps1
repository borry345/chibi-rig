<#
릴리즈용으로 내보내요. (docs/DESIGN.md 19장)

  powershell -ExecutionPolicy Bypass -File tools/publish.ps1             # .NET 을 같이 묶어요 (받는 PC 에 설치가 필요 없어요)
  powershell -ExecutionPolicy Bypass -File tools/publish.ps1 -NoRuntime  # 묶지 않아요 (작아요. 받는 PC 에 .NET 8 데스크톱 런타임이 있어야 해요)
  powershell -ExecutionPolicy Bypass -File tools/publish.ps1 -Zip        # dist/ChibiRigEditor.zip, dist/ChibiRigCli.zip 도 만들어요
  powershell -ExecutionPolicy Bypass -File tools/publish.ps1 -PackOnly   # 재생 라이브러리 NuGet 묶음만 만들어요

결과: dist/ChibiRigEditor/ChibiRig.Editor.exe, dist/ChibiRigCli/ChibiRig.Cli.exe
      dist/nuget/ChibiRig.Runtime.<판>.nupkg, dist/nuget/ChibiRig.Wpf.<판>.nupkg  (판 번호는 Directory.Build.props)
#>
param(
    [switch]$NoRuntime,
    [switch]$Zip,
    [switch]$PackOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$selfContained = if ($NoRuntime) { 'false' } else { 'true' }

$targets = @(
    @{ Project = 'src/ChibiRig.Editor/ChibiRig.Editor.csproj'; Out = 'ChibiRigEditor' },
    @{ Project = 'src/ChibiRig.Cli/ChibiRig.Cli.csproj'; Out = 'ChibiRigCli' }
)
if ($PackOnly) { $targets = @() }
# 다른 앱에 넣어 쓰는 재생 라이브러리예요. NuGet 묶음으로 내보내요.
$packages = @(
    'src/ChibiRig.Runtime/ChibiRig.Runtime.csproj',
    'src/ChibiRig.Wpf/ChibiRig.Wpf.csproj'
)
# 디버그 정보를 빼요(빌드한 PC 의 경로가 DLL 에 남지 않게). 전에 빌드한 것이 남아 있으면 그대로 쓰이므로 먼저 지워요.
Get-ChildItem (Join-Path $root 'src') -Directory | ForEach-Object {
    $old = Join-Path $_.FullName 'obj/Release'
    if (Test-Path $old) { Remove-Item -Recurse -Force $old }
}
foreach ($t in $targets) {
    $out = Join-Path $dist $t.Out
    if (Test-Path $out) { Remove-Item -Recurse -Force $out }
    dotnet publish (Join-Path $root $t.Project) -c Release -r win-x64 --self-contained $selfContained -o $out -v q --nologo -p:DebugType=none -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw "publish failed: $($t.Project)" }
    Get-ChildItem $out -Filter *.pdb -Recurse | Remove-Item -Force
}

$nuget = Join-Path $dist 'nuget'
if (Test-Path $nuget) { Remove-Item -Recurse -Force $nuget }
foreach ($p in $packages) {
    dotnet pack (Join-Path $root $p) -c Release -o $nuget -v q --nologo -p:DebugType=none -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw "pack failed: $p" }
}

if ($Zip) {
    foreach ($t in $targets) {
        $zipFile = Join-Path $dist ($t.Out + '.zip')
        if (Test-Path $zipFile) { Remove-Item -Force $zipFile }
        Compress-Archive -Path (Join-Path $dist $t.Out) -DestinationPath $zipFile
    }
}

foreach ($t in $targets) {
    $out = Join-Path $dist $t.Out
    $size = (Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
    Write-Host ("{0}  {1:N0} MB" -f $out, $size)
}
Get-ChildItem $nuget -Filter *.nupkg | ForEach-Object { Write-Host ("{0}  {1:N0} KB" -f $_.FullName, ($_.Length / 1KB)) }
