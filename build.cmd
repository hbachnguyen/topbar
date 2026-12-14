@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
rem Build the x64 DirectComposition helper with MinGW-w64.
g++ -std=c++17 -O2 -static -shared GenieCompositor.cpp -o CornerNote.Motion.dll -ldcomp -ld3d11 -ldxgi -luuid
if errorlevel 1 exit /b 1
"%fx%\csc.exe" /platform:x64 /nologo /target:winexe /optimize+ /win32icon:CornerNote.ico /codepage:65001 /out:CornerNote.exe /resource:CornerNote.xaml /reference:"%fx%\WPF\PresentationCore.dll" /reference:"%fx%\WPF\PresentationFramework.dll" /reference:"%fx%\WPF\WindowsBase.dll" /reference:System.Xaml.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll CornerNote.cs Library.cs Notebook.cs Writing.cs OutsideClick.cs Motion.cs Genie.cs History.cs Media.cs Images.cs Commands.cs WebTitles.cs Links.cs Feedback.cs CaretGlide.cs
