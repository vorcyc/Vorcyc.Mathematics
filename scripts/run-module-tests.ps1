# Builds and runs the module test hosts one at a time.
# They share bin\, so this script does not build them in parallel.
# Package generation is off so a test build does not rewrite the nupkgs.

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$projects = @(
    'TESTS\core_module_test\core_module_test.csproj',
    'TESTS\SP_module_test\SP_module_test.csproj',
    'TESTS\DSP_module_test\DSP_module_test.csproj',
    'TESTS\ML_module_test\ML_module_test.csproj',
    'TESTS\DL_module_test\DL_module_test.csproj',
    'TESTS\Calculus_module_test\Calculus_module_test.csproj'
)

foreach ($relative in $projects) {
    $project = Join-Path $root $relative
    $name = [System.IO.Path]::GetFileNameWithoutExtension($project)
    Write-Host "==== build $name ===="
    dotnet build $project -p:GeneratePackageOnBuild=false --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $exe = Join-Path $root "bin\Debug\net10.0\$name.exe"
    Write-Host "==== run $name ===="
    & $exe
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host "module tests passed"
