param([string]$Site="$PSScriptRoot\..\site")
$ErrorActionPreference='Stop'
$Site=(Resolve-Path $Site).Path
Push-Location $PSScriptRoot
try{
 .\build.ps1
 if($LASTEXITCODE -ne 0){throw 'Build failed'}
 $exe=(Resolve-Path ./Lunch.exe).Path
 $ver=[Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion
 $hash=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
 $param=[System.Security.Cryptography.CspParameters]::new(24)
 $param.KeyContainerName='GasanLunch-Release-2026'
 $param.Flags=[System.Security.Cryptography.CspProviderFlags]::UseExistingKey
 $key=[Security.Cryptography.RSACryptoServiceProvider]::new($param)
 try {
  if($key.ToXmlString($false) -ne (Get-Content ./release-public.xml -Raw).Trim()){throw 'Key mismatch'}
  $sig=[Convert]::ToBase64String($key.SignData([Text.Encoding]::ASCII.GetBytes("GasanLunch|$ver|$hash"),"SHA256"))
 }finally{$key.Dispose()}
 Compress-Archive -LiteralPath $exe -DestinationPath "$site/GasanLunch-Windows.zip" -Force
 [ordered]@{version=$ver;sha256=$hash;signature=$sig}|ConvertTo-Json|Set-Content "$site/release.json" -Encoding ascii
 Write-Output "Signed $ver"
}finally{Pop-Location}
