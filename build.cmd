@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:Topline.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll Topline.cs Audio.cs
