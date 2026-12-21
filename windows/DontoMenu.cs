using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal static class DontoMenu {
 const string Profile="https://www.instagram.com/donto_gasan/";
 public class Embed { public Context context; }
 public class Context { public string username; public Entry[] graphql_media; }
 public class Entry { public Post shortcode_media; }
 public class Owner { public string username; }
 public class Sidecar { public Edge[] edges; }
 public class Edge { public Post node; }
 public class Post {
  public string shortcode,display_url;
  public long taken_at_timestamp;
  public bool is_video;
  public Owner owner;
  public Sidecar edge_sidecar_to_children;
 }
 internal static Post Latest(string html){
  var token=Regex.Match(html,@"(?<=""contextJSON"":)\s*""(?:\\.|[^""\\])*""");
  if(!token.Success)return null;
  var json=new JavaScriptSerializer{MaxJsonLength=2000000};
  var profile=json.Deserialize<Embed>(json.Deserialize<string>(token.Value)).context;
  if(profile==null||profile.username!="donto_gasan"||profile.graphql_media==null)return null;
  return profile.graphql_media.Select(e=>e.shortcode_media)
   .Where(p=>p!=null&&p.owner!=null&&p.owner.username=="donto_gasan")
   .OrderByDescending(p=>p.taken_at_timestamp).FirstOrDefault();
 }
 internal static Feed FromLines(string[] lines,DateTime day,string code,int slide){
  var header=lines.Take(4).Select(line=>Regex.Match(Regex.Replace(line,@"\s+",""),@"(?:(?<year>\d{4})년)?(?<month>\d{1,2})월(?<day>\d{1,2})일")).FirstOrDefault(m=>m.Success);
  if(header==null||int.Parse(header.Groups["month"].Value)!=day.Month||int.Parse(header.Groups["day"].Value)!=day.Day||
   (header.Groups["year"].Success&&int.Parse(header.Groups["year"].Value)!=day.Year))return null;
  string menu=MealLines(lines,false);
  string dinner=MealLines(lines,true);
  if(string.IsNullOrEmpty(menu)&&string.IsNullOrEmpty(dinner))return null;
  return new Feed{date=day.ToString("yyyy-MM-dd"),menu=menu,dinner=dinner,post=Profile+"p/"+code+"/",slide=slide};
 }
 static string MealLines(string[] lines,bool dinner){
  var foods=new List<string>();
  bool found=false;
  string heading=dinner?"석식|DINNER|17:00":"중식|LUNCH|11:00";
  string end=dinner?"중식|LUNCH|셀프바|준비되어":"석식|셀프라면|준비되어|17:00|DINNER";
  foreach(var raw in lines){
   var line=Regex.Replace(raw,@"\s+","");
   if(!found){found=Regex.IsMatch(line,heading,RegexOptions.IgnoreCase);continue;}
   if(Regex.IsMatch(line,end,RegexOptions.IgnoreCase))break;
   foreach(var part in line.Split(',')){
    var food=Regex.Replace(part,@"^[^가-힣(0-9]+","")
     .Replace("김지국","김치국").Replace("메츄리알","메추리알")
     .Replace("그린셀러드","그린샐러드").Replace("매실자","매실차");
    if(food=="짝두기")food="깍두기";
    if(food.Length>=2&&food.Length<=36&&Regex.IsMatch(food,@"^[가-힣0-9&/(),+]+$")&&Regex.IsMatch(food,"[가-힣]{2}"))foods.Add(food);
   }
  }
  return foods.Count>=(dinner?2:4)&&foods.Count<=20?string.Join(" · ",foods):null;
 }
 internal static Feed[] Read(DateTime day){
  var post=Latest(Encoding.UTF8.GetString(Kakao.Get(Profile+"embed/?_="+DateTime.UtcNow.Ticks,2000000,true)));
  var meals=new Feed[2];
  if(post==null||!Regex.IsMatch(post.shortcode??"",@"\A[A-Za-z0-9_-]+\z"))return meals;
  var edges=post.edge_sidecar_to_children==null?null:post.edge_sidecar_to_children.edges;
  var slides=edges==null||edges.Length==0?new[]{post}:edges.Select(e=>e.node).Take(20).ToArray();
  for(int i=0;i<slides.Length;i++){
   var photo=slides[i];
   if(photo==null||photo.is_video||!Regex.IsMatch(photo.display_url??"", @"\Ahttps://[\w.-]+\.(cdninstagram\.com|fbcdn\.net)/"))continue;
   byte[] bytes;
   try{bytes=Kakao.Get(photo.display_url,8000000,true);}catch(System.IO.IOException){continue;}catch(System.Net.WebException){continue;}
   var lines=Kakao.Recognize(bytes).Lines.Select(l=>l.Text).ToArray();
   for(int j=0;j<meals.Length;j++)if(meals[j]==null)meals[j]=FromLines(lines,day.AddDays(j),post.shortcode,i+1);
   if(meals.All(m=>m!=null))break;
  }
  return meals;
 }
}
