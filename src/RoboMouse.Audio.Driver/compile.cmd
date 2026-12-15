@echo off
setlocal
cd /d "%~dp0"
set "wdk=%CD%\obj\c"
set "sdk=%WindowsSdkDir%Include\10.0.26100.0"
set "km=%wdk%\Include\10.0.26100.0\km"
set "src=%CD%\obj\sysvad"
set "out=%CD%\bin"
if not exist bin mkdir bin
set "INCLUDE=%CD%;%src%;%src%\EndpointsCommon;%src%\TabletAudioSample;%km%;%km%\crt;%wdk%\Include\wdf\kmdf\1.33;%sdk%\shared;%sdk%\ucrt;%INCLUDE%"
set "LIB=%wdk%\Lib\10.0.26100.0\km\x64;%wdk%\Lib\wdf\kmdf\x64\1.33;%LIB%"
cd obj
cl /nologo /c /MP /kernel /O2 /GS /Zl /W3 /Zp8 /guard:cf /D_AMD64_ /DAMD64 /D_WIN64 /D_WIN32_WINNT=0x0A00 /DNTDDI_VERSION=0x0A00000C /DUNICODE /D_UNICODE /DSYSVAD_USB_SIDEBAND /DPC_IMPLEMENTATION /D_USE_WAVERT_ /D_USE_IPortClsRuntimePower /D_NEW_DELETE_OPERATORS_ /DKMDF_VERSION_MAJOR=1 /DKMDF_VERSION_MINOR=33 /DDEBUG_LEVEL=DEBUGLVL_TERSE sysvad\*.cpp sysvad\EndpointsCommon\*.cpp sysvad\TabletAudioSample\*.cpp || exit /b 1
link /nologo /driver /kernel /subsystem:native,10.00 /entry:FxDriverEntry /nodefaultlib /dynamicbase /nxcompat /guard:cf /integritycheck /opt:ref /out:"%out%\RoboMouseMic.sys" *.obj portcls.lib stdunk.lib libcntpr.lib ntoskrnl.lib hal.lib wmilib.lib wdfldr.lib wdfdriverentry.lib bufferoverflowfastfailk.lib || exit /b 1
copy /y ..\RoboMouseMic.inf "%out%\" >nul || exit /b 1
"%wdk%\bin\10.0.26100.0\x64\apivalidator.exe" -BinaryPath:"%out%\RoboMouseMic.sys" -SupportedApiXmlFiles:"%wdk%\build\10.0.26100.0\universalDDIs\x64\UniversalDDIs.xml" || exit /b 1
"%wdk%\tools\10.0.26100.0\x64\infverif.exe" /w "%out%\RoboMouseMic.inf" || exit /b 1
"%wdk%\bin\10.0.26100.0\x86\Inf2Cat.exe" /driver:"%out%" /os:10_NI_X64 || exit /b 1
