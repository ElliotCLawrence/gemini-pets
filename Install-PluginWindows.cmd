@echo off
setlocal
set "REPO_DIR=%~dp0"
if "%REPO_DIR:~-1%"=="\" set "REPO_DIR=%REPO_DIR:~0,-1%"
set "SRC=%REPO_DIR%\plugin"
set "DEST=%USERPROFILE%\.gemini\config\plugins\gemini-pets"
set "POINTER=%USERPROFILE%\.gemini\gemini-pets-path.txt"

if not exist "%USERPROFILE%\.gemini\config\plugins" mkdir "%USERPROFILE%\.gemini\config\plugins"
if exist "%DEST%" rmdir /s /q "%DEST%"
xcopy "%SRC%" "%DEST%\" /E /I /Q /Y >nul
powershell -NoProfile -Command "[System.IO.File]::WriteAllText('%POINTER%', '%REPO_DIR%', (New-Object System.Text.UTF8Encoding($false)))"

echo Installed gemini-pets Antigravity plugin to %DEST%
echo Pointed %POINTER% -^> %REPO_DIR%
endlocal
