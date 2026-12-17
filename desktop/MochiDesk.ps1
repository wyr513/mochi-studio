# Mochi Desk Pet - PowerShell launcher
# Compiles the same C# sources in memory, so it also works on machines where
# Smart App Control blocks unsigned .exe files.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSCommandPath

$cs1 = Join-Path $root 'MochiDesk.cs'
$cs2 = Join-Path $root 'Bridge.cs'
$cs3 = Join-Path $root 'Todo.cs'
$cs4 = Join-Path $root 'Habit.cs'
$cs5 = Join-Path $root 'Talk.cs'
$cs6 = Join-Path $root 'Ui.cs'
$cs7 = Join-Path $root 'Ai.cs'
$cs8 = Join-Path $root 'Schedule.cs'
$cs9 = Join-Path $root 'ScheduleWindow.cs'
$cs10 = Join-Path $root 'PetMenuForm.cs'
if (-not (Test-Path $cs1) -or -not (Test-Path $cs2) -or -not (Test-Path $cs3) -or -not (Test-Path $cs4) -or -not (Test-Path $cs5) -or -not (Test-Path $cs6) -or -not (Test-Path $cs7) -or -not (Test-Path $cs8) -or -not (Test-Path $cs9) -or -not (Test-Path $cs10)) {
    Add-Type -AssemblyName System.Windows.Forms
    [void][System.Windows.Forms.MessageBox]::Show('MochiDesk.cs / Bridge.cs not found. Keep the desktop folder complete.', 'Mochi Desk Pet')
    exit 1
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

Add-Type -Path @($cs1, $cs2, $cs3, $cs4, $cs5, $cs6, $cs7, $cs8, $cs9, $cs10) -ReferencedAssemblies System.dll, System.Core.dll, System.Windows.Forms.dll, System.Drawing.dll, System.Web.Extensions.dll

$argsToPass = [string[]]@()
if ($args -and $args.Count -gt 0) { $argsToPass = [string[]]$args }
$env:MOCHI_LAUNCHER = $PSCommandPath
[MochiDesk.Program]::Main($argsToPass)
