@echo off
setlocal
cd /d "%~dp0"
if not exist out\streamline\include\sl.h (
  echo Run Tests\Get-Streamline.ps1 first.
  exit /b 1
)
if not defined VCToolsInstallDir (
  for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do call "%%i\VC\Auxiliary\Build\vcvars64.bat"
)
if not exist out\RTX mkdir out\RTX
fxc /nologo /T cs_5_0 /E scene /O3 /WX /Vn g_scene /Fh out\RtxScene.h Native\RtxScene.hlsl || exit /b 1
cl /nologo /utf-8 /EHsc /std:c++20 /permissive- /O2 /W4 /WX /MT /Iout /external:Iout\streamline\include /external:W0 /Fo:out\Rtx.obj /Fe:out\RTX\FrameAtTime.RTX.exe Native\Rtx.cpp out\streamline\lib\x64\sl.interposer.lib d3d12.lib user32.lib || exit /b 1
