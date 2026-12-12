@echo off
setlocal
cd /d "%~dp0"
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "vs=%%i"
if not defined vs exit /b 1
call "%vs%\VC\Auxiliary\Build\vcvars64.bat" || exit /b 1
if not exist out mkdir out
cl /nologo /EHsc /std:c++20 /permissive- /O2 /W4 /WX /MT /Fo:out\Cadence.obj /Fe:out\Cadence.exe Tests\Cadence.cpp || exit /b 1
out\Cadence.exe || exit /b 1
cl /nologo /EHsc /std:c++20 /permissive- /O2 /W4 /WX /MT /LD /Fo:out\Advice.obj /Fe:out\FrameAtTime.Advice.dll Native\Advice.cpp /link /IMPLIB:out\Advice.lib || exit /b 1
if exist out\streamline\include\sl.h (
  call build-rtx.cmd || exit /b 1
)
cl /nologo /EHsc /std:c++20 /permissive- /O2 /W4 /WX /MT /Fo:out\WarpGpu.obj /Fe:out\WarpGpu.exe Tests\WarpGpu.cpp d3d11.lib user32.lib windowsapp.lib || exit /b 1
cl /nologo /utf-8 /EHsc /std:c++20 /permissive- /O2 /W4 /WX /MT /Fo:out\Probe.obj /Fe:out\FrameAtTime.Probe.exe Native\Probe.cpp user32.lib d3d11.lib dxgi.lib || exit /b 1
cl /nologo /utf-8 /EHsc /std:c++20 /permissive- /O2 /W4 /WX /MT /Fo:out\Output.obj /Fe:out\FrameAtTime.Output.exe Native\Output.cpp user32.lib d3d11.lib dxgi.lib dwmapi.lib windowsapp.lib || exit /b 1
dotnet build Tests -c Release -o out\tests --nologo || exit /b 1


dotnet publish App -c Release -o out --no-self-contained --nologo || exit /b 1
copy /y out\FrameAtTime.Probe.exe out\tests\ >nul || exit /b 1
copy /y out\FrameAtTime.Output.exe out\tests\ >nul || exit /b 1
copy /y out\FrameAtTime.Advice.dll out\tests\ >nul || exit /b 1
if exist out\RTX\FrameAtTime.RTX.exe (
    if not exist out\tests\RTX mkdir out\tests\RTX
    copy /y out\RTX\*.dll out\tests\RTX\ >nul || exit /b 1
    copy /y out\RTX\FrameAtTime.RTX.exe out\tests\RTX\ >nul || exit /b 1
)
out\tests\Tests.exe || exit /b 1
