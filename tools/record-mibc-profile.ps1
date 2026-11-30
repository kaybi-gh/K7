<#
.SYNOPSIS
    Records src/Clients/MAUI/tour.mibc by letting AotProfileTour walk the app.

.DESCRIPTION
    Runs maui profile manual in Release. The CLI installs a profiling build
    (ReadyToRun off, armeabi-v7a only) and launches it without a sampler.
    The script attaches dotnet-trace once home has rendered, because a sampler
    attached during OnCreate makes Android kill the activity. It stops the
    trace when logcat shows AotProfileTour-done.

    Solo mode must already be on, with a test user signed in. The tour plays a
    movie, an episode and an album. Leave the remote alone until the script ends.
    Those playbacks leave a resume position and a history entry.

    maui profile manual cannot take -p: properties. When the four AndroidSigning*
    parameters are set, the script writes src/Clients/MAUI/AndroidSigning.props
    for the run and deletes it afterwards. The csproj imports that file, so the
    profiling APK uses the same signature as the installed release build.
    Without the four parameters, Install uses the debug keystore. Android then
    refuses the update over a release-signed com.k7.maui.

    Compatible with Windows PowerShell 5.1.

.EXAMPLE
    .\tools\record-mibc-profile.ps1 -Device 10.32.1.12:5555
    .\tools\record-mibc-profile.ps1 -Device 10.32.1.12:5555 -AndroidSigningKeyStore C:\keys\k7.keystore -AndroidSigningStorePass $store -AndroidSigningKeyAlias k7 -AndroidSigningKeyPass $key
#>
param(
    [string]$Device = '10.32.1.12:5555',
    [string]$Output = '',
    [string]$AndroidSigningKeyStore = '',
    [string]$AndroidSigningStorePass = '',
    [string]$AndroidSigningKeyAlias = '',
    [string]$AndroidSigningKeyPass = ''
)

$ErrorActionPreference = 'Stop'

function Resolve-K7Adb {
    $cmd = Get-Command adb -ErrorAction SilentlyContinue
    if ($cmd) {
        return $cmd.Source
    }

    $candidates = @(
        "${env:ProgramFiles(x86)}\Android\android-sdk\platform-tools\adb.exe",
        "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate) {
            return $candidate
        }
    }

    throw "adb was not found on PATH or in the Android SDK."
}

function Resolve-K7Maui {
    $cmd = Get-Command maui -ErrorAction SilentlyContinue
    if (-not $cmd) {
        throw "maui is not on PATH. Install it with: dotnet tool install --global Microsoft.Maui.Cli --prerelease"
    }

    $source = $cmd.Source
    if ($source -match '\.(cmd|ps1)$') {
        $exe = Join-Path (Split-Path -Parent $source) 'maui.exe'
        if (Test-Path -LiteralPath $exe) {
            return $exe
        }
    }

    return $source
}

