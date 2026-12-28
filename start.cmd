@echo off
rem Builds and starts Handshakes, then serves it at http://localhost:5080. Stop it with Ctrl+C.
setlocal
cd /d "%~dp0"
if exist local-env.cmd call .\local-env.cmd

rem Sample people live in their own folder, next to the repository and never inside it.
if not defined Handshakes__DataFolder (
  set "Handshakes__DataFolder=%~dp0..\handshakes-data\sample"
  set "Handshakes__SampleData=true"
)

rem Installs the frontend packages again only when the list of packages has changed.
fc /b web\package-lock.json web\node_modules\.installed-lock.json >nul 2>&1 || (call npm ci --prefix web && copy /y web\package-lock.json web\node_modules\.installed-lock.json >nul) || exit /b 1
dotnet build src\Handshakes.Api || exit /b 1
call npm run --prefix web api-types || exit /b 1
call npm run --prefix web build || exit /b 1

echo.
echo Handshakes is starting at http://localhost:5080
dotnet run --project src\Handshakes.Api --no-build
