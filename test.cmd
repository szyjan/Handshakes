@echo off
rem Runs every check: the backend tests, the frontend build and the frontend tests.
setlocal
cd /d "%~dp0"
if exist local-env.cmd call local-env.cmd

rem Installs the frontend packages again only when the list of packages has changed.
fc /b web\package-lock.json web\node_modules\.installed-lock.json >nul 2>&1 || (call npm ci --prefix web && copy /y web\package-lock.json web\node_modules\.installed-lock.json >nul) || exit /b 1
dotnet test || exit /b 1
call npm run --prefix web api-types || exit /b 1
call npm run --prefix web build || exit /b 1
call npm test --prefix web || exit /b 1
echo.
echo All checks passed.
