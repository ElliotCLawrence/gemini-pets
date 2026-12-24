@echo off
setlocal
set "EXE=%~dp0GeminiPets.exe"
if not exist "%EXE%" (
  set "EXE=%~dp0src\GeminiPets\bin\Release\net10.0-windows\GeminiPets.exe"
)
if not exist "%EXE%" (
  echo GeminiPets.exe not found. Build it first with:
  echo   dotnet build "%~dp0src\GeminiPets\GeminiPets.csproj" -c Release
  exit /b 1
)
start "" "%EXE%"
endlocal
