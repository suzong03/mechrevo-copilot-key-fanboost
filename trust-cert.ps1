param(
    [Parameter(Mandatory = $true)][string]$CertPath,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'
$expectedThumbprint = '26A6412CBCD50E02D0C83CB6A32CFDA2249F0692'

try {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'This script must run as administrator.'
    }
    if (-not (Test-Path -LiteralPath $CertPath)) {
        throw "Certificate file not found: $CertPath"
    }

    $certificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($CertPath)
    if ($certificate.Thumbprint -ne $expectedThumbprint) {
        throw "Unexpected certificate thumbprint: $($certificate.Thumbprint)"
    }

    $store = New-Object System.Security.Cryptography.X509Certificates.X509Store('TrustedPeople', 'LocalMachine')
    $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
    try {
        $existing = @($store.Certificates | Where-Object { $_.Thumbprint -eq $expectedThumbprint })
        if ($Remove) {
            foreach ($item in $existing) {
                $store.Remove($item)
            }
            Write-Output 'Removed certificate from LocalMachine TrustedPeople.'
        }
        else {
            if ($existing.Count -eq 0) {
                $store.Add($certificate)
                Write-Output 'Added certificate to LocalMachine TrustedPeople.'
            }
            else {
                Write-Output 'Certificate is already in LocalMachine TrustedPeople.'
            }
        }
    }
    finally {
        $store.Close()
    }
}
catch {
    Write-Error $_.Exception.Message
    exit 1
}
