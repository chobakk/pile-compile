@echo off
rem Builds dist\PileCompile.exe (single portable file). The database is created next to the exe on first run.
cd /d "%~dp0"
.venv\Scripts\python.exe -m pytest -q -p no:cacheprovider --basetemp=build/pytest-tmp tests || (echo Tests failed - not building & exit /b 1)
.venv\Scripts\python.exe -m PyInstaller --noconfirm --clean --onefile --windowed --name PileCompile ^
  --add-data "app\resources\fonts;app\resources\fonts" ^
  --add-data "migrations;migrations" ^
  --add-data "app\resources\icon.png;app\resources" --icon app\resources\icon.ico ^
  --add-data "app\resources\logo.jpg;app\resources" ^
  --collect-data qtawesome ^
  --hidden-import PySide6.QtCharts ^
  --exclude-module PySide6.QtWebEngineCore --exclude-module PySide6.QtWebEngineWidgets ^
  --exclude-module PySide6.QtPdf --exclude-module PySide6.Qt3DCore --exclude-module PySide6.QtQuick ^
  --exclude-module PySide6.QtQml --exclude-module PySide6.QtMultimedia --exclude-module tkinter ^
  --exclude-module pytest ^
  main.py
if errorlevel 1 (echo Build failed & exit /b 1)
rem Install: the live app and its database live in E:\app (DB sits next to the exe).
if not exist E:\app mkdir E:\app
rem First install copies the exe; after that it lands as PileCompile.new.exe and the app installs it by itself
rem (within a minute if it is open, otherwise on next start).
if not exist E:\app\PileCompile.exe (copy /y dist\PileCompile.exe E:\app\ >nul) else (copy /y dist\PileCompile.exe E:\app\PileCompile.new.exe >nul)
if errorlevel 1 (echo Copy to E:\app failed & exit /b 1)
echo Installed to E:\app
