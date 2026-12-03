@echo off
setlocal

set "PROJ=%~dp0src\ParkWise.App\ParkWise.App.csproj"

if not exist "%PROJ%" (
    echo Nao foi encontrado: "%PROJ%"
    pause
    exit /b 1
)

where dotnet >nul 2>nul
if errorlevel 1 (
    echo O SDK .NET 10 nao esta instalado: https://dotnet.microsoft.com/download/dotnet/10.0
    pause
    exit /b 1
)

dotnet run --project "%PROJ%"
if errorlevel 1 pause
