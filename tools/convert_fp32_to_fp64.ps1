param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$Destination
)

$text = [IO.File]::ReadAllText($Source)
$text = $text.Replace('Fp32', 'Fp64')
$text = $text.Replace('MathF.', 'Math.')
$text = $text.Replace('ConstantsFp32', 'Constants<double>')
$text = $text.Replace('Vector<float>', 'Vector<double>')
$text = $text.Replace('float[]', 'double[]')
$text = [regex]::Replace($text, '\bfloat\b', 'double')
$text = [regex]::Replace($text, '(?<![\w.])(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?f\b', '$1$2')
$text = $text.Replace('WindowBuilder.OfType', 'WindowBuilder64.OfType')
$text = $text.Replace('SignalFp64 signal', 'SignalFp64 signal')
[IO.File]::WriteAllText($Destination, $text)
Write-Output "wrote $Destination"
