Push-Location $PSScriptRoot
try {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /out:Nook.exe /win32icon:nook.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll *.cs
    if ($LASTEXITCODE -eq 0) { .\Nook.exe --self-test | Write-Output }
}
finally {
    Pop-Location
}
exit $LASTEXITCODE
