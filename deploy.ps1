<#
.SYNOPSIS
  Builds the ported programs as single-file exes and copies them into a server folder.

.DESCRIPTION
  Every program is published (framework-dependent single file, like publish.cmd) into
  Release\<Program>\ and its exe is copied into the target folder. The exe carries its
  runtimeconfig, deps file and the JmxVsro DLLs inside, so nothing else is copied.

  Left alone in the target: your configs (server.cfg, Config\Certification.xml, ...) and the
  native DLLs of the original servers (XTrap4Server.dll, Map*.CS3, ...).

  GatewayServer brings its 64-bit ImageTrans.dll. A 32-bit one in the target (the original) is
  kept as ImageTrans.x86.dll.

  Removed from the target (unless -NoClean): the files of the older multi-file builds that the
  single exes replace: <Program>.dll / .runtimeconfig.json / .deps.json / .pdb, JmxVsro.*.dll (OpenVSRO.*.dll before the rename)
  and leftover Avalonia/Skia DLLs.

  A program that is running from the target folder is skipped (it is never stopped).

  Instance copies of a program in the target (AgentServer_2.exe, MachineManager_2.exe, ...) are
  replaced with the new build as well; create a copy once by copying the exe under the new name.

.EXAMPLE
  .\deploy.ps1
  .\deploy.ps1 -Programs CertificationPortal,GlobalManager
  .\deploy.ps1 -SkipBuild -Target D:\Other\Folder
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string]   $Target    = 'D:\Silkroad\VSRO_TestIn\SilkroadModules-C#',
    [string[]] $Programs  = @('DownloadServer', 'FarmManager', 'MachineManager', 'GlobalManager',
                              'GatewayServer', 'AgentServer', 'SR_ShardManager', 'SR_GameServer', 'CertificationServer', 'CertificationPortal'),
    [switch]   $SkipBuild,
    [switch]   $NoClean
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

# Program -> project and runtime. The SMC loads 32-bit DLLs.
$catalog = @{
    DownloadServer      = @{ Project = 'JMX_CommonServers\DownloadServer\DownloadServer.csproj';  Rid = 'win-x64' }
    FarmManager         = @{ Project = 'JMX_CommonServers\FarmManager\FarmManager.csproj';        Rid = 'win-x64' }
    MachineManager      = @{ Project = 'JMX_CommonServers\MachineManager\MachineManager.csproj';  Rid = 'win-x64' }
    GlobalManager       = @{ Project = 'JMX_CommonServers\GlobalManager\GlobalManager.csproj';    Rid = 'win-x64' }
    GatewayServer       = @{ Project = 'JMX_CommonServers\GatewayServer\GatewayServer.csproj';    Rid = 'win-x64' }
    AgentServer         = @{ Project = 'JMX_CommonServers\AgentServer\AgentServer.csproj';        Rid = 'win-x64' }
    SMC                 = @{ Project = 'JMX_CommonServers\Tools\ServiceManager\SMC\SMC.csproj';   Rid = 'win-x86' }
    SR_ShardManager     = @{ Project = 'SilkroadOnline\Server\SR_ShardManager\SR_ShardManager.csproj'; Rid = 'win-x64' }
    SR_GameServer       = @{ Project = 'SilkroadOnline\Server\SR_GameServer\SR_GameServer.csproj';   Rid = 'win-x64' }
    CertificationServer = @{ Project = 'Tools\CertificationServer\Server\Server.csproj';           Rid = 'win-x64' }
    CertificationPortal = @{ Project = 'Tools\CertificationServer\Portal\Portal.csproj';           Rid = 'win-x64' }
}

# The machine field of the PE header: 0x14C is x86.
function Test-Is32BitDll([string] $Path) {
    $b = [IO.File]::ReadAllBytes($Path)
    [BitConverter]::ToUInt16($b, [BitConverter]::ToInt32($b, 0x3C) + 4) -eq 0x14C
}

$unknown = $Programs | Where-Object { -not $catalog.ContainsKey($_) }
if ($unknown) { throw "Unknown program(s): $($unknown -join ', '). Known: $($catalog.Keys -join ', ')" }

if (-not (Test-Path $Target)) {
    if ($PSCmdlet.ShouldProcess($Target, 'Create folder')) { New-Item -ItemType Directory $Target | Out-Null }
}
$Target = (Resolve-Path $Target).Path

