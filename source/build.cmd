@echo off
setlocal
cd /d "%~dp0"
set "fw=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fw%\csc.exe" set "fw=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
set "icon="
if exist Assistling.ico set "icon=/win32icon:Assistling.ico"
"%fw%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /win32manifest:app.manifest %icon% /out:Assistling.exe /resource:Panel.xaml /resource:Orb.xaml /reference:"%fw%\WPF\PresentationCore.dll" /reference:"%fw%\WPF\PresentationFramework.dll" /reference:"%fw%\WPF\WindowsBase.dll" /reference:System.Web.dll,System.Xaml.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Net.Http.dll,System.Web.Extensions.dll,System.Security.dll App.cs Appearance.cs Sharing.cs Context.cs Brain.cs Plan.cs PlanUI.cs PlanTests.cs Checks.cs
exit /b %errorlevel%
