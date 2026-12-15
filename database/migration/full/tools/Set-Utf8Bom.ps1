param([Parameter(Mandatory=$true)][string]$Path)
$text = [IO.File]::ReadAllText($Path, [Text.Encoding]::UTF8)
[IO.File]::WriteAllText($Path, $text, (New-Object Text.UTF8Encoding $true))
Write-Output "BOM written: $Path"
