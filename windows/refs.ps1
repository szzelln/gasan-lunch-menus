$net="C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("/r:System.Runtime.dll","/r:System.Runtime.WindowsRuntime.dll")
foreach($part in 'Media','Graphics','Globalization','Storage','Foundation'){ $refs+="/r:C:\Windows\System32\WinMetadata\Windows.$part.winmd" }
