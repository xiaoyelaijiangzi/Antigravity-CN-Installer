@echo off
setlocal enabledelayedexpansion

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] Cannot find .NET Framework csc.exe at "%CSC%"
    exit /b 1
)

if not exist "dist" mkdir "dist"

echo Building dist\AntigravityCNInstaller.exe ...
"%CSC%" /nologo /utf8output /optimize+ /target:exe /platform:anycpu ^
    /win32manifest:app.manifest ^
    /out:dist\AntigravityCNInstaller.exe ^
    /reference:System.dll ^
    /reference:System.Core.dll ^
    /reference:System.Net.Http.dll ^
    /reference:System.Web.Extensions.dll ^
    src\*.cs

if errorlevel 1 (
    echo [ERROR] Build failed!
    exit /b 1
)

echo [OK] Built dist\AntigravityCNInstaller.exe
endlocal
