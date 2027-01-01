param(
    [string] $Destination = 'artifacts/win-x64/licenses'
)

$ErrorActionPreference = 'Stop'
$assets = Get-Content 'src/TokenDetection.App/obj/project.assets.json' -Raw | ConvertFrom-Json -AsHashtable
New-Item $Destination -ItemType Directory -Force | Out-Null
$inventory = foreach ($package in $assets.libraries.GetEnumerator()) {
    if ($package.Value.type -ne 'package') { continue }
    $packageFolder = $assets.packageFolders.Keys | ForEach-Object {
        Join-Path $_ $package.Value.path
    } | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (!$packageFolder) { throw "Cannot find package $($package.Key)" }
    $manifest = Get-ChildItem $packageFolder -Filter '*.nuspec' | Select-Object -First 1
    [xml] $spec = Get-Content $manifest.FullName -Raw
    $license = $spec.package.metadata.license.InnerText
    if (!$license) { $license = $spec.package.metadata.licenseUrl }
    $noticeFiles = Get-ChildItem $packageFolder -Recurse -File | Where-Object {
        $_.Name -match '^(LICENSE|LICENCE|THIRD.?PARTY.?NOTICES?|COPYING|NOTICE)([._-].*)?$'
    }
    foreach ($notice in $noticeFiles) {
        $relative = [IO.Path]::GetRelativePath($packageFolder, $notice.FullName)
        $target = Join-Path $Destination (Join-Path $package.Key $relative)
        New-Item (Split-Path $target) -ItemType Directory -Force | Out-Null
        Copy-Item $notice.FullName $target
    }
    "$($package.Key) | $license | $(@($noticeFiles).Count) included notices"
}
$inventory | Set-Content (Join-Path $Destination 'NuGet-inventory.txt')
