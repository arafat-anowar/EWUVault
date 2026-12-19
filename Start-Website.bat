@echo off
title EWU Vault - Local Website Server
cd /d "%~dp0"
echo Starting EWU Vault Website on http://127.0.0.1:3847 ...
start "" "http://127.0.0.1:3847"
node server.js
pause
