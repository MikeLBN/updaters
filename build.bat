@echo off
rem Builds all the updaters into dist\ with the C# compiler that ships with Windows (.NET Framework 4.x). No SDK needed.
setlocal
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%FW%\csc.exe" set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
set CSC="%FW%\csc.exe" /nologo /target:winexe /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Core.dll
if not exist dist mkdir dist
%CSC% /out:"dist\MPC-HC Updater.exe" mpc-hc\MpcHcUpdater.cs || goto :fail
%CSC% /out:"dist\Ungoogled Chromium Updater.exe" ungoogled-chromium\UCUpdater.cs || goto :fail
%CSC% /out:"dist\FFmpeg Updater.exe" ffmpeg\FFUpdater.cs || goto :fail
%CSC% /out:"dist\Deno Updater.exe" deno\DenoUpdater.cs || goto :fail
%CSC% /win32manifest:libre-hardware-monitor\app.manifest /out:"dist\Libre Hardware Monitor Updater.exe" libre-hardware-monitor\LhmUpdater.cs || goto :fail
echo Built all the updaters in dist\
if not defined CI pause
exit /b 0
:fail
echo Build failed.
if not defined CI pause
exit /b 1
