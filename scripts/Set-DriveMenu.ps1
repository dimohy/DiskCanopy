#requires -Version 7.2
# Adds DiskCanopy to the File Explorer context menu of drives for the current user.
[CmdletBinding(DefaultParameterSetName = 'Add')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Add')][string]$Executable,
    [Parameter(Mandatory, ParameterSetName = 'Remove')][switch]$Remove
)
$ErrorActionPreference = 'Stop'
$key = 'HKCU:\Software\Classes\Drive\shell\DiskCanopy'
if ($Remove) {
    if (Test-Path -LiteralPath $key) { Remove-Item -LiteralPath $key -Recurse }
    'Removed DiskCanopy from the drive menu.'
    return
}

$app = (Resolve-Path -LiteralPath $Executable).ProviderPath
if (-not (Test-Path -LiteralPath $app -PathType Leaf)) { throw "Not a file: $app" }
$label = (Get-UICulture).TwoLetterISOLanguageName -eq 'ko' ? 'DiskCanopy로 용량 분석' : 'Analyze with DiskCanopy'
$null = New-Item -Path "$key\command" -Force
Set-Item -LiteralPath $key -Value $label
Set-ItemProperty -LiteralPath $key -Name Icon -Value "`"$app`",0"
# Explorer expands %1 to C:\ and a backslash before the closing quote would escape it.
# The trailing dot keeps the quote intact and names the same folder.
Set-Item -LiteralPath "$key\command" -Value "`"$app`" `"%1.`""
"$label -> $((Get-Item -LiteralPath "$key\command").GetValue(''))"
