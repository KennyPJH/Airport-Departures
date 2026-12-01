param(
    [Parameter(Mandatory)][string]$LauncherPath,
    [Parameter(Mandatory)][string]$PayloadPath,
    [Parameter(Mandatory)][string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$launcher = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $LauncherPath).Path)
$payload = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $PayloadPath).Path)
$image = [Reflection.Assembly]::Load($launcher)
$replacement = [Reflection.Assembly]::Load($payload)
if ($image.GetName().Name -ne 'PKX-Departures-HD' -or $replacement.GetName().Name -ne 'PKX Departures' -or
    ($image.GetManifestResourceNames() -join ',') -ne 'original' -or !$image.GetType('Skin')) {
    throw 'Unexpected HD launcher or flight-data assembly.'
}

function Align([int]$value, [int]$boundary) {
    [int]([Math]::Ceiling($value / [double]$boundary) * $boundary)
}

$reader = [Reflection.PortableExecutable.PEReader]::new([IO.MemoryStream]::new($launcher))
try {
    $headers = $reader.PEHeaders
    $pe = $headers.PEHeader
    $last = $headers.SectionHeaders[$headers.SectionHeaders.Length - 1]
    if ($last.Name -ne '.reloc' -or $last.PointerToRawData + $last.SizeOfRawData -ne $launcher.Length -or
        $pe.CertificateTableDirectory.Size -ne 0 -or $headers.CorHeader.StrongNameSignatureDirectory.Size -ne 0) {
        throw 'The HD launcher image layout does not match the unsigned build.'
    }

    # Extend the existing last section with readable resource data. The launcher IL, metadata,
    # existing resource bytes, and HD Skin methods remain at their original offsets.
    $resourceSize = 4 + $payload.Length
    $newVirtualSize = $last.SizeOfRawData + $resourceSize
    $newRawSize = Align $newVirtualSize $pe.FileAlignment
    $resourceRva = $last.VirtualAddress + $last.SizeOfRawData
    $sectionHeader = $headers.PEHeaderStartOffset + $headers.CoffHeader.SizeOfOptionalHeader +
        40 * ($headers.SectionHeaders.Length - 1)
    $result = [byte[]]::new($last.PointerToRawData + $newRawSize)
    [Array]::Copy($launcher, $result, $launcher.Length)

    function WriteInt([int]$offset, [int]$value) {
        [BitConverter]::GetBytes($value).CopyTo($result, $offset)
    }

    WriteInt ($headers.CorHeaderStartOffset + 24) $resourceRva
    WriteInt ($headers.CorHeaderStartOffset + 28) $resourceSize
    WriteInt ($sectionHeader + 8) $newVirtualSize
    WriteInt ($sectionHeader + 16) $newRawSize
    WriteInt ($sectionHeader + 36) ([int]$last.SectionCharacteristics -band (-bnot 0x02000000))
    WriteInt ($headers.PEHeaderStartOffset + 8) ($pe.SizeOfInitializedData + $newRawSize - $last.SizeOfRawData)
    WriteInt ($headers.PEHeaderStartOffset + 56) (Align ($last.VirtualAddress + $newVirtualSize) $pe.SectionAlignment)
    WriteInt ($headers.PEHeaderStartOffset + 64) 0
    WriteInt $launcher.Length $payload.Length
    $payload.CopyTo($result, $launcher.Length + 4)

    $fixed = [Reflection.Assembly]::Load($result)
    $resource = $fixed.GetManifestResourceStream('original')
    try {
        $actual = [IO.MemoryStream]::new()
        try {
            $resource.CopyTo($actual)
            if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($actual.ToArray())) -ne
                [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($payload))) {
                throw 'The embedded flight-data assembly did not match.'
            }
        } finally { $actual.Dispose() }
    } finally { $resource.Dispose() }

    [IO.File]::WriteAllBytes([IO.Path]::GetFullPath($OutputPath), $result)
} finally { $reader.Dispose() }
