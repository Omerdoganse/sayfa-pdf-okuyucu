@echo off
rem Sayfa.exe'yi Windows'taki .NET Framework derleyicisiyle yeniden derler.
setlocal
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%FW%\csc.exe" set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
set WM=%WINDIR%\System32\WinMetadata
if not exist Sayfa mkdir Sayfa
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /out:Sayfa\Sayfa.exe ^
 /win32icon:Sayfa.ico /resource:Sayfa.ico,Sayfa.ico /resource:lib\PdfSharp.dll,PdfSharp.dll ^
 /r:lib\PdfSharp.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Core.dll ^
 /r:"%FW%\System.Runtime.WindowsRuntime.dll" /r:"%FW%\System.Runtime.dll" /r:"%FW%\System.Threading.Tasks.dll" ^
 /r:"%WM%\Windows.Foundation.winmd" /r:"%WM%\Windows.Storage.winmd" /r:"%WM%\Windows.Data.winmd" ^
 Sayfa.cs DesktopTools.cs Editing.cs Integration.cs WinRt.cs
if errorlevel 1 (echo Derleme basarisiz. & exit /b 1)
echo Sayfa\Sayfa.exe hazir.
