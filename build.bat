@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set WPF=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF
set FX=C:\Windows\Microsoft.NET\Framework64\v4.0.30319

if not exist "%CSC%" (
    echo [ERROR] .NET Framework 4.x compiler not found at %CSC%
    exit /b 1
)

echo Building K-Note.exe ...
"%CSC%" ^
  /nologo ^
  /target:winexe ^
  /optimize+ ^
  /win32icon:assets\k-note.ico ^
  /out:K-Note.exe ^
  /r:"%WPF%\PresentationCore.dll" ^
  /r:"%WPF%\PresentationFramework.dll" ^
  /r:"%WPF%\WindowsBase.dll" ^
  /r:"%WPF%\UIAutomationClient.dll" ^
  /r:"%WPF%\UIAutomationTypes.dll" ^
  /r:"%FX%\System.Xaml.dll" ^
  /r:"%FX%\System.Windows.Forms.dll" ^
  /r:"%FX%\System.Drawing.dll" ^
  src\NativeMethods.cs ^
  src\HotkeyManager.cs ^
  src\TrayManager.cs ^
  src\OverlayManager.cs ^
  src\LyricMemoWindow.cs ^
  src\ScreenCaptureOverlay.cs ^
  src\StickerWindow.cs ^
  src\IntroSequence.cs ^
  src\Program.cs

if errorlevel 1 (
    echo [ERROR] Build failed.
    exit /b 1
)

echo [OK] Built K-Note.exe successfully.
endlocal
