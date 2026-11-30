param([string]$TargetAddress='127.0.0.1')
$env:PYTHONDONTWRITEBYTECODE='1'
$env:PYTHONPYCACHEPREFIX='D:\Codexput\VernierBreathingRuntime\pycache'
& 'E:\anaconda3\python.exe' -B (Join-Path $PSScriptRoot 'vernier_usb.py') --target $TargetAddress
if ($LASTEXITCODE -ne 0) { Write-Host 'Acquisition failed. Check the USB connection and the message above.' -ForegroundColor Red }
