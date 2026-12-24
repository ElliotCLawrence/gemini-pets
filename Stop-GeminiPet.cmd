@echo off
taskkill /IM GeminiPets.exe /F >nul 2>&1
if %ERRORLEVEL%==0 (
  echo Stopped GeminiPets.exe.
) else (
  echo GeminiPets.exe was not running.
)
