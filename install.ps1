param([string]$Action)

& {
    param([string]$Action)

    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $app = '2486740'
    $package = 'https://github.com/ripoutis/more-sledders/releases/latest/download/MoreSledders.zip'
    if ($env:MORESLEDDERS_PACKAGE) { $package = $env:MORESLEDDERS_PACKAGE }

    function Stop-Here([string]$text) { throw (New-Object System.OperationCanceledException $text) }

    function Find-Game {
        if ($env:SLEDDERS_DIR) {
            if (Test-Path -LiteralPath (Join-Path $env:SLEDDERS_DIR 'Sledders.exe')) { return (Resolve-Path -LiteralPath $env:SLEDDERS_DIR).ProviderPath }
            Stop-Here "Sledders.exe is not in $env:SLEDDERS_DIR."
        }
        $places = @(
            (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
            (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -ErrorAction SilentlyContinue).InstallPath
        )
        foreach ($steam in $places) {
            if (-not $steam) { continue }
            $list = Join-Path $steam 'steamapps\libraryfolders.vdf'
            $libraries = @($steam)
            if (Test-Path -LiteralPath $list) {
                $libraries += [regex]::Matches([IO.File]::ReadAllText($list), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' }
            }
            foreach ($library in $libraries) {
                $manifest = Join-Path $library "steamapps\appmanifest_$app.acf"
                if (-not (Test-Path -LiteralPath $manifest)) { continue }
                $folder = [regex]::Match([IO.File]::ReadAllText($manifest), '"installdir"\s+"([^"]+)"').Groups[1].Value
                $game = Join-Path $library "steamapps\common\$folder"
                if (Test-Path -LiteralPath (Join-Path $game 'Sledders.exe')) { return (Resolve-Path -LiteralPath $game).ProviderPath }
            }
        }
        Stop-Here 'Sledders was not found in your Steam libraries. Install it from Steam first, then run this again.'
    }

    function Test-Contains([string]$file, [string]$text) {
        (Test-Path -LiteralPath $file) -and [IO.File]::ReadAllText($file, [Text.Encoding]::GetEncoding(28591)).Contains($text)
    }

    function Get-Target {
        if (-not (Test-Path -LiteralPath $cfg)) { return '' }
        [regex]::Match([IO.File]::ReadAllText($cfg), '(?m)^target_assembly *= *(.*?)\s*$').Groups[1].Value
    }

    function Get-Loader {
        if ((Test-Contains (Join-Path $game 'version.dll') 'MelonLoader') -or (Test-Contains $dll 'MelonLoader')) { return 'MelonLoader' }
        if (-not (Test-Path -LiteralPath $dll)) { return 'none' }
        if (-not (Test-Contains $dll 'Doorstop.Entrypoint')) { return 'unknown' }
        $target = Get-Target
        if ($target -like 'MoreSledders\*') { return 'ours' }
        if ($target -like 'Sleep\*' -or $target -like 'MegaCheats\*') { return 'older' }
        if ($target -and (Test-Path -LiteralPath (Join-Path $game $target))) { return 'other' }
        'none'
    }

    function Get-Installed {
        if (-not (Test-Path -LiteralPath (Join-Path $mod 'MoreSledders.dll'))) { return '' }
        $file = Join-Path $mod 'version.txt'
        if (Test-Path -LiteralPath $file) { return [IO.File]::ReadAllText($file).Trim() }
        '(old build)'
    }

    function Test-Closed {
        if (Get-Process -Name 'Sledders' -ErrorAction SilentlyContinue) { Stop-Here 'Sledders is running. Close it and run this again.' }
    }

    function Install-Mod {
        $found = Get-Loader
        if ($found -eq 'other') { Stop-Here "Another mod loader is installed: doorstop_config.ini in the game folder starts $(Get-Target). Nothing was changed. Remove that loader first if you want More Sledders instead." }
        if ($found -eq 'unknown') { Stop-Here "There is already a winhttp.dll in $game that belongs to something else. Nothing was changed." }
        Test-Closed
        $before = Get-Installed
        $work = Join-Path ([IO.Path]::GetTempPath()) ('MoreSledders-' + [Guid]::NewGuid().ToString('N'))
        $staged = New-Object System.Collections.Generic.List[string]
        try {
            New-Item -ItemType Directory -Path $work | Out-Null
            $zip = Join-Path $work 'package.zip'
            Write-Host 'Downloading More Sledders'
            try { Invoke-WebRequest -Uri $package -OutFile $zip -UseBasicParsing }
            catch { Stop-Here "The download did not work. Check your internet connection and run this again.`n$($_.Exception.Message)" }
            try { Expand-Archive -LiteralPath $zip -DestinationPath $work | Out-Null }
            catch { Stop-Here 'The download arrived damaged. Run this again.' }
            $version = [IO.File]::ReadAllText((Join-Path $work 'MoreSledders\version.txt')).Trim()

            $copies = New-Object System.Collections.Generic.List[object]
            $from = (Resolve-Path -LiteralPath (Join-Path $work 'MoreSledders')).ProviderPath
            foreach ($file in Get-ChildItem -LiteralPath $from -Recurse -File) {
                $copies.Add(@($file.FullName, (Join-Path $mod $file.FullName.Substring($from.Length + 1))))
            }
            if ($found -eq 'MelonLoader') { $copies.Add(@((Join-Path $work 'MelonLoader\MoreSledders.Melon.dll'), $starter)) }
            else {
                $copies.Add(@((Join-Path $work 'Doorstop\winhttp.dll'), $dll))
                $copies.Add(@((Join-Path $work 'Doorstop\doorstop_config.ini'), $cfg))
            }
            try {
                foreach ($copy in $copies) {
                    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $copy[1]) | Out-Null
                    $staged.Add($copy[1] + '.new')
                    Copy-Item -LiteralPath $copy[0] -Destination ($copy[1] + '.new') -Force
                }
                New-Item -ItemType Directory -Force -Path (Join-Path $mod 'Mods') | Out-Null
                foreach ($copy in $copies) { Move-Item -LiteralPath ($copy[1] + '.new') -Destination $copy[1] -Force }
            }
            catch [UnauthorizedAccessException] {
                Stop-Here "Windows does not let this window write to $game. Right-click the Start button, open Terminal (Admin) or PowerShell (Admin), and run the command there."
            }
        }
        finally {
            foreach ($file in $staged) { if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force } }
            if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
        }

        Start-Sleep -Milliseconds 800
        foreach ($copy in $copies) {
            if (-not (Test-Path -LiteralPath $copy[1])) { Stop-Here "$(Split-Path -Leaf $copy[1]) disappeared right after it was copied. Your antivirus most likely took it. Allow it there and run this again." }
        }
        if ($before -eq $version) { Write-Host "You already had $version, so it was installed again. Your settings are untouched." }
        elseif ($before) { Write-Host "More Sledders is now $version, it was $before. Your settings are untouched." }
        else { Write-Host "Installed More Sledders $version in $game." }
        if ($found -eq 'MelonLoader') { Write-Host 'It runs through the MelonLoader you already have.' }
        Write-Host 'Start Sledders and press Insert.'
    }

    function Remove-Mod {
        if (-not (Get-Installed) -and -not (Test-Path -LiteralPath $starter)) { Stop-Here "More Sledders is not installed in $game." }
        Test-Closed
        $old = @($starter)
        if ((Get-Loader) -eq 'ours') { $old += $dll, $cfg }
        foreach ($name in 'core', 'licences', 'ExampleMod', 'Logs', 'MoreSledders.dll', 'MoreSledders.pdb', 'version.txt', 'CHANGELOG.md') { $old += Join-Path $mod $name }
        foreach ($path in $old) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force } }
        foreach ($path in (Join-Path $mod 'Mods'), $mod) {
            if ((Test-Path -LiteralPath $path) -and -not (Get-ChildItem -LiteralPath $path -Force)) { Remove-Item -LiteralPath $path }
        }
        Write-Host 'More Sledders is gone.'
        if (Test-Path -LiteralPath $mod) { Write-Host "Your settings, photos and other mods are still in $mod. Delete that folder if you don't want them." }
    }

    $failed = $false
    try {
        $game = Find-Game
        $mod = Join-Path $game 'MoreSledders'
        $cfg = Join-Path $game 'doorstop_config.ini'
        $dll = Join-Path $game 'winhttp.dll'
        $starter = Join-Path $game 'Mods\MoreSledders.Melon.dll'
        $have = Get-Installed
        if (-not $Action -and $have) {
            $answer = Read-Host "More Sledders $have is installed. Press Enter to get the newest version, or type r to remove it"
            if ($answer -like 'r*') { $Action = 'remove' }
        }
        if ($Action -eq 'remove') { Remove-Mod }
        elseif (-not $Action -or $Action -eq 'update') { Install-Mod }
        else { Stop-Here 'Use it with nothing after it, or with update or remove.' }
    }
    catch [OperationCanceledException] {
        $failed = $true
        Write-Host $_.Exception.Message -ForegroundColor Yellow
    }
    catch {
        $failed = $true
        Write-Host "It stopped: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host $_.ScriptStackTrace
    }
    if ($failed -and $PSCommandPath) { exit 1 }
} $Action
