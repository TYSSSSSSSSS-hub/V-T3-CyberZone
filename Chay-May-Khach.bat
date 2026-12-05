@echo off
chcp 65001 >nul
title VT3 CyberZone - App May Khach (Khoa May Tram)
cd /d "%~dp0"

echo ========================================================
echo        KHOI DONG APP MAY KHACH VT3 CYBERZONE
echo ========================================================
echo.

where dotnet >nul 2>&1
if %errorlevel% neq 0 (
    if exist "%~dp0..\.dotnet\dotnet.exe" (
        set "DOTNET_CMD=%~dp0..\.dotnet\dotnet.exe"
    ) else if exist "%~dp0.dotnet\dotnet.exe" (
        set "DOTNET_CMD=%~dp0.dotnet.exe"
    ) else (
        echo [LOI] May chua cai dat .NET 10 Desktop Runtime!
        echo Vui long tai va cai dat .NET 10 tai:
        echo https://dotnet.microsoft.com/download/dotnet/10.0
        echo.
        pause
        exit /b 1
    )
) else (
    set "DOTNET_CMD=dotnet"
)

echo Dang mo man hinh khoa May Khach...
echo (Meo danh cho Quan tri vien khi test: bam Ctrl + Shift + Q va nhap TK Admin de thoat khoa may)
cd "%~dp0src\VT3CyberZone.Client"
%DOTNET_CMD% run
pause
