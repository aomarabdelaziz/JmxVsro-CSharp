@echo off
rem Publishes every program as one exe (framework-dependent single file) into Release\<Program>\.
rem The exe carries its runtimeconfig, deps and the OpenVSRO DLLs inside: next to it there is no
rem *.runtimeconfig.json, *.deps.json or OpenVSRO.*.dll. The machine needs the .NET 10 Desktop
rem Runtime (Windows Desktop runtime: it includes .NET and WPF / WinForms).
rem
rem   publish.cmd              every program
rem   publish.cmd GatewayServer   one program (by its project name)

setlocal
cd /d "%~dp0"
set OUT=%~dp0Release
set COMMON=-c Release --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:GenerateDocumentationFile=false --nologo -v q

if not "%~1"=="" goto one

call :pub JMX_CommonServers\DownloadServer\DownloadServer.csproj  win-x64 DownloadServer  || goto failed
call :pub JMX_CommonServers\FarmManager\FarmManager.csproj        win-x64 FarmManager     || goto failed
call :pub JMX_CommonServers\MachineManager\MachineManager.csproj  win-x64 MachineManager  || goto failed
call :pub JMX_CommonServers\GlobalManager\GlobalManager.csproj    win-x64 GlobalManager   || goto failed
rem GatewayServer (ImageTrans.dll), AgentServer (XTrap4Server.dll) and the SMC (VerData.dll,
rem MailSender.dll) load 32-bit DLLs: they are 32-bit programs.
call :pub JMX_CommonServers\GatewayServer\GatewayServer.csproj    win-x86 GatewayServer   || goto failed
call :pub JMX_CommonServers\AgentServer\AgentServer.csproj        win-x86 AgentServer     || goto failed
call :pub JMX_CommonServers\Tools\ServiceManager\SMC\SMC.csproj   win-x86 SMC             || goto failed
call :pub Tools\CertificationServer\Server\Server.csproj           win-x64 CertificationServer || goto failed
call :pub Tools\CertificationServer\Portal\Portal.csproj           win-x64 CertificationPortal || goto failed
echo.
echo Done: %OUT%
exit /b 0

:one
for /r %%f in (%~1.csproj) do if exist "%%f" (
  set RID=win-x64
  if /i "%~1"=="GatewayServer" set RID=win-x86
  if /i "%~1"=="AgentServer" set RID=win-x86
  if /i "%~1"=="SMC" set RID=win-x86
  call :pub "%%f" %%RID%% %~1 || goto failed
  echo Done: %OUT%\%~1
  exit /b 0
)
echo No project %~1.csproj
exit /b 1

:pub
echo Publishing %~3 (%~2) ...
dotnet publish "%~1" %COMMON% -r %~2 -o "%OUT%\%~3"
exit /b %errorlevel%

:failed
echo.
echo Publishing failed.
exit /b 1
