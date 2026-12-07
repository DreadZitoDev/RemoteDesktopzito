@echo off
rem Genera publish\RemoteClanker.exe: un solo archivo que funciona sin instalar .NET.
set DOTNET=dotnet
if exist "%USERPROFILE%\.dotnet\dotnet.exe" set DOTNET="%USERPROFILE%\.dotnet\dotnet.exe"
%DOTNET% publish src/RemoteClanker.Client -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
