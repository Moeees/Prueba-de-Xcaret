$ErrorActionPreference = 'Stop'
$target = Join-Path $env:RUNNER_TEMP ('valet-install-test-' + [guid]::NewGuid())
$setup = Start-Process -FilePath (Resolve-Path 'dist/ValetXcaret-Experimental-Setup.exe').Path `
    -ArgumentList ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR="' + $target + '"') -Wait -PassThru
if ($setup.ExitCode -ne 0) { throw "Falló la instalación automatizada: $($setup.ExitCode)." }
$installed = Join-Path $target 'ValetXcaret.exe'
$uninstall = Join-Path $target 'unins000.exe'
if ((Get-FileHash $installed).Hash -ne (Get-FileHash 'publish/ValetXcaret.exe').Hash) {
    throw 'El ejecutable instalado difiere del ejecutable firmado.'
}
if (Get-ChildItem $target -Filter '*Server.exe' -Recurse) {
    throw 'El instalador contiene un ejecutable de servidor.'
}
$signer = (Get-AuthenticodeSignature $installed).SignerCertificate
if (!$signer -or (Get-AuthenticodeSignature $uninstall).SignerCertificate.Thumbprint -ne $signer.Thumbprint) {
    throw 'El desinstalador no tiene la firma esperada.'
}
$removed = Start-Process -FilePath $uninstall -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru
if ($removed.ExitCode -ne 0 -or (Test-Path $installed)) {
    throw 'Falló la desinstalación automatizada.'
}
Write-Host 'Instalación y desinstalación verificadas en el runner Windows.'
