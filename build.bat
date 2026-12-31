@echo off
chcp 65001 >nul
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo 未找到 .NET Framework 4.x csc.exe 编译器
    pause
    exit /b 1
)
"%CSC%" /nologo /target:winexe /optimize+ /warn:4 /platform:x64 /out:"%~dp0BatteryWidget.exe" "%~dp0src\BatteryWidget.cs"
if %errorlevel% equ 0 (
    echo 编译成功: %~dp0BatteryWidget.exe
) else (
    echo 编译失败
)
