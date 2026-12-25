@echo off
rem Compila e roda os testes, em partes ao mesmo tempo. Nao altera ajustes nem apaga nada fora da pasta de teste.
setlocal
cd /d "%~dp0"
set FW=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319
if not exist saida mkdir saida
"%FW%\csc.exe" /nologo /codepage:65001 /platform:anycpu /nowarn:0649 /out:saida\Testes.exe "/lib:%FW%\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll /r:Microsoft.CSharp.dll /r:System.Management.dll src\Projeto.cs src\Nucleo\*.cs testes\Testes.cs || exit /b 1
if "%1"=="so-compilar" exit /b 0
if not "%1"=="fotos" goto rodar
rem testar.cmd fotos 1280: salva uma imagem de cada tela em saida\fotos
if not exist saida\fotos mkdir saida\fotos
"%FW%\csc.exe" /nologo /codepage:65001 /platform:anycpu /nowarn:4014,1998 /main:NitroPC.Fotos /out:saida\Fotos.exe /win32manifest:src\app.manifest /resource:src\Tema.xaml,Tema.xaml "/lib:%FW%\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll /r:Microsoft.CSharp.dll /r:System.Management.dll src\*.cs src\Nucleo\*.cs src\Telas\*.cs testes\Fotos.cs || exit /b 1
saida\Fotos.exe saida\fotos %2
exit /b
:rodar
saida\Testes.exe %*
