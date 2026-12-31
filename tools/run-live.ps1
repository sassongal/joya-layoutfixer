# Builds, installs and restarts LayoutFixer, waits until the computer is idle, then runs the live typing check.
param([int]$IdleSeconds = 20, [switch]$NoBuild, [string[]]$Apps = @("terminal", "console", "browser"))
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Set-Location (Split-Path $PSScriptRoot)
if (-not $NoBuild) {
  dotnet publish src\LayoutFixer.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o artifacts\publish -v q --nologo 2>&1 | Select-String 'error' | select -First 8
  dotnet build tests\LiveTyping -c Release -v q --nologo 2>&1 | Select-String 'error' | select -First 8
  Get-Process LayoutFixer, Joya-layoutfixer -ea 0 | % { Stop-Process $_; $_.WaitForExit(5000) | Out-Null }
  Start-Sleep 1
  $target = "$env:LOCALAPPDATA\Programs\Joya-layoutfixer"
  New-Item -ItemType Directory -Force $target | Out-Null
  for ($i = 0; $i -lt 30; $i++) { try { Copy-Item artifacts\publish\Joya-layoutfixer.exe $target -Force -ea Stop; break } catch { Start-Sleep 1 } } # the old file may still be held for a moment
  Start-Process "$target\Joya-layoutfixer.exe"
  Start-Sleep 5
}
Add-Type 'using System;using System.Runtime.InteropServices;public static class Idle{[StructLayout(LayoutKind.Sequential)]public struct L{public uint c,t;}[DllImport("user32.dll")]static extern bool GetLastInputInfo(ref L l);public static uint Ms(){var l=new L();l.c=8;GetLastInputInfo(ref l);return (uint)Environment.TickCount-l.t;}}'
for ($i = 0; $i -lt 420 -and [Idle]::Ms() -lt $IdleSeconds * 1000; $i++) { Start-Sleep 2 }
if ([Idle]::Ms() -lt $IdleSeconds * 1000) { 'the computer is in use; not run'; return }
Remove-Item artifacts\live.txt -ea 0
$test = (Get-ChildItem tests\LiveTyping\bin -Recurse -Filter LiveTyping.exe | select -First 1).FullName
Start-Process $test -ArgumentList (@("$pwd\artifacts\live.txt") + $Apps) -Wait
Get-Content artifacts\live.txt -Encoding utf8
