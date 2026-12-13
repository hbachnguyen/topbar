@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
"%fx%\csc.exe" /nologo /target:winexe /optimize+ /win32icon:CornerNote.ico /codepage:65001 /out:CornerNote.exe /resource:CornerNote.xaml /reference:"%fx%\WPF\PresentationCore.dll" /reference:"%fx%\WPF\PresentationFramework.dll" /reference:"%fx%\WPF\WindowsBase.dll" /reference:System.Xaml.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll CornerNote.cs Library.cs Notebook.cs Writing.cs OutsideClick.cs Motion.cs Genie.cs History.cs
