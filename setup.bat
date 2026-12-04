@echo off
rem One-time developer setup: creates .venv and installs packages (needs Python 3.12 and internet once)
cd /d "%~dp0"
py -3.12 -m venv .venv || python -m venv .venv
.venv\Scripts\python.exe -m pip install --upgrade pip
.venv\Scripts\python.exe -m pip install -r requirements.txt
