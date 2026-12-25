@echo off
rem Gera o NitroPC.exe com o compilador que ja vem no Windows. Nao baixa nem instala nada.
setlocal
cd /d "%~dp0"
set FW=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319
set REFS=/r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll /r:Microsoft.CSharp.dll /r:System.Management.dll
"%FW%\csc.exe" /nologo /codepage:65001 /platform:anycpu /target:winexe /optimize+ /warnaserror+ /nowarn:4014,1998 /out:NitroPC.exe /win32manifest:src\app.manifest /win32icon:src\NitroPC.ico /resource:src\Tema.xaml,Tema.xaml "/lib:%FW%\WPF" %REFS% src\*.cs src\Nucleo\*.cs src\Telas\*.cs || exit /b 1
echo Pronto: %CD%\NitroPC.exe
