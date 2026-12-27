# Puts the extension built into this folder into SSMS 22 in place of the one installed, -Remove takes it out
# SSMS is closed by hand first, it holds the files. Asks for administrator's rights when run without them
#   powershell -ExecutionPolicy Bypass -File InstallExtension.ps1 [-Remove] [-Ide <SSMS's Common7\IDE>]
param(
    [switch]$Remove,
    [string]$Ide = "$env:ProgramFiles\Microsoft SQL Server Management Studio 22\Release\Common7\IDE"
)
$ErrorActionPreference = 'Stop'

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    $arguments = "-NoProfile -NoExit -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Ide `"$Ide`""
    if ($Remove) { $arguments += ' -Remove' }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $arguments
    return
}

try {
    $extensions = Join-Path $Ide 'Extensions'
    if (-not (Test-Path (Join-Path $Ide 'SSMS.exe'))) { throw "SSMS 22 is not in $Ide, give its folder with -Ide" }
    if (Get-Process SSMS -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Ide\*" }) { throw 'SSMS is running: close it and run this again' }
    $files = Get-ChildItem $PSScriptRoot -File | Where-Object { $_.Extension -in '.dll', '.pdb', '.pkgdef', '.vsixmanifest' }
    if (-not $Remove -and $files.Name -notcontains 'ExecutionPlan.SSMS.dll') { throw "The extension is not built into $PSScriptRoot" }

    $folder = Join-Path $extensions 'ExecutionPlanViewer'
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    if (-not $Remove) {
        New-Item $folder -ItemType Directory | Out-Null
        # .NET refuses to load files marked as downloaded from the internet
        $files | Copy-Item -Destination $folder -PassThru | Unblock-File
    }

    # SSMS looks its extensions through again when this file is newer
    $changed = Join-Path $extensions 'extensions.configurationchanged'
    if (Test-Path $changed) { (Get-Item $changed).LastWriteTime = Get-Date } else { New-Item $changed -ItemType File | Out-Null }

    if ($Remove) { "Removed from $extensions" }
    else { "Installed $((Get-Item (Join-Path $folder 'ExecutionPlan.SSMS.dll')).VersionInfo.FileVersion), $($files.Count) files in $folder" }
}
catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
