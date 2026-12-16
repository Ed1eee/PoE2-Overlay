# Builds the standalone PoE2Overlay.exe with the C# compiler that ships with Windows, then checks the URL rules.
# The exe lands in dist, or wherever -Out says.
param($Out = "$PSScriptRoot\dist\PoE2Overlay.exe")
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null

& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize /codepage:65001 /target:winexe /platform:x64 `
    /win32manifest:app.manifest /win32icon:app.ico /res:app.ico,app.ico /res:trade.png,trade.png /res:poe2db.png,poe2db.png /res:ublock.zip,ublock.zip `
    /res:lib\Microsoft.Web.WebView2.Core.dll,Microsoft.Web.WebView2.Core.dll `
    /res:lib\Microsoft.Web.WebView2.WinForms.dll,Microsoft.Web.WebView2.WinForms.dll `
    /res:lib\WebView2Loader.dll,WebView2Loader.dll "/out:$Out" `
    /r:lib\Microsoft.Web.WebView2.Core.dll /r:lib\Microsoft.Web.WebView2.WinForms.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll Overlay.cs PopOut.cs
if ($LASTEXITCODE) { throw 'Build failed' }

$guides = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Out)).GetType('Guides')
function Test-Rule($method, [object[]]$url, $expected) {
    if ($guides.GetMethod($method).Invoke($null, $url) -ne $expected) { throw "$method('$url') should be $expected" }
}
Test-Rule IsGuide 'https://maxroll.gg/poe2' $true
Test-Rule IsGuide 'https://mobalytics.gg/poe-2/builds?x=1#y' $true
Test-Rule IsGuide 'https://www.maxroll.gg/' $true
Test-Rule IsGuide 'http://maxroll.gg/poe2' $false
Test-Rule IsGuide 'https://evilmaxroll.gg/' $false
Test-Rule IsGuide 'https://maxroll.gg.evil.com/' $false
Test-Rule IsGuide 'https://maxroll.gg@evil.com/' $false
Test-Rule IsGuide 'javascript:alert(1)' $false
Test-Rule IsGuide '' $false
Test-Rule IsGuide 'https://www.pathofexile.com/trade2/search/poe2/Standard' $true
Test-Rule IsGuide 'https://pathofexile.com.evil.com/' $false
Test-Rule IsGuide 'https://steamcommunity.com/oauth/login' $false
Test-Rule IsSteamLogin 'https://steamcommunity.com/oauth/login?openid.ns=x' $true
Test-Rule IsSteamLogin 'https://steamcommunity.com/id/someone' $false
Test-Rule IsSteamLogin 'https://steamcommunity.com/oauth/../id/someone' $false
Test-Rule IsSteamLogin 'https://steamcommunity.com.evil.com/oauth/login' $false
Test-Rule IsWeb 'https://youtube.com/' $true
Test-Rule IsGuide 'https://poe2db.tw/us/' $true
Test-Rule CanOpen 'https://www.google.com/', 'https://example.com/' $true
Test-Rule CanOpen 'https://www.google.com/', 'http://example.com/' $false
Test-Rule CanOpen 'https://www.google.com/', 'file:///C:/x.html' $false
Test-Rule CanOpen 'https://maxroll.gg/poe2', 'https://example.com/' $false
Test-Rule CanOpen 'https://maxroll.gg/poe2', 'https://poe2db.tw/us/' $true
Test-Rule CanOpen 'about:blank', 'https://www.google.com/' $true
Test-Rule IsLiveSearch 'https://www.pathofexile.com/trade2/search/poe2/Standard/AbC123/live' $true
Test-Rule IsLiveSearch 'https://www.pathofexile.com/trade2/search/poe2/Standard/AbC123' $false
Test-Rule IsLiveSearch 'https://maxroll.gg/trade/live' $false
Test-Rule IsLiveSearch @($null) $false
Test-Rule IsWeb 'file:///C:/Windows/System32/calc.exe' $false
Test-Rule IsWeb 'ms-settings:' $false
Test-Rule CanOpen 'https://www.google.com/', 'notes:' $false
Test-Rule Numbers '1,2,x', 3 $null
Test-Rule Numbers '1,2', 3 $null
if ("$($guides.GetMethod('Numbers').Invoke($null, @('-5,20,300', 3)))" -ne '-5 20 300') { throw 'Numbers is wrong' }
"Built $Out, all checks passed"
