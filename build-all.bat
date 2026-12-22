@echo off
setlocal
pushd "%~dp0" || exit /b 1
dotnet build IL2CPP\Subtitle.IL2CPP.csproj -c Release -t:Package %*
set "result=%errorlevel%"
popd
exit /b %result%
