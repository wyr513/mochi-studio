"""Regenerate download/MochiDesk-Install.cmd and download/MochiDesk-portable.zip.

Run from anywhere:  python build_installer.py
The script zips everything in ../desktop, base64-embeds it into a single .cmd
installer, and writes the portable zip. Both are read by index.html.
"""
import base64
import pathlib
import zipfile

here = pathlib.Path(__file__).resolve().parent
ws = here.parent
desktop = ws / "desktop"
out = here

files = [
    "启动桌面精灵.cmd",
    "关闭桌面精灵.cmd",
    "MochiDesk.ps1",
    "MochiDesk.exe",
    "MochiDesk.cs",
    "Bridge.cs",
    "Todo.cs",
    "Habit.cs",
    "Talk.cs",
    "Ui.cs",
    "Ai.cs",
    "Schedule.cs",
    "ScheduleWindow.cs",
    "PetMenuForm.cs",
    "mochi.ico",
    "pet.mochipet",
    "使用说明.txt",
]

payload = out / "_payload.zip"
with zipfile.ZipFile(payload, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for name in files:
        z.write(desktop / name, arcname=name)

raw = payload.read_bytes()
(out / "MochiDesk-portable.zip").write_bytes(raw)
payload.unlink()
print("portable zip:", len(raw), "bytes")

b64 = base64.b64encode(raw).decode("ascii")
wrapped = "\n".join(b64[i:i + 3000] for i in range(0, len(b64), 3000))
name_b64 = base64.b64encode("Mochi 桌面精灵".encode("utf-8")).decode("ascii")

ps = (
    "$ErrorActionPreference='Stop';"
    "try{"
    "$s=Get-Content -LiteralPath '%~f0' -Raw;"
    "$k='#---MOCHI-PAYLOAD---';"
    "$i=$s.LastIndexOf($k);"
    "if($i -lt 0){throw 'payload missing'};"
    "$b=($s.Substring($i+$k.Length) -replace '[^A-Za-z0-9+/=]','');"
    "[IO.File]::WriteAllBytes('%ZIP%',[Convert]::FromBase64String($b));"
    "$null=New-Item -ItemType Directory -Force -Path '%APP%';"
    "Expand-Archive -LiteralPath '%ZIP%' -DestinationPath '%APP%' -Force;"
    "$n=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + name_b64 + "'));"
    "$q=[char]34;"
    "$sh=New-Object -ComObject WScript.Shell;"
    "$lp=Join-Path $env:APPDATA ('Microsoft\\Windows\\Start Menu\\Programs\\'+$n+'.lnk');"
    "$null=New-Item -ItemType Directory -Force -Path (Split-Path $lp);"
    "$l=$sh.CreateShortcut($lp);"
    "$l.TargetPath=Join-Path $env:SystemRoot 'System32\\WindowsPowerShell\\v1.0\\powershell.exe';"
    "$l.Arguments='-NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File '+$q+(Join-Path '%APP%' 'MochiDesk.ps1')+$q;"
    "$l.WorkingDirectory='%APP%';"
    "$l.IconLocation=(Join-Path '%APP%' 'mochi.ico')+',0';"
    "$l.Description=$n;"
    "$l.Save();"
    "Start-Process -FilePath $l.TargetPath -ArgumentList $l.Arguments -WindowStyle Hidden"
    "}catch{"
    "Add-Type -AssemblyName System.Windows.Forms;"
    "[void][System.Windows.Forms.MessageBox]::Show($_.Exception.Message,'Mochi Setup')"
    "}"
)

cmd = (
    "@echo off\r\n"
    "setlocal\r\n"
    "set \"APP=%LOCALAPPDATA%\\MochiDesk\\App\"\r\n"
    "if \"%LOCALAPPDATA%\"==\"\" set \"APP=%USERPROFILE%\\AppData\\Local\\MochiDesk\\App\"\r\n"
    "set \"ZIP=%TEMP%\\mochi-payload.zip\"\r\n"
    "powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -Command \"" + ps + "\"\r\n"
    "if errorlevel 1 (\r\n"
    "  echo.\r\n"
    "  echo Install failed. Please use MochiDesk-portable.zip instead.\r\n"
    "  pause\r\n"
    ")\r\n"
    "exit /b 0\r\n"
    "#---MOCHI-PAYLOAD---\r\n"
    + wrapped.replace("\n", "\r\n") + "\r\n"
)

installer = out / "MochiDesk-Install.cmd"
installer.write_bytes(cmd.encode("ascii"))
print("installer:", installer.stat().st_size, "bytes")
