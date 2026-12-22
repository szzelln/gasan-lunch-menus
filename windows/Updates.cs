using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Net;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
[assembly: AssemblyVersion("1.5.12.0")]
[assembly: AssemblyFileVersion("1.5.12.0")]
[assembly: AssemblyProduct("직딩급식표")]
static class Updates {
 const string Site="https://lunch-menus-27257.web.app/";
 static string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GasanLunch","releases");
 static Version current=Assembly.GetExecutingAssembly().GetName().Version;
 public static string Label {get{return "v"+current.ToString(3);}}
 class Release { public string version,sha256,signature; }
 static Release Verify(byte[] raw){
  var r=new JavaScriptSerializer().Deserialize<Release>(Encoding.UTF8.GetString(raw));
  if(new Version(r.version).ToString(4)!=r.version || r.sha256.Length!=64)throw new InvalidDataException();
  using(var key=new RSACryptoServiceProvider(new CspParameters(24)))
  using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("ReleaseKey"))){
   key.PersistKeyInCsp=false;
   key.FromXmlString(reader.ReadToEnd());
   if(!key.VerifyData(Encoding.ASCII.GetBytes("GasanLunch|"+r.version+"|"+r.sha256),"SHA256",Convert.FromBase64String(r.signature)))throw new InvalidDataException();
  }
  return r;
 }
 static byte[] Read(Stream input,int max){
  using(var output=new MemoryStream()){
   var b=new byte[32768];int n;
   while((n=input.Read(b,0,b.Length))>0){if(output.Length+n>max)throw new InvalidDataException();output.Write(b,0,n);}
   return output.ToArray();
  }
 }
 static byte[] Fetch(string name,int max){
  var req=(HttpWebRequest)WebRequest.Create(Site+name+"?v="+DateTime.UtcNow.Ticks);
  req.AllowAutoRedirect=false;req.Timeout=req.ReadWriteTimeout=15000;
  using(var response=(HttpWebResponse)req.GetResponse()){
   if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException();
   using(var stream=response.GetResponseStream())return Read(stream,max);
  }
 }
 static string Validate(string dir,Release r){
  var path=Path.Combine(dir,"Lunch.exe");
  using(var file=File.OpenRead(path))
  using(var sha=SHA256.Create()){
   if(file.Length>16777216 || BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=r.sha256 || FileVersionInfo.GetVersionInfo(path).FileVersion!=r.version)throw new InvalidDataException();
  }
  return path;
 }
 static string Installed(){
  if(!Directory.Exists(root))return null;
  string best=null;Version highest=current;
  foreach(var dir in Directory.GetDirectories(root)){
   try{
    Version v;if(!Version.TryParse(Path.GetFileName(dir),out v)||v<=highest)continue;
    var manifest=Path.Combine(dir,"release.json");
    if(new FileInfo(manifest).Length>8192)continue;
    var r=Verify(File.ReadAllBytes(manifest));
    if(r.version!=Path.GetFileName(dir))continue;
    best=Validate(dir,r);highest=v;
   }catch{}
  }
  return best;
 }
 public static bool LaunchCached(){
  try{
   var path=Installed();
   if(path!=null)return Process.Start(new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)})!=null;
  }catch{}
  return false;
 }
 static void Stage(byte[] raw,byte[] zip){
  var r=Verify(raw);
  if(new Version(r.version)<=current)throw new InvalidDataException();
  var dir=Path.Combine(root,r.version);var tmp=Path.Combine(root,Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tmp);
  try{
   using(var archive=new ZipArchive(new MemoryStream(zip),ZipArchiveMode.Read)){
    if(archive.Entries.Count!=1 || archive.Entries[0].FullName!="Lunch.exe")throw new InvalidDataException();
    using(var s=archive.Entries[0].Open())File.WriteAllBytes(Path.Combine(tmp,"Lunch.exe"),Read(s,16777216));
   }
   Validate(tmp,r);
   File.WriteAllBytes(Path.Combine(tmp,"release.json"),raw);
   if(Directory.Exists(dir))Directory.Move(dir,dir+".invalid-"+Guid.NewGuid().ToString("N"));
   Directory.Move(tmp,dir);
  }finally{if(Directory.Exists(tmp))Directory.Delete(tmp,true);}
 }
 public sealed class Offer {
  readonly byte[] manifest;
  readonly Version target;
  public string Label {get{return "v"+target.ToString(3);}}
  public Offer(byte[] raw){
   manifest=raw;
   target=new Version(Verify(raw).version);
  }
  public bool IsNew {get{return target>current;}}
  public void Install(){
   if(!IsNew)throw new InvalidDataException();
   var ready=Installed();
   if(ready==null||new Version(Path.GetFileName(Path.GetDirectoryName(ready)))<target)
    Stage(manifest,Fetch("JikdingGeupsikpyo-Windows.zip",16777216));
   if(Installed()==null)throw new InvalidDataException();
  }
 }
 public static Offer Check(){
  var offer=new Offer(Fetch("release.json",8192));
  return offer.IsNew?offer:null;
 }
 public static int Test(bool live){
  root=Path.GetFullPath("work/test/"+Guid.NewGuid().ToString("N"));
  try{
   current=new Version(1,0,0,0);
   if(live){
    var offer=Check();
    if(offer==null||Installed()!=null)return 70;
    offer.Install();
    return Installed()!=null?0:70;
   }
   var raw=File.ReadAllBytes("work/menu-cloud/site/release.json");
   var zip=File.ReadAllBytes("work/menu-cloud/site/GasanLunch-Windows.zip");
   var r=Verify(raw);
   if(!new Offer(raw).IsNew||Installed()!=null)return 78;
   try{Verify(Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(raw).Replace(r.version,"9.0.0.0")));return 71;}catch(InvalidDataException){}
   using(var ms=new MemoryStream()){
    using(var z=new ZipArchive(ms,ZipArchiveMode.Create,true))using(var s=z.CreateEntry("Lunch.exe").Open())s.WriteByte(0);
    try{Stage(raw,ms.ToArray());return 72;}catch(InvalidDataException){}
   }
   Stage(raw,zip);var path=Installed();if(path==null)return 73;
   File.AppendAllText(path,"corrupted");if(Installed()!=null)return 74;
   Stage(raw,zip);if(Installed()==null)return 75;
   current=new Version(r.version);return !new Offer(raw).IsNew&&Installed()==null?0:76;
  }catch(Exception e){File.WriteAllText("work/update-error.txt",e.ToString());return 77;}
  finally{if(Directory.Exists(root))Directory.Delete(root,true);}
 }
}
