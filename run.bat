@echo off
rem Usa el SDK de .NET 10 instalado en el perfil si existe (el de Program Files puede ser mas viejo).
set DOTNET=dotnet
if exist "%USERPROFILE%\.dotnet\dotnet.exe" set DOTNET="%USERPROFILE%\.dotnet\dotnet.exe"
%DOTNET% run --project src/RemoteClanker.Client
