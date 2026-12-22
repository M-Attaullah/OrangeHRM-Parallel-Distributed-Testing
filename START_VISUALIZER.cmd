@echo off
setlocal
cd /d "%~dp0"
title OrangeHRM PDC - Windows x64 - Keep this window open
echo OrangeHRM PDC - Windows x64 - No NuGet restore
echo Dashboard: http://127.0.0.1:8768/visualizer.html
echo Keep this window open while running tests.
if not exist ".\src\runner.py" goto missing
if not exist ".\runner-win-x64\OrangePdc.exe" goto missing
python -c "import sys; sys.exit(0 if sys.version_info >= (3,8) else 1)" >nul 2>&1
if not errorlevel 1 goto python
py -3 -c "import sys; sys.exit(0 if sys.version_info >= (3,8) else 1)" >nul 2>&1
if not errorlevel 1 goto py
echo Please install Python 3.8 or newer with the Python launcher or add Python to PATH.
goto failed
:missing
echo Use Extract All on the complete ZIP. Run this file inside the extracted folder.
goto failed
:python
python -u ".\src\runner.py" --chrome --port 8768
goto done
:py
py -3 -u ".\src\runner.py" --chrome --port 8768
:done
if not errorlevel 1 exit /b 0
:failed
pause
exit /b 1
