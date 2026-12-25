@echo off
rem Double-click to start kurohaMTL (after the setup steps in README.md).
cd /d "%~dp0"
if exist .venv\Scripts\python.exe (
  .venv\Scripts\python.exe -m kurohamtl %*
) else (
  python -m kurohamtl %*
)
pause
