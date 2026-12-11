@echo off
rem Build dan publish WideGit sebagai portable single-file win-x64
setlocal
cd /d "%~dp0"

rem Cek dotnet dulu, biar kalau belum terinstall ketahuan langsung
where dotnet >nul 2>&1
if errorlevel 1 (
  echo ERROR: dotnet SDK not found in PATH.
  echo Install .NET 10 SDK dari https://dotnet.microsoft.com/download
  pause
  endlocal
  exit /b 1
)

echo === Build (Release) ===
dotnet build WideGit.csproj -c Release --nologo
if errorlevel 1 goto :failed

rem Bersihkan folder dist agar bebas dari sisa uji coba atau simbol debug lama
if exist "%~dp0dist" rmdir /s /q "%~dp0dist"

echo === Publish win-x64 single-file ===
dotnet publish WideGit.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%~dp0dist" --nologo
if errorlevel 1 goto :failed

rem Hapus file simbol debug agar folder dist hanya berisi executable portable
del /q "%~dp0dist\*.pdb" 2>nul

echo.
echo Done. Output: %~dp0dist\WideGit.exe
for %%F in ("%~dp0dist\WideGit.exe") do echo Size: %%~zF bytes
echo.
echo Portable: copy WideGit.exe anywhere. settings.json is created
echo next to the exe on first run.
pause
endlocal
exit /b 0

:failed
echo Build failed.
pause
endlocal
exit /b 1
