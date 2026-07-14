$ErrorActionPreference = 'Stop'

$ProjectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$PortalRoot = if ($env:TIA_PORTAL_ROOT) { $env:TIA_PORTAL_ROOT } else { 'F:\TIA21\Portal V21' }
$ApiDirectory = Join-Path $PortalRoot 'PublicAPI\V21\net48'
$Compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$OutputDirectory = Join-Path $ProjectRoot 'bin'
$OutputFile = Join-Path $OutputDirectory 'TiaV21Mcp.exe'

$RequiredFiles = @(
    $Compiler,
    (Join-Path $ApiDirectory 'Siemens.Engineering.Base.dll'),
    (Join-Path $ApiDirectory 'Siemens.Engineering.Step7.dll')
)

foreach ($RequiredFile in $RequiredFiles) {
    if (-not (Test-Path -LiteralPath $RequiredFile)) {
        throw "Required file not found: $RequiredFile"
    }
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

& $Compiler `
    /nologo `
    /target:exe `
    /platform:x64 `
    /optimize+ `
    "/out:$OutputFile" `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Web.Extensions.dll `
    "/reference:$(Join-Path $ApiDirectory 'Siemens.Engineering.Base.dll')" `
    "/reference:$(Join-Path $ApiDirectory 'Siemens.Engineering.Step7.dll')" `
    (Join-Path $ProjectRoot 'TiaV21Mcp.cs') `
    (Join-Path $ProjectRoot 'TiaV21Mcp.Extended.cs')

if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE"
}

Write-Output "Built: $OutputFile"