# 1. Build
if (-not $SkipBuild) {
    foreach ($name in $Programs) {
        $p = $catalog[$name]
        Write-Host "Publishing $name ($($p.Rid)) ..." -ForegroundColor Cyan
        & dotnet publish (Join-Path $root $p.Project) -c Release -r $p.Rid --self-contained false `
            -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
            -p:DebugType=none -p:GenerateDocumentationFile=false --nologo -v q `
            -o (Join-Path $root "Release\$name")
        if ($LASTEXITCODE -ne 0) { throw "Publishing $name failed." }
    }
}

# 2. Copy
$running = @(Get-Process -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($Target, [StringComparison]::OrdinalIgnoreCase) } |
    ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_.Path) })

$copied = @(); $skipped = @()
foreach ($name in $Programs) {
    $exe = Join-Path $root "Release\$name\$name.exe"
    if (-not (Test-Path $exe)) { throw "$exe not found: run without -SkipBuild." }
    if ($running -contains $name) {
        Write-Warning "$name is running from $Target - skipped (stop it and run again)."
        $skipped += $name; continue
    }

    if (-not $NoClean) {
        foreach ($ext in '.dll', '.runtimeconfig.json', '.deps.json', '.pdb') {
            $old = Join-Path $Target "$name$ext"
            if ((Test-Path $old) -and $PSCmdlet.ShouldProcess($old, 'Remove old build file')) { Remove-Item $old -Force }
        }
    }
    if ($PSCmdlet.ShouldProcess((Join-Path $Target "$name.exe"), 'Copy')) {
        Copy-Item $exe $Target -Force
        $copied += $name
    }

    # The 64-bit ImageTrans.dll of the GatewayServer; an original 32-bit one is renamed, not lost.
    $native = Join-Path $root "Release\$name\ImageTrans.dll"
    if ($name -eq 'GatewayServer' -and (Test-Path $native)) {
        $dest = Join-Path $Target 'ImageTrans.dll'
        $kept = Join-Path $Target 'ImageTrans.x86.dll'
        if ((Test-Path $dest) -and (Test-Is32BitDll $dest) -and -not (Test-Path $kept) -and
            $PSCmdlet.ShouldProcess($dest, 'Rename the 32-bit DLL to ImageTrans.x86.dll')) {
            Move-Item $dest $kept
        }
        if ($PSCmdlet.ShouldProcess($dest, 'Copy')) { Copy-Item $native $dest -Force }
    }

    # Instance copies (AgentServer_2.exe, ...): each one gets the new build too.
    Get-ChildItem $Target -File -Filter "${name}_*.exe" | ForEach-Object {
        $instance = $_.BaseName
        if ($running -contains $instance) {
            Write-Warning "$instance is running from $Target - skipped (stop it and run again)."
            $skipped += $instance
        } elseif ($PSCmdlet.ShouldProcess($_.FullName, 'Copy')) {
            Copy-Item $exe $_.FullName -Force
            $copied += $instance
        }
    }

    # Example configs: copied only when you have no config of that name yet.
    Get-ChildItem (Join-Path $root "Release\$name") -Recurse -File -Filter '*.example*' | ForEach-Object {
        $rel  = $_.FullName.Substring((Join-Path $root "Release\$name").Length + 1)
        $real = Join-Path $Target ($rel -replace '\.example', '')
        if (-not (Test-Path $real)) {
            $dest = Join-Path $Target $rel
            if ($PSCmdlet.ShouldProcess($dest, 'Copy example config')) {
                New-Item -ItemType Directory (Split-Path $dest) -Force | Out-Null
                Copy-Item $_.FullName $dest -Force
            }
        }
    }
}

# 3. Shared leftovers of the multi-file builds (only when nothing is running from the folder)
if (-not $NoClean) {
    if ($skipped) {
        Write-Warning 'Shared DLLs (JmxVsro.*.dll, OpenVSRO.*.dll) kept because a program is still running.'
    } else {
        $patterns = 'JmxVsro.*.dll', 'OpenVSRO.*.dll', 'Avalonia*.dll', 'SkiaSharp.dll', 'libSkiaSharp.dll',
                    'HarfBuzzSharp.dll', 'libHarfBuzzSharp.dll', 'MicroCom.Runtime.dll', 'Tmds.DBus.Protocol.dll'
        foreach ($pattern in $patterns) {
            Get-ChildItem $Target -File -Filter $pattern | ForEach-Object {
                if ($PSCmdlet.ShouldProcess($_.FullName, 'Remove old build file')) { Remove-Item $_.FullName -Force }
            }
        }
    }
}

Write-Host ''
Write-Host "Copied to ${Target}: $($copied -join ', ')" -ForegroundColor Green
if ($skipped) { Write-Host "Skipped (running): $($skipped -join ', ')" -ForegroundColor Yellow }
