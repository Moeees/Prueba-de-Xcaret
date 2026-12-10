$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Set-Location (Split-Path $PSScriptRoot -Parent)

if (!$env:VALET_SIGN_PFX -or !$env:VALET_SIGN_PASSWORD) {
    throw 'Faltan los secretos de firma de Valet en GitHub Actions.'
}
$signTool = (Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1).FullName
$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
if (!(Test-Path $iscc)) { throw 'Inno Setup no está disponible.' }
Add-Type -Path "$PSScriptRoot\Verify-Authenticode.cs"

function Assert-Signature([string]$file, [string]$thumbprint, [bool]$selfSigned) {
    $file = (Resolve-Path $file).Path
    $signature = Get-AuthenticodeSignature -LiteralPath $file
    if (!$signature.SignerCertificate -or $signature.SignerCertificate.Thumbprint -ne $thumbprint) {
        throw "El certificado de firma no corresponde al esperado en $file."
    }
    $result = [AuthenticodeIntegrity]::Verify($file)
    # A self-signed root can be untrusted even when the signature protects the intact file.
    if ($result -ne '00000000' -and !($selfSigned -and $result -eq '800B0109')) {
        throw "WinVerifyTrust devolvió $result para $file."
    }

    $modified = Join-Path $env:RUNNER_TEMP ('valet-tampered-' + [guid]::NewGuid() + '.exe')
    try {
        $bytes = [IO.File]::ReadAllBytes($file)
        $bytes[64] = $bytes[64] -bxor 1
        [IO.File]::WriteAllBytes($modified, $bytes)
        if ([AuthenticodeIntegrity]::Verify($modified) -ne '80096010') {
            throw "La comprobación de integridad no rechazó la copia alterada de $file."
        }
    } finally {
        Remove-Item $modified -Force -ErrorAction SilentlyContinue
    }
    Write-Host "Firma y digest comprobados: $file (WinVerifyTrust $result)."
}

$cert = $null
$pfx = Join-Path $env:RUNNER_TEMP ('valet-signing-' + [guid]::NewGuid() + '.pfx')
try {
    $encoded = $env:VALET_SIGN_PFX.Trim().Trim([char]0xfeff).Trim('"').Trim("'")
    $encoded = $encoded -replace '-----BEGIN (?:PKCS12|PFX)-----|-----END (?:PKCS12|PFX)-----|\s', ''
    $encoded = $encoded.Replace('-', '+').Replace('_', '/')
    $encoded += '=' * ((4 - $encoded.Length % 4) % 4)
    try {
        [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($encoded))
    } catch [FormatException] {
        throw 'VALET_SIGN_PFX debe contener el PFX existente codificado en Base64.'
    }
    Remove-Variable encoded
    $password = ConvertTo-SecureString $env:VALET_SIGN_PASSWORD -AsPlainText -Force
    try {
        $cert = @(Import-PfxCertificate -FilePath $pfx -CertStoreLocation Cert:\CurrentUser\My -Password $password |
            Where-Object HasPrivateKey)
    } catch {
        throw 'Windows no pudo importar el PFX. Compruebe que VALET_SIGN_PFX contiene el PFX existente y que VALET_SIGN_PASSWORD es su contraseña.'
    }
    if ($cert.Count -ne 1) { throw 'El PFX debe contener un único certificado con clave privada.' }
    $cert = $cert[0]
    $thumb = $cert.Thumbprint
    $selfSigned = $cert.Subject -eq $cert.Issuer
    New-Item -ItemType Directory -Path dist -Force | Out-Null

    & $signTool sign /fd SHA256 /sha1 $thumb publish/ValetXcaret.exe
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo firmar ValetXcaret.exe.' }

    $innoSigner = '/SValet=$q' + $signTool + '$q sign /fd SHA256 /sha1 ' + $thumb + ' $f'
    & $iscc $innoSigner installer/ValetXcaret.Experimental.iss
    if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación o firma del instalador.' }

    Export-Certificate -Cert $cert -FilePath dist/ValetXcaret-Public.cer | Out-Null
    $exported = [Security.Cryptography.X509Certificates.X509Certificate2]::new(
        (Resolve-Path dist/ValetXcaret-Public.cer).Path)
    if ($exported.HasPrivateKey -or $exported.Thumbprint -ne $thumb) {
        throw 'El certificado público no coincide con el firmante.'
    }

    Assert-Signature publish/ValetXcaret.exe $thumb $selfSigned
    Assert-Signature dist/ValetXcaret-Experimental-Setup.exe $thumb $selfSigned
} finally {
    foreach ($item in @($cert)) {
        if ($item) { Remove-Item ("Cert:\CurrentUser\My\" + $item.Thumbprint) -ErrorAction SilentlyContinue }
    }
    Remove-Item $pfx -Force -ErrorAction SilentlyContinue
}
