param(
    [string]$ServiceSourceDir = $(if ($env:TOLKIENAI_SERVICE_DIR) { $env:TOLKIENAI_SERVICE_DIR } elseif (Test-Path "$env:USERPROFILE\OneDrive\Desktop\tolkienai\service") { "$env:USERPROFILE\OneDrive\Desktop\tolkienai\service" } else { Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) "..\tolkienai" }),
    [string]$PythonSourceDir = $(if ($env:TOLKIENAI_PYTHON_Runtime) { $env:TOLKIENAI_PYTHON_Runtime } else { "$env:APPDATA\uv\python\cpython-3.13.18-windows-x86_64-none" }),
    [string]$OutputDir = $(if ($env:TOLKIENAI_INSTALLER_OUT) { $env:TOLKIENAI_INSTALLER_OUT } else { Join-Path $PSScriptRoot "dist" })
)

$ErrorActionPreference = "Stop"

$WindowsDir = Split-Path -Parent $PSScriptRoot
$AppProj = Join-Path $WindowsDir "TolkienAI.Windows\TolkienAI.Windows.csproj"
$HostProj = Join-Path $WindowsDir "TolkienAI.ServiceHost\TolkienAI.ServiceHost.csproj"
$WixDir = Join-Path $WindowsDir "TolkienAI.Installer"
$WixProj = Join-Path $WixDir "TolkienAI.Installer.wixproj"
$StageDir = Join-Path $WixDir "stage"
$HarvestWxs = Join-Path $WixDir "HarvestedPayload.wxs"

[xml]$csprojXml = Get-Content -LiteralPath $AppProj
$Version = ($csprojXml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1).Trim()
if (-not $Version) { throw "Could not determine <Version> from $AppProj" }

Write-Host "=== Building TolkienAI $Version Single-Machine Windows Installer ==="

if (-not (Test-Path -LiteralPath (Join-Path $ServiceSourceDir "tolkienai\__init__.py"))) {
    throw "Service source not found at $ServiceSourceDir"
}
if (-not (Test-Path -LiteralPath (Join-Path $PythonSourceDir "python.exe"))) {
    throw "Standalone Python source not found at $PythonSourceDir"
}

if (Test-Path -LiteralPath $StageDir) {
    Remove-Item -LiteralPath $StageDir -Recurse -Force
}
New-Item -ItemType Directory -Path $StageDir -Force | Out-Null

# 1. Publish self-contained TolkienAI Desktop App (includes .NET 8 + WPF + all video/image assets)
Write-Host "[1/5] Publishing self-contained TolkienAI desktop app..."
$StageApp = Join-Path $StageDir "app"
dotnet publish $AppProj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $StageApp --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Desktop publish failed" }
Get-ChildItem -LiteralPath $StageApp -Filter "*.pdb" -Recurse | Remove-Item -Force

# 2. Publish standalone windowless TolkienAI.ServiceHost supervisor
Write-Host "[2/5] Publishing TolkienAI.ServiceHost supervisor..."
$StageHost = Join-Path $StageDir "service-host"
dotnet publish $HostProj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o $StageHost --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "ServiceHost publish failed" }
Get-ChildItem -LiteralPath $StageHost -Filter "*.pdb" -Recurse | Remove-Item -Force

# 3. Stage clean post-scrub TolkienAI Windows service files
Write-Host "[3/5] Staging TolkienAI service payload..."
$StageService = Join-Path $StageDir "service"
New-Item -ItemType Directory -Path $StageService -Force | Out-Null
$ServiceItems = @("tolkienai", "policy", "docs", "templates", "skills", "bin", "config.default.json", "LICENSE", "README.md", "SPEC.md", "requirements.txt")
foreach ($item in $ServiceItems) {
    $src = Join-Path $ServiceSourceDir $item
    if (Test-Path -LiteralPath $src) {
        Copy-Item -LiteralPath $src -Destination (Join-Path $StageService $item) -Recurse -Force
    }
}
Get-ChildItem -LiteralPath $StageService -Recurse -Force | Where-Object { $_.Name -eq "__pycache__" -or $_.Extension -in @(".pyc", ".pyo") } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

