@echo off
setlocal
pushd "%~dp0" || exit /b 1
dotnet build Subtitle\IL2CPP\Subtitle.IL2CPP.csproj -c Release -t:Package %*
if errorlevel 1 goto done
if defined FikaCorePath dotnet build FikaAddons\Subtitle.Fika.csproj -c Release -t:Package %*
:done
set "result=%errorlevel%"
popd
exit /b %result%
