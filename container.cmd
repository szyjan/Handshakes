@echo off
rem Runs Handshakes in a container at http://localhost:5081, with its own copy of the data. Rancher Desktop must be running.
rem   container.cmd         starts it, and builds it first if there is no image yet
rem   container.cmd update  builds the current code with the newest security updates, then starts it
rem   container.cmd stop    stops it, and keeps the data
setlocal
cd /d "%~dp0"
if exist local-env.cmd call .\local-env.cmd

rem Fixed here, because the checks below must look at the same container and port.
set "HANDSHAKES_NAME=handshakes"
set "HANDSHAKES_PORT=5081"

docker info >nul 2>&1 || (echo Docker does not answer. Start Rancher Desktop, wait until it is ready, and try again. && exit /b 1)

if /i "%~1"=="stop" (
  docker compose stop
  exit /b
)
if /i "%~1"=="update" goto build
if not "%~1"=="" (
  echo Unknown command "%~1". Use container.cmd, container.cmd update or container.cmd stop.
  exit /b 1
)
docker image inspect %HANDSHAKES_NAME% >nul 2>&1 && goto start

:build
docker compose build --pull || (echo The build failed. Nothing was changed. && exit /b 1)

:start
rem Containers use Linux names for time zones, and Node knows the one of this computer.
for /f "delims=" %%z in ('node -p "Intl.DateTimeFormat().resolvedOptions().timeZone" 2^>nul') do set "HANDSHAKES_TIME_ZONE=%%z"
if not defined HANDSHAKES_TIME_ZONE echo Node.js was not found, so the app uses UTC instead of the time of this computer.

rem Does nothing if the volume is already there.
docker volume create %HANDSHAKES_NAME%-data >nul || exit /b 1
docker compose up --detach --no-build || exit /b 1

echo Waiting for the app. This can take a few minutes when it upgrades the database.
set tries=0

:wait
rem The app has no login. compose.yaml limits it to this computer, and this checks that Rancher really does so.
rem 0: only this computer. 3: nothing listens yet. Anything else: others can reach it, or the check itself failed.
powershell -NoProfile -Command "try { $l = @((Get-NetTCPConnection -State Listen -ErrorAction Stop | Where-Object LocalPort -eq %HANDSHAKES_PORT%).LocalAddress) } catch { exit 1 }; if (-not $l) { exit 3 }; if ($l | Where-Object { $_ -notin '127.0.0.1', '::1' }) { exit 1 }; exit 0"
set who=%errorlevel%
if not "%who%"=="0" if not "%who%"=="3" goto exposed
if "%who%"=="0" curl --silent --fail --output nul --max-time 5 http://localhost:%HANDSHAKES_PORT%/api/backups && goto answers
docker compose ps --status running --quiet | findstr . >nul || goto failed
set /a tries+=1
if %tries% geq 180 goto slow
ping -n 2 127.0.0.1 >nul
goto wait

:answers
rem Older images of this app only take up space.
docker image prune --force --filter label=app=handshakes >nul
echo.
echo Handshakes runs in a container at http://localhost:%HANDSHAKES_PORT%
echo Its data is separate from start.cmd. Stop it with: container.cmd stop
exit /b 0

:slow
if not "%who%"=="0" goto exposed
echo The app still does not answer. It keeps running, because it may be upgrading a large database.
echo Look at what it is doing with: docker compose logs. Run container.cmd again to keep waiting.
exit /b 1

:failed
docker compose logs --tail 40
echo.
echo The app did not start. The reason is probably in the lines above. The data is still there.
echo If the database is damaged, follow "Container" in docs\overview.md instead of the steps above.
docker compose stop
exit /b 1

:exposed
echo It is not certain that only this computer can reach the app, and it has no login. Stopping it.
docker compose stop && echo Stopped. || echo IT COULD NOT BE STOPPED. Quit Rancher Desktop to be safe.
exit /b 1