# 4. Stage standalone Python runtime + cryptography (zero external downloads needed on target PC)
Write-Host "[4/5] Staging standalone Python runtime + cryptography..."
$StagePython = Join-Path $StageDir "python"
Copy-Item -LiteralPath $PythonSourceDir -Destination $StagePython -Recurse -Force

$PruneDirs = @(
    "include", "libs", "tcl", "Scripts",
    "Lib\test", "Lib\tkinter", "Lib\idlelib", "Lib\turtledemo", "Lib\ensurepip", "Lib\venv"
)
foreach ($rel in $PruneDirs) {
    $target = Join-Path $StagePython $rel
    if (Test-Path -LiteralPath $target) {
        Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction SilentlyContinue
    }
}
Get-ChildItem -LiteralPath $StagePython -Filter "*.pdb" -Recurse -Force | Remove-Item -Force -ErrorAction SilentlyContinue

$ExternallyManaged = Join-Path $StagePython "Lib\EXTERNALLY-MANAGED"
if (Test-Path -LiteralPath $ExternallyManaged) { Remove-Item -LiteralPath $ExternallyManaged -Force }

$BundledPy = Join-Path $StagePython "python.exe"
$UvPython = if (Test-Path "C:\Program Files\Python315\python.exe") { "C:\Program Files\Python315\python.exe" } else { "python" }
& $UvPython -m uv pip install --target (Join-Path $StagePython "Lib\site-packages") --python $BundledPy --quiet cryptography
if ($LASTEXITCODE -ne 0) { throw "Failed installing cryptography into staged Python runtime" }

Get-ChildItem -LiteralPath $StagePython -Recurse -Force | Where-Object { $_.Name -eq "__pycache__" -or $_.Extension -in @(".pyc", ".pyo") } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

# Verify staged Python + cryptography + tolkienai import cleanly
$env:PYTHONPATH = $StageService
$verifyOut = & $BundledPy -c "import cryptography, tolkienai; print('OK', tolkienai.__version__, cryptography.__version__)"
Remove-Item Env:\PYTHONPATH -ErrorAction SilentlyContinue
if ($LASTEXITCODE -ne 0 -or -not ($verifyOut -match "^OK ")) {
    throw "Bundled Python/service verification failed: $verifyOut"
}
Write-Host "      Verified bundled service runtime: $verifyOut"

# 5. Generate WiX HarvestedPayload.wxs (per-user HKCU KeyPath + RemoveFolder clean uninstall) and build single-file MSI
Write-Host "[5/5] Generating WiX manifest and compiling single-file MSI..."
$sb = [System.Text.StringBuilder]::new()
[void]$sb.AppendLine('<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs">')
[void]$sb.AppendLine('  <Fragment>')

$dirMap = @{}
$dirCounter = 0
$cmpCounter = 0

function Escape-Xml([string]$s) {
    return [System.Security.SecurityElement]::Escape($s)
}

$sha = [System.Security.Cryptography.SHA256]::Create()
function New-DeterministicGuid([string]$seed) {
    $bytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes("TolkienAI.Installer:" + $seed.ToLowerInvariant()))
    $g = [byte[]]::new(16)
    [Array]::Copy($bytes, 0, $g, 0, 16)
    return ([Guid]::new($g)).ToString("D").ToUpperInvariant()
}

