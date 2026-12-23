$net="C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
. "$PSScriptRoot\refs.ps1"
$refs+="/resource:$PSScriptRoot\..\verified.json,MenuReviews"
& "$net\csc.exe" @refs /r:System.Runtime.InteropServices.WindowsRuntime.dll /nowarn:0649 /nologo /target:winexe /optimize+ /r:System.Web.Extensions.dll /r:"$net\WPF\PresentationFramework.dll" /r:"$net\WPF\PresentationCore.dll" /r:"$net\WPF\WindowsBase.dll" /r:System.Xaml.dll /out:Lunch.exe /r:System.IO.Compression.dll /win32icon:Lunch.ico /resource:Lunch.ico,LunchIcon /resource:release-public.xml,ReleaseKey Updates.cs Lunch.cs Kakao.cs CasaLunch.cs DontoMenu.cs
