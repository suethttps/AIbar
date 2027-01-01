# Compila o AIBar.exe com o compilador C# que ja vem no Windows.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$PSScriptRoot\AIBar.exe" "/win32manifest:$PSScriptRoot\app.manifest" "/win32icon:$PSScriptRoot\instalador\aibar.ico" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "$PSScriptRoot\Uso.cs" "$PSScriptRoot\Bandeja.cs"
exit $LASTEXITCODE
