@echo off
setlocal
cd /d "%~dp0"
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "vs=%%i"
if not defined vs exit /b 1
call "%vs%\VC\Auxiliary\Build\vcvars64.bat" || exit /b 1
if not exist out mkdir out
ml64 /nologo /c /Foout\SpinWait.obj Native\SpinWait.asm || exit /b 1
cl /nologo /EHsc /std:c++20 /permissive- /O2 /W4 /WX /MT /DFAT_ASM_WAIT /LD /Fo:out\Pacer.obj Native\Pacer.cpp out\SpinWait.obj user32.lib /link /OUT:out\FrameAtTime.Pacer.dll /IMPLIB:out\Pacer.lib || exit /b 1
cl /nologo /EHsc /std:c++20 /permissive- /O2 /W4 /WX /MT /Fo:out\Cadence.obj /Fe:out\Cadence.exe Tests\Cadence.cpp || exit /b 1
out\Cadence.exe || exit /b 1
cl /nologo /EHsc /std:c++20 /permissive- /O2 /W4 /WX /MT /LD /Fo:out\Advice.obj /Fe:out\FrameAtTime.Advice.dll Native\Advice.cpp /link /IMPLIB:out\Advice.lib || exit /b 1
cl /nologo /utf-8 /EHsc /std:c++20 /permissive- /O2 /W4 /WX /MT /Fo:out\Probe.obj /Fe:out\FrameAtTime.Probe.exe Native\Probe.cpp user32.lib d3d11.lib d3d12.lib dxgi.lib || exit /b 1
dotnet build Tests -c Release -o out\tests --nologo || exit /b 1
dotnet publish App -c Release -o out --no-self-contained --nologo || exit /b 1
copy /y out\FrameAtTime.Probe.exe out\tests\ >nul || exit /b 1
copy /y out\FrameAtTime.Pacer.dll out\tests\ >nul || exit /b 1
copy /y out\FrameAtTime.Advice.dll out\tests\ >nul || exit /b 1
if exist out\PresentMon-2.3.0-x64.exe copy /y out\PresentMon-2.3.0-x64.exe out\tests\ >nul || exit /b 1
out\tests\Tests.exe || exit /b 1