function Emit-DirTree([string]$fullPath, [string]$indent) {
    $subDirs = Get-ChildItem -LiteralPath $fullPath -Directory | Sort-Object Name
    foreach ($d in $subDirs) {
        $script:dirCounter++
        $dirId = "D_$($script:dirCounter)"
        $script:dirMap[$d.FullName] = $dirId
        [void]$sb.AppendLine("$indent<Directory Id=`"$dirId`" Name=`"$(Escape-Xml $d.Name)`">")
        Emit-DirTree $d.FullName "$indent  "
        [void]$sb.AppendLine("$indent</Directory>")
    }
}

$dirMap[$StageDir] = "INSTALLFOLDER"
[void]$sb.AppendLine('    <DirectoryRef Id="INSTALLFOLDER">')
Emit-DirTree $StageDir '      '
[void]$sb.AppendLine('    </DirectoryRef>')

[void]$sb.AppendLine('    <ComponentGroup Id="HarvestedPayloadGroup">')

# RemoveFolder component for every created directory under INSTALLFOLDER (including INSTALLFOLDER itself)
$rmCounter = 0
foreach ($kv in $dirMap.GetEnumerator()) {
    $rmCounter++
    $dirId = $kv.Value
    $dirGuid = New-DeterministicGuid ("dir:" + $kv.Key.Substring($StageDir.Length))
    [void]$sb.AppendLine("      <Component Id=`"CleanupDir_$rmCounter`" Directory=`"$dirId`" Guid=`"$dirGuid`">")
    [void]$sb.AppendLine("        <RemoveFolder Id=`"RmDir_$rmCounter`" On=`"uninstall`" />")
    [void]$sb.AppendLine("        <RegistryValue Root=`"HKCU`" Key=`"Software\TolkienAI\Installer\Dirs`" Name=`"Dir_$rmCounter`" Type=`"integer`" Value=`"1`" KeyPath=`"yes`" />")
    [void]$sb.AppendLine("      </Component>")
}

$allFiles = Get-ChildItem -LiteralPath $StageDir -Recurse -File | Sort-Object FullName
foreach ($f in $allFiles) {
    $cmpCounter++
    $parentId = $dirMap[$f.DirectoryName]
    $fileId = "F_$cmpCounter"
    $cmpId = "C_$cmpCounter"
    $relPath = $f.FullName.Substring($StageDir.Length)
    $cmpGuid = New-DeterministicGuid ("file:" + $relPath)
    $escapedSrc = Escape-Xml $f.FullName
    [void]$sb.AppendLine("      <Component Id=`"$cmpId`" Directory=`"$parentId`" Guid=`"$cmpGuid`">")
    [void]$sb.AppendLine("        <RegistryValue Root=`"HKCU`" Key=`"Software\TolkienAI\Installer\Files`" Name=`"$fileId`" Type=`"integer`" Value=`"1`" KeyPath=`"yes`" />")
    [void]$sb.AppendLine("        <File Id=`"$fileId`" Source=`"$escapedSrc`" />")
    [void]$sb.AppendLine("      </Component>")
}

[void]$sb.AppendLine('    </ComponentGroup>')
[void]$sb.AppendLine('  </Fragment>')
[void]$sb.AppendLine('</Wix>')

[System.IO.File]::WriteAllText($HarvestWxs, $sb.ToString(), [System.Text.UTF8Encoding]::new($false))
Write-Host "      Harvested $cmpCounter files across $($dirMap.Count) directories."

dotnet build $WixProj -c Release -p:InstallerVersion=$Version --nologo
if ($LASTEXITCODE -ne 0) { throw "WiX MSI build failed" }

$BuiltMsi = Get-ChildItem -Path (Join-Path $WixDir "bin") -Filter "TolkienAI-$Version-win-x64.msi" -Recurse -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $BuiltMsi) { throw "Built MSI not found under $WixDir\bin" }

New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$DestMsi = Join-Path $OutputDir $BuiltMsi.Name
Copy-Item -LiteralPath $BuiltMsi.FullName -Destination $DestMsi -Force

$sizeMb = [math]::Round((Get-Item -LiteralPath $DestMsi).Length / 1MB, 1)
Write-Host "=== SUCCESS: $DestMsi ($sizeMb MB) ==="
