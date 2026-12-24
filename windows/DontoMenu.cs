using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
    if(food=="으도")food="우동";
    if(food.Length>=2&&food.Length<=36&&Regex.IsMatch(food,@"^[가-힣0-9&/(),+]+$")&&Regex.IsMatch(food,"[가-힣]{2}"))foods.Add(food);
   }
  }
  return foods.Count>=(dinner?2:4)&&foods.Count<=20?string.Join(" · ",foods):null;
 }

 static readonly Regex BoardDate = new Regex(
  @"(?<!\d)(?:(?<year>\d{4})[.년])?(?<month>\d{1,2})[.월](?<day>\d{1,2})일?\((?<weekday>[일월화수목금토])(?:요일)?\)");

 sealed class BoardImage {
  readonly byte[] pixels;
  readonly int width,height;

  internal BoardImage(BitmapSource raw){
   var image=new FormatConvertedBitmap(raw,PixelFormats.Bgr32,null,0);
   width=image.PixelWidth;
   height=image.PixelHeight;
   pixels=new byte[width*height*4];
   image.CopyPixels(pixels,width*4,0);
  }

  internal int Width {get{return width;}}
  internal int Height {get{return height;}}

  int Pixel(int x,int y){return (y*width+x)*4;}
  bool Ink(int x,int y){
   int i=Pixel(x,y);
   return pixels[i]*11+pixels[i+1]*59+pixels[i+2]*30<14000;
  }

  // The colored label is a wide, solid band. Individual colored letters
  // in the following menu rows cannot satisfy its width and height checks.
  internal int LabelEnd(int center,bool dinner,bool compact){
   int left=center-(int)(width*.17),right=center+(int)(width*.04);
   if(left<0||right>width)return -1;
   int first=(int)(height*(dinner?.63:(compact?.28:.19))),last=(int)(height*(dinner?.84:.37));
   int run=0;
   for(int y=first;y<last;y++){
    int count=0;
    for(int x=left;x<right;x++){
     int i=Pixel(x,y),blue=pixels[i],green=pixels[i+1],red=pixels[i+2];
     if(dinner?red>green+50&&red>blue+50:green>red+25&&green>blue+8)count++;
    }
    if(count>=width*.064){run++;continue;}
    if(run>=height*.018)return y;
    run=0;
   }
   return -1;
  }

  internal string[] Block(int left,int right,int top,int bottom,double scale=2){
   var source=BitmapSource.Create(width,height,96,96,PixelFormats.Bgr32,null,pixels,width*4);
   var crop=new CroppedBitmap(source,new System.Windows.Int32Rect(left,top,right-left,bottom-top));
   var large=new TransformedBitmap(crop,new ScaleTransform(scale,scale));
   return Kakao.Recognize(Kakao.Encode(large)).Lines.Select(line=>line.Text).ToArray();
  }

  internal IEnumerable<Tuple<int,int>> RowBounds(int left,int right,int top,int bottom){
   int start=-1,lastInk=-1;
   for(int y=top;y<=bottom;y++){
    int count=0;
    if(y<bottom)for(int x=left;x<right;x++)if(Ink(x,y))count++;
    if(count>=Math.Max(2,width/280)){
     if(start<0)start=y;
     lastInk=y;
    }else if(start>=0&&(y==bottom||y-lastInk>Math.Max(2,height*.006))){
     int stop=lastInk+1;
     if(stop-start>=height*.013&&stop-start<=height*.065)
      yield return Tuple.Create(start,stop);
     start=-1;
    }
   }
  }

  // A short dish can disappear as an isolated line. Pair it with the next
  // physical row and require its independently read suffix at both scales.
  internal string ShortFirst(int left,int right,Tuple<int,int> first,Tuple<int,int> second,string next){
   next=Regex.Replace(next,@"\s+","");
   if(!Regex.IsMatch(next,@"^[가-힣]{3,}$"))return null;
   int end=left;
   for(int y=first.Item1;y<first.Item2;y++)
    for(int x=left;x<right;x++)if(Ink(x,y))end=Math.Max(end,x+1);
   int line=Math.Max(first.Item2-first.Item1,second.Item2-second.Item1);
   if(end<=left||end-left>line*3)return null;
   int pad=line/2,shift=end-left+pad,w=right-left+shift+2*pad,h=line+2*pad;
   var gray=Enumerable.Repeat((byte)255,w*h).ToArray();
   foreach(var row in new[]{first,second}){
    int offset=pad+(row==first?0:shift);
    for(int y=row.Item1;y<row.Item2;y++)
     for(int x=left;x<(row==first?end:right);x++)
      gray[(y-row.Item1+pad)*w+x-left+offset]=pixels[Pixel(x,y)+1];
   }
   var pair=BitmapSource.Create(w,h,96,96,PixelFormats.Gray8,null,gray,w);
   string agreed=null;
   foreach(double scale in new[]{1.0,1.5}){
    var image=new TransformedBitmap(pair,new ScaleTransform(scale,scale));
    string text=Regex.Replace(Kakao.Recognize(Kakao.Encode(image)).Text,@"\s+","");
    if(!text.EndsWith(next,StringComparison.Ordinal))return null;
    string dish=text.Substring(0,text.Length-next.Length);
    if(!Regex.IsMatch(dish,@"^[가-힣]{2,3}$")||(agreed!=null&&dish!=agreed))return null;
    agreed=dish;
   }
   return agreed;
  }

  internal string ReadRow(int left,int right,int top,int bottom){
   const int zoom=3,padding=24;
   int wide=(right-left)*zoom+2*padding,high=(bottom-top)*zoom+2*padding;
   var gray=Enumerable.Repeat((byte)255,wide*high).ToArray();
   for(int y=padding;y<high-padding;y++){
    for(int x=padding;x<wide-padding;x++){
     int i=Pixel(left+(x-padding)/zoom,top+(y-padding)/zoom);
     int shade=(pixels[i]*11+pixels[i+1]*59+pixels[i+2]*30)/100;
     gray[y*wide+x]=(byte)Math.Max(0,Math.Min(255,(shade-50)*2));
    }
   }
   var bitmap=BitmapSource.Create(wide,high,96,96,PixelFormats.Gray8,null,gray,wide);
   string text=Kakao.Recognize(Kakao.Encode(bitmap)).Text.Trim();
   if(text.Length!=0)return text;

   // A lone glyph may be ignored by OCR. Repeat the same crop and
   // accept a result only if both copies agree.
   int min=right,max=left;
   for(int y=top;y<bottom;y++)for(int x=left;x<right;x++)if(Ink(x,y)){min=Math.Min(min,x);max=Math.Max(max,x);}
   if(max-min>=(bottom-top)*1.35)return text;
   int span=(max-min+1)*zoom;
   int repeatWidth=span*2+padding*3;
   var repeated=Enumerable.Repeat((byte)255,repeatWidth*high).ToArray();
   for(int row=0;row<high;row++){
    int source=row*wide+padding+(min-left)*zoom;
    Buffer.BlockCopy(gray,source,repeated,row*repeatWidth+padding,span);
    Buffer.BlockCopy(gray,source,repeated,row*repeatWidth+2*padding+span,span);
   }
   var duplicate=BitmapSource.Create(repeatWidth,high,96,96,PixelFormats.Gray8,null,repeated,repeatWidth);
   string pair=Regex.Replace(Kakao.Recognize(Kakao.Encode(duplicate)).Text,@"\s+","");
   return pair.Length==2&&pair[0]==pair[1]?pair.Substring(0,1):text;
  }
 }

 static string BoardMeal(BoardImage image,int left,int right,int start,int end,bool dinner,bool compact){
  if(start<0||end<=start)return null;
  string[] rows;
  if(compact){
   rows=image.Block(left,right,start,end,1.5);
   var bounds=image.RowBounds(left,right,start,end).ToArray();
   if(rows.Length>=2&&rows.Length+1==bounds.Length){
    string first=image.ShortFirst(left,right,bounds[0],bounds[1],rows[0]);
    if(first!=null)rows=new[]{first}.Concat(rows).ToArray();
   }
   if(rows.Length!=bounds.Length)return null;
  }else if(dinner){
   rows=image.RowBounds(left,right,start,end).Select(r=>image.ReadRow(left,right,r.Item1,r.Item2)).ToArray();
  }else rows=image.Block(left-(int)(image.Width*.03),right,start,end);
  var foods=new List<string>();
  foreach(string row in rows){
   string food=Regex.Replace(row,@"\s+","");
   food=Regex.Replace(food,@"^[^가-힣(0-9]+","")
    .Replace("감자재볶음","감자채볶음").Replace("부대행우동볶음","부대햄우동볶음")
    .Replace("그린셀러드","그린샐러드").Replace("매실자","매실차")
    .Replace("계절반잔2종","계절반찬2종").Replace("계절반진卜2종","계절반찬2종");
   food=Regex.Replace(food,@"(\d+)종$"," $1종");
   if(!compact)food=food.Replace("&"," & ");
   if(food.StartsWith("김치/"))food=food.Replace("/"," · ");
   if(!Regex.IsMatch(food,@"^(?:김|[가-힣]{2}[가-힣0-9 /&·(),+]{0,34})$"))return null;
   foods.Add(food);
  }
  return foods.Count>=(dinner?2:4)&&foods.Count<=20?string.Join(" · ",foods):null;
 }

 internal static Feed[] FromPhoto(byte[] bytes,DateTime day,string code,int slide){
  var ocr=Kakao.Recognize(bytes);
  var result=new Feed[2];
  using(var stream=new MemoryStream(bytes)){
   var bitmap=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
   var headers=ocr.Lines.Select(line=>new {
    Date=BoardDate.Match(Regex.Replace(line.Text,@"\s+","")),
    X=line.Words.Min(word=>word.BoundingRect.Left),
    Right=line.Words.Max(word=>word.BoundingRect.Right),
    Y=line.Words.Min(word=>word.BoundingRect.Top)
   }).Where(line=>line.Date.Success&&line.Y<bitmap.PixelHeight*.28&&
    line.Right-line.X<bitmap.PixelWidth*.5).OrderBy(line=>line.X).ToArray();
   if(headers.Length==0){
    var lines=ocr.Lines.Select(line=>line.Text).ToArray();
    for(int i=0;i<result.Length;i++)result[i]=FromLines(lines,day.AddDays(i),code,slide);
    return result;
   }
   if(headers.Length>2)return result;
   if(headers.Length==2&&(Math.Abs(headers[0].Y-headers[1].Y)>bitmap.PixelHeight*.035||
    headers[1].X-headers[0].X<bitmap.PixelWidth*.32||
    (headers[0].Right+headers[0].X)>=bitmap.PixelWidth||
    (headers[1].Right+headers[1].X)<bitmap.PixelWidth||
    (headers[0].Date.Groups["month"].Value==headers[1].Date.Groups["month"].Value&&
     headers[0].Date.Groups["day"].Value==headers[1].Date.Groups["day"].Value)))return result;

   var image=new BoardImage(bitmap);
   foreach(var header in headers){
    int center=(int)((header.X+header.Right)/2);
    bool leftColumn=center<image.Width*.5;
    bool compact=header.Y>=image.Height*.20;
    int left=(int)(image.Width*(compact?(leftColumn?.095:.551):(leftColumn?.120:.565)));
    int right=(int)(image.Width*(leftColumn?.475:.920));
    if(header.X<left-image.Width*.04||header.Right>right)return new Feed[2];
    var match=header.Date;
    int lunch=image.LabelEnd(center,false,compact),dinner=image.LabelEnd(center,true,compact);
    for(int i=0;i<result.Length;i++){
     var date=day.AddDays(i);
     if(int.Parse(match.Groups["day"].Value)!=date.Day||int.Parse(match.Groups["month"].Value)!=date.Month||
      (match.Groups["year"].Success&&int.Parse(match.Groups["year"].Value)!=date.Year)||
      match.Groups["weekday"].Value!="일월화수목금토"[(int)date.DayOfWeek].ToString())continue;
     string menu=BoardMeal(image,left,right,lunch<0?-1:Math.Max(lunch,(int)(image.Height*(compact?.344:.317))),(int)(image.Height*(compact?.645:.70)),false,compact);
     string evening=BoardMeal(image,left,right,dinner<0?-1:Math.Max(dinner,(int)(image.Height*(compact?.695:.795))),(int)(image.Height*(compact?.855:1)),true,compact);
     if(menu!=null||evening!=null)result[i]=new Feed {
      date=date.ToString("yyyy-MM-dd"),menu=menu,dinner=evening,post=Profile+"p/"+code+"/",
      slide=slide,column=leftColumn?"left":"right"
     };
    }
   }
  }
  return result;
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
   Feed[] found;
   try{found=FromPhoto(bytes,day,post.shortcode,i+1);}
   catch(IOException){continue;}catch(FormatException){continue;}
   for(int j=0;j<meals.Length;j++){
    if(meals[j]==null)meals[j]=found[j];
    else if(found[j]!=null&&!string.IsNullOrEmpty(found[j].menu)&&!string.IsNullOrEmpty(found[j].dinner)&&
      (string.IsNullOrEmpty(meals[j].menu)||string.IsNullOrEmpty(meals[j].dinner)))meals[j]=found[j];
   }
   if(meals.All(m=>m!=null&&!string.IsNullOrEmpty(m.menu)&&!string.IsNullOrEmpty(m.dinner)))break;
  }
  return meals;
 }
}