# adb over WiFi can sit forever. Ctrl+C does not interrupt that native call, so kill it.
function Invoke-K7Adb {
    param([string[]]$AdbArgs)

    $quoted = foreach ($arg in $AdbArgs) {
        if ($arg -match '[\s"]') { '"' + ($arg -replace '"', '\"') + '"' } else { $arg }
    }

    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $script:K7Adb
    $psi.Arguments = ($quoted -join ' ')
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true

    $adbProc = New-Object System.Diagnostics.Process
    $adbProc.StartInfo = $psi
    [void]$adbProc.Start()
    $stdout = $adbProc.StandardOutput.ReadToEndAsync()
    $stderr = $adbProc.StandardError.ReadToEndAsync()
    if (-not $adbProc.WaitForExit(8000)) {
        try { $adbProc.Kill() } catch { }
        $adbProc.WaitForExit(2000) | Out-Null
        $adbProc.Dispose()
        return ''
    }

    $text = $stdout.Result
    if ([string]::IsNullOrEmpty($text)) { $text = $stderr.Result }
    $adbProc.Dispose()
    return $text
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'src\Clients\MAUI\K7.Clients.MAUI.csproj'
$propsPath = Join-Path $repoRoot 'src\Clients\MAUI\AndroidSigning.props'
if ([string]::IsNullOrEmpty($Output)) {
    $Output = Join-Path $repoRoot 'src\Clients\MAUI\tour.mibc'
}

$maui = Resolve-K7Maui

$signing = @($AndroidSigningKeyStore, $AndroidSigningStorePass, $AndroidSigningKeyAlias, $AndroidSigningKeyPass)
$signingSet = @($signing | Where-Object { -not [string]::IsNullOrEmpty($_) }).Count
if ($signingSet -gt 0 -and $signingSet -lt 4) {
    throw "Pass AndroidSigningKeyStore, AndroidSigningStorePass, AndroidSigningKeyAlias and AndroidSigningKeyPass together."
}

$wroteProps = $false
$hadExistingProps = $false
$existingProps = $null
try {
    if ($signingSet -eq 4) {
        if (-not (Test-Path -LiteralPath $AndroidSigningKeyStore)) {
            throw "Keystore not found: $AndroidSigningKeyStore"
        }

        $keystoreFull = (Resolve-Path -LiteralPath $AndroidSigningKeyStore).Path
        $escape = { param($value) [System.Security.SecurityElement]::Escape($value) }
        $xml = '<Project><PropertyGroup>' +
            '<AndroidKeyStore>true</AndroidKeyStore>' +
            '<AndroidSigningKeyStore>' + (& $escape $keystoreFull) + '</AndroidSigningKeyStore>' +
            '<AndroidSigningStorePass>' + (& $escape $AndroidSigningStorePass) + '</AndroidSigningStorePass>' +
            '<AndroidSigningKeyAlias>' + (& $escape $AndroidSigningKeyAlias) + '</AndroidSigningKeyAlias>' +
            '<AndroidSigningKeyPass>' + (& $escape $AndroidSigningKeyPass) + '</AndroidSigningKeyPass>' +
            '</PropertyGroup></Project>'
        if (Test-Path -LiteralPath $propsPath) {
            $hadExistingProps = $true
            $existingProps = [System.IO.File]::ReadAllText($propsPath)
        }

        $utf8 = New-Object System.Text.UTF8Encoding $false
        [System.IO.File]::WriteAllText($propsPath, $xml, $utf8)
        $wroteProps = $true
    } else {
        $debugKeystore = Join-Path $env:USERPROFILE '.android\debug.keystore'
        if (-not (Test-Path -LiteralPath $debugKeystore)) {
            throw "Debug keystore not found: $debugKeystore"
        }

        Write-Warning "No keystore parameters. The profiling APK is signed with the debug keystore and cannot update a release-signed install."
        $keystoreFull = (Resolve-Path -LiteralPath $debugKeystore).Path
        $escape = { param($value) [System.Security.SecurityElement]::Escape($value) }
        $xml = '<Project><PropertyGroup>' +
            '<AndroidKeyStore>true</AndroidKeyStore>' +
            '<AndroidSigningKeyStore>' + (& $escape $keystoreFull) + '</AndroidSigningKeyStore>' +
            '<AndroidSigningStorePass>android</AndroidSigningStorePass>' +
            '<AndroidSigningKeyAlias>androiddebugkey</AndroidSigningKeyAlias>' +
            '<AndroidSigningKeyPass>android</AndroidSigningKeyPass>' +
            '</PropertyGroup></Project>'
        if (Test-Path -LiteralPath $propsPath) {
            $hadExistingProps = $true
            $existingProps = [System.IO.File]::ReadAllText($propsPath)
        }

        $utf8 = New-Object System.Text.UTF8Encoding $false
        [System.IO.File]::WriteAllText($propsPath, $xml, $utf8)
        $wroteProps = $true
    }

    $script:K7Adb = Resolve-K7Adb
    $state = (Invoke-K7Adb -AdbArgs @('-s', $Device, 'get-state')).Trim()
    if ($state -ne 'device') {
        throw "adb device $Device is not online ($state)."
    }

    Invoke-K7Adb -AdbArgs @('-s', $Device, 'shell', 'am', 'force-stop', 'com.k7.maui') | Out-Null
    Invoke-K7Adb -AdbArgs @('-s', $Device, 'logcat', '-c') | Out-Null
    foreach ($port in 9100..9112) {
        Invoke-K7Adb -AdbArgs @('-s', $Device, 'reverse', '--remove', "tcp:$port") | Out-Null
    }

    Write-Host "Recording $Output on $Device. The trace attaches after home is up. Leave the remote alone."
    $argLine = "profile manual --project `"$project`" -f net11.0-android -c Release -d $Device --format mibc --diagnostic-port 9100 -o `"$Output`""
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $maui
    $psi.Arguments = $argLine
    # Leave stdout on the console. The CLI rewrites its status with a carriage return.
    # Capturing that stream turns every tick into a new line.
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.CreateNoWindow = $false

    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    if (-not $proc.Start()) {
        throw "Could not start maui."
    }

    $proc.StandardInput.AutoFlush = $true

    $exitCode = 1
    $askedAttach = $false
    $askedStop = $false
    $renderDeadline = (Get-Date).AddMinutes(15)
    $doneDeadline = $null
    $stopDeadline = $null
    try {
        while (-not $proc.HasExited) {
            Start-Sleep -Seconds 2
            $startupLog = Invoke-K7Adb -AdbArgs @('-s', $Device, 'logcat', '-d', '-t', '800', '-s', 'K7-Startup:I')
            $runtimeLog = Invoke-K7Adb -AdbArgs @('-s', $Device, 'logcat', '-d', '-t', '40', '-s', 'AndroidRuntime:E')
            if ($runtimeLog -match 'com\.k7\.maui' -and ($runtimeLog -match 'SuperNotCalledException' -or $runtimeLog -match 'FATAL EXCEPTION')) {
                throw "The profiling app crashed during launch."
            }

            $nativeLog = Invoke-K7Adb -AdbArgs @('-s', $Device, 'logcat', '-d', '-t', '40', '-s', 'libc:F')
            if ($nativeLog -match 'com\.k7\.maui' -and $nativeLog -match 'Fatal signal') {
                throw "The profiling app crashed during launch."
            }

            if (-not $askedAttach -and $startupLog -match 'MainLayout-firstRender') {
                $proc.StandardInput.WriteLine('')
                $askedAttach = $true
                $doneDeadline = (Get-Date).AddMinutes(40)
                Write-Host "Home is up. Attaching the trace."
            }

            if ($startupLog -match 'AotProfileTour-no-trace') {
                throw "The tour never saw a trace session."
            }

            if ($askedAttach -and -not $askedStop -and $startupLog -match 'AotProfileTour-done') {
                $proc.StandardInput.WriteLine('')
                $askedStop = $true
                $stopDeadline = (Get-Date).AddMinutes(5)
                Write-Host "Tour finished. Stopping the trace."
            }

            if (-not $askedAttach -and (Get-Date) -gt $renderDeadline) {
                throw "Home did not render before the attach timeout."
            }

            if ($askedAttach -and -not $askedStop -and $null -ne $doneDeadline -and (Get-Date) -gt $doneDeadline) {
                throw "The tour did not finish before the stop timeout."
            }

            if ($askedStop -and $null -ne $stopDeadline -and (Get-Date) -gt $stopDeadline) {
                throw "dotnet-trace did not finalize."
            }
        }
    }
    finally {
        if (-not $proc.HasExited) {
            try { $proc.Kill() } catch { }
            $proc.WaitForExit(5000) | Out-Null
        }

        $exitCode = $proc.ExitCode
        $proc.Dispose()
    }

    if ($exitCode -ne 0) {
        throw "maui profile manual failed (exit code $exitCode)."
    }

    if (-not (Test-Path -LiteralPath $Output) -or (Get-Item -LiteralPath $Output).Length -le 0) {
        throw "maui profile manual exited without writing $Output."
    }

    Write-Host "Profile saved. Rebuild the signed Release APK. tour.mibc turns full ReadyToRun off and is picked up by the partial profile."
}
finally {
    if ($wroteProps) {
        if ($hadExistingProps) {
            $utf8 = New-Object System.Text.UTF8Encoding $false
            [System.IO.File]::WriteAllText($propsPath, $existingProps, $utf8)
        } elseif (Test-Path -LiteralPath $propsPath) {
            Remove-Item -LiteralPath $propsPath -Force
        }
    }
}
