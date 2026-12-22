@echo off
setlocal
cd /d "%~dp0"
set "FX=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FX%\csc.exe" exit /b 2
"%FX%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /win32icon:cat.ico /out:Kotochistka.exe /r:"%FX%\WPF\PresentationFramework.dll" /r:"%FX%\WPF\PresentationCore.dll" /r:"%FX%\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll Core.cs Profile.cs App.cs
exit /b %errorlevel%
