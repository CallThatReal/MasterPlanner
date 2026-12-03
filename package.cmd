@rem Copyright (C) 2026 MasterPlanner contributors.
@rem SPDX-License-Identifier: GPL-3.0-or-later

@echo off
setlocal DisableDelayedExpansion
set "PSModulePath="
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\package.ps1" %*
exit /b %errorlevel%
