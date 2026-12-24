# Regenerates the checked-in SPIR-V from the GLSL compute shaders.
# Requires glslang or glslangValidator. The build does not run this script.
# Double variants enable GL_EXT_shader_explicit_arithmetic_types_float64 and target Vulkan 1.2.
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$validator = $env:GLSLANG
if (-not $validator) {
    foreach ($name in @("glslangValidator", "glslang")) {
        $cmd = Get-Command $name -ErrorAction SilentlyContinue
        if ($cmd) { $validator = $cmd.Source; break }
    }
}
if (-not $validator) { throw "glslang was not found. Set GLSLANG to the executable." }

function Compile([string]$source, [string]$output) {
    & $validator -V --target-env vulkan1.2 $source -o $output
    if ($LASTEXITCODE -ne 0) { throw "glslang failed for $source" }
}

function To-Double([string]$text) {
    $text = $text -replace '\bfloat\b', 'double'
    $text = $text -replace '(?<![\w.])(\d+\.\d+)', '${1}LF'
    if ($text -notmatch 'GL_EXT_shader_explicit_arithmetic_types_float64') {
        $text = $text -replace '(#version 450\r?\n)', "`$1#extension GL_EXT_shader_explicit_arithmetic_types_float64 : require`n"
    }
    return $text
}

# These have a handwritten *_f64.comp because a blind widening breaks push constants or float64 builtins.
$hand = @(
    'scale', 'reduce', 'log', 'atan2', 'sin', 'cos', 'polar', 'welch_scale', 'istft_normalize', 'dct2_norm', 'dct_inv_norm',
    'phase_unwrap', 'complex_exp', 'goertzel', 'lomb_scargle', 'ar_spectrum', 'lifter', 'lpcc', 'nonlinearity', 'sinc_resample', 'count_above', 'add_epsilon', 'covariance_solve'
)

Get-ChildItem $here -Filter *.comp | Where-Object { $_.Name -ne 'stockham.comp' -and $_.Name -notlike '*_f64.comp' } | ForEach-Object {
    $out = Join-Path $here ($_.BaseName + '.spv')
    Compile $_.FullName $out
    if ($hand -contains $_.BaseName) { return }
    $wide = To-Double (Get-Content $_.FullName -Raw)
    $temp = Join-Path $here ('_' + $_.BaseName + '_f64.comp')
    Set-Content -Path $temp -Value $wide -Encoding ascii
    try { Compile $temp (Join-Path $here ($_.BaseName + '_f64.spv')) }
    finally { Remove-Item $temp -ErrorAction SilentlyContinue }
}

Get-ChildItem $here -Filter *_f64.comp | ForEach-Object {
    Compile $_.FullName (Join-Path $here ($_.BaseName + '.spv'))
}

$template = Get-Content (Join-Path $here 'stockham.comp') -Raw
$tiles = @(
    @{ Local = 128; Max = 512; Name = 'stockham512.spv' },
    @{ Local = 256; Max = 1024; Name = 'stockham1024.spv' },
    @{ Local = 512; Max = 2048; Name = 'stockham2048.spv' },
    @{ Local = 1024; Max = 4096; Name = 'stockham4096.spv' }
)
foreach ($tile in $tiles) {
    $text = $template
    $text = $text -replace '#define LOCAL 128', ('#define LOCAL ' + $tile.Local)
    $text = $text -replace '#define MAXN 512', ('#define MAXN ' + $tile.Max)
    $temp = Join-Path $here ('_stockham_' + $tile.Max + '.comp')
    Set-Content -Path $temp -Value $text -Encoding ascii
    try { Compile $temp (Join-Path $here $tile.Name) }
    finally { Remove-Item $temp -ErrorAction SilentlyContinue }
}

$wideTiles = @(
    @{ Local = 64; Max = 256; Name = 'stockham256_f64.spv' },
    @{ Local = 128; Max = 512; Name = 'stockham512_f64.spv' },
    @{ Local = 256; Max = 1024; Name = 'stockham1024_f64.spv' },
    @{ Local = 512; Max = 2048; Name = 'stockham2048_f64.spv' }
)
foreach ($tile in $wideTiles) {
    $text = To-Double $template
    $text = $text -replace '#define LOCAL 128', ('#define LOCAL ' + $tile.Local)
    $text = $text -replace '#define MAXN 512', ('#define MAXN ' + $tile.Max)
    $temp = Join-Path $here ('_stockham_' + $tile.Max + '_f64.comp')
    Set-Content -Path $temp -Value $text -Encoding ascii
    try { Compile $temp (Join-Path $here $tile.Name) }
    finally { Remove-Item $temp -ErrorAction SilentlyContinue }
}
