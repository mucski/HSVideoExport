#!/bin/sh
# Builds the plugin (auto-copies to Plugins) and runs the core tests.
M="C:/Program Files (x86)/Microsoft Visual Studio/2019/BuildTools/MSBuild/Current/Bin/MSBuild.exe"
cd "$(dirname "$0")"
rm -f Tests/bin/HSVideoExport.Tests.exe; "$M" Tests/HSVideoExport.Tests.csproj -v:m -nologo | grep -E "error|warn CS|->" ; Tests/bin/HSVideoExport.Tests.exe || exit 1
[ "$1" = "tests" ] && exit 0
"$M" HSVideoExport.csproj -p:Configuration=Release -v:m -nologo | grep -E "error|warning CS|->"
