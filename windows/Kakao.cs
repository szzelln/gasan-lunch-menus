using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using System.Threading;
using System.Collections.Generic;

internal static partial class Kakao {
 public const string Y="https://pf.kakao.com/_aKxdLs/posts", S="https://pf.kakao.com/_NHxgEn/posts";
 public static string Channel(string url){
  return Regex.Match(url??"", @"\Ahttps://pf\.kakao\.com/(_[A-Za-z0-9]+)(?:/posts)?/?(?:\?[^#]*)?\z").Groups[1].Value;
 }
 public static void Upgrade(Shop x){
  if(x.url==Feed.Guro("더소울푸드") && x.feed==x.url)x.url=S;
  if((x.url==Y && x.feed==Feed.Guro("윤스푸드"))||(x.url==S && x.feed==Feed.Guro("더소울푸드"))){
   x.feed=x.url;x.status=null;
   if(!x.manual){x.day=x.menu=x.photo=x.post=null;}
  }
 }
 public class Content {public string t; public object v;}
 public class Item {public Content[] contents;public bool is_private,unlisted;public string status,title;public long published_at,id;public Media[] media;}
 public class Media {public string type,url;}
 public class Posts {public Item[] items;}
 internal static byte[] Get(string url,int limit,bool instagram=false){
  var req=(HttpWebRequest)WebRequest.Create(url);
  req.Timeout=10000;req.ReadWriteTimeout=10000;req.AllowAutoRedirect=false;
  req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
  if(instagram){
   req.UserAgent="Mozilla/5.0 (Windows NT 10.0; Win64; x64)";
   req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
  }
  using(var res=(HttpWebResponse)req.GetResponse()){
   if(res.StatusCode!=HttpStatusCode.OK||res.ContentLength>limit)throw new IOException("Menu source HTTP "+(int)res.StatusCode);
   using(var stream=res.GetResponseStream())using(var data=new MemoryStream()){
    var buf=new byte[16384];int read;
    while((read=stream.Read(buf,0,buf.Length))>0){
     if(data.Length+read>limit)throw new IOException();data.Write(buf,0,read);
    }return data.ToArray();
   }
  }
 }
 static void Wait(IAsyncInfo op){
  for(int i=0;i<1200&&op.Status==AsyncStatus.Started;i++)Thread.Sleep(10);
  if(op.Status!=AsyncStatus.Completed){op.Cancel();throw new IOException("OCR");}
 }
 internal static OcrResult Recognize(byte[] bytes){
  var engine=OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("ko"));
  if(engine==null)throw new NotSupportedException();
  using(var st=new InMemoryRandomAccessStream())using(var w=new DataWriter(st)){
   w.WriteBytes(bytes);var op=w.StoreAsync();Wait(op);op.GetResults();st.Seek(0);
   var d=Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(st);Wait(d);
   var decoder=d.GetResults();
   if(decoder.PixelWidth>4000||decoder.PixelHeight>4000)throw new InvalidDataException();
   var a=decoder.GetSoftwareBitmapAsync();Wait(a);
   using(var b=a.GetResults()){
    var r=engine.RecognizeAsync(b);Wait(r);return r.GetResults();
   }
  }
 }
 internal static byte[] Encode(BitmapSource pic){
  var enc=new JpegBitmapEncoder{QualityLevel=92};enc.Frames.Add(BitmapFrame.Create(pic));
  using(var m=new MemoryStream()){enc.Save(m);return m.ToArray();}
 }
 public static string Photo(byte[] bytes,DateTime today,bool yoon){
  int column;
  return Photo(bytes,today,yoon,out column);
 }
 static string Photo(byte[] bytes,DateTime today,bool yoon,out int column){
  column=-1;
  var result=Recognize(bytes);
  var pic=new BitmapImage();pic.BeginInit();pic.CacheOption=BitmapCacheOption.OnLoad;pic.StreamSource=new MemoryStream(bytes);pic.EndInit();pic.Freeze();
  int width=pic.PixelWidth,height=pic.PixelHeight;
  string pattern=@"(?<!\d)(?:(?<year>20\d\d)[년./-])?0?"+today.Month+@"[월./-]0?"+today.Day+@"(?!\d)";
  var hits=new List<double>();int dates=0;
  foreach(var line in result.Lines){
   var key=Regex.Replace(line.Text,@"\s","");var words=line.Words;
   if(!Regex.IsMatch(key,@"(?<!\d)\d{1,2}[월./-]\d{1,2}(?!\d)"))continue;
   dates++;
   var match=Regex.Match(key,pattern);
   if(!match.Success || (match.Groups["year"].Success&&match.Groups["year"].Value!=today.Year.ToString()))continue;
   if(yoon&&(!key.Contains("점심")||key.Contains("저녁")||key.Contains("석식")||
      words[0].BoundingRect.Y>height*.22||Regex.Matches(key,@"(?<!\d)\d{1,2}[월./-]\d{1,2}(?!\d)").Count!=1))continue;
   var dow=Regex.Match(key,@"\(([월화수목금토일])");
   if(dow.Success&&dow.Groups[1].Value!="일월화수목금토"[(int)today.DayOfWeek].ToString())continue;
   hits.Add(words[0].BoundingRect.X);
  }
  if(yoon&&hits.Count>1)column=-2;
  if(hits.Count!=1)return null;
  if(yoon){
   if(width<height||width>height*1.6)return null;
   column=hits[0]<width/2?0:1;
   int left=column==0?0:(width+1)/2;
   return Convert.ToBase64String(Encode(new CroppedBitmap(pic,new System.Windows.Int32Rect(left,0,width/2,height))));
  }
  if(dates!=1||!Regex.IsMatch(result.Text,"메뉴|식단|중식|점심|한식|김치")||Regex.IsMatch(result.Text,"석식|저녁"))return null;
  return Convert.ToBase64String(Encode(pic));
 }
 public static string Scan(string photo,double scale,int threshold){
  var pic=new BitmapImage();pic.BeginInit();pic.CacheOption=BitmapCacheOption.OnLoad;pic.StreamSource=new MemoryStream(Convert.FromBase64String(photo));pic.EndInit();
  int w=pic.PixelWidth,h=pic.PixelHeight;
  var gray=new FormatConvertedBitmap(pic,System.Windows.Media.PixelFormats.Gray8,null,0);
  var pixels=new byte[w*h];gray.CopyPixels(pixels,w,0);
  for(int y=0;y<h;y++)for(int x=0;x<w;x++){
   int i=y*w+x;
   if(x<4||x>=w-4||y<h*.218||y>h*.795||pixels[i]>threshold)pixels[i]=255;
  }
  var clean=BitmapSource.Create(w,h,96,96,System.Windows.Media.PixelFormats.Gray8,null,pixels,w);
  var resized=new TransformedBitmap(clean,new System.Windows.Media.ScaleTransform(scale*1.32,scale));
  return string.Join("|",Recognize(Encode(resized)).Lines.Select(l=>l.Text.Replace(" ","")));
 }

 // Normalize recurring Korean OCR errors on the two-column lunch form.
 public static string CorrectYoon(string text){
  if(string.IsNullOrEmpty(text))return text;
  text=text.Replace("전주공나물해장국","전주콩나물해장국").Replace("에물완자전","해물완자전")
   .Replace("통하몬드일지볶음","통아몬드멸치볶음");
  text=text.Replace("소고기쏼국수","소고기쌀국수").Replace("지코바지킨","지코바치킨")
   .Replace("지코바지코!","지코바치킨").Replace("잡재말의억묵볶음","잡채말이어묵볶음")
   .Replace("감자재볶음","감자채볶음").Replace("비빔야재소면","비빔야채소면");
  text=text.Replace("때없는감자탕","뼈없는감자탕").Replace("집계다리튀김","집게다리튀김")
   .Replace("의장우의버Ei장조림","이장우의버터장조림").Replace("미빔약재소면","비빔야채소면")
   .Replace("비빔약재소면","비빔야채소면");
  text=Regex.Replace(text,"중[화회][미븨비]빔밥","중화비빔밥");
  text=Regex.Replace(text,"[계게]란[후부][락라][의이]","계란후라이");
  text=text.Replace("등심당수육","등심탕수육").Replace("잔지국수","잔치국수");
  text=Regex.Replace(text,"(?:건짝리l|면피래|전파래|전하래|전표t래)자반","건파래자반");
  text=Regex.Replace(text,@"[짜짝](?:사|샤|\^F)(?:이|의|OI)무[짐침]","짜샤이무침");
  text=Regex.Replace(text,@"김지(?=\s*(?:$|[·,/&+]))","김치");
  text=Regex.Replace(text,@"무짐(?=\s*(?:$|[·,/&+]))","무침");
  text=text.Replace("목살김지찜","목살김치찜").Replace("한씩잡채","한식잡채")
   .Replace("게절나물","계절나물").Replace("교존지퀸","교촌치킨");
  return Regex.Replace(text,@"\s*/\s*김치(?=\s*(?:$|[·,]))"," · 김치");
 }
 public static string MenuText(string photo){
  var lines=Scan(photo,.6,120).Split('|');
  string[] retry=null;
  var items=new List<string>();
  for(int i=0;i<lines.Length;i++){
   var row=YoonRow(lines[i]);
   if(row.Count==0){
    // Only substitute a missing row when both passes agree on line boundaries.
    if(retry==null)retry=Scan(photo,.5,100).Split('|');
    if(retry.Length==lines.Length)row=YoonRow(retry[i]);
   }
   items.AddRange(row);
  }
  return items.Count<3?null:string.Join(" · ",items);
 }
 static List<string> YoonRow(string raw){
   var items=new List<string>();
   string s=raw.Replace("쯰개","찌개").Replace("오징억","오징어").Replace("떡볶의","떡볶이")
    .Replace("배주김지","배추김치").Replace("배추김지","배추김치").Replace("표고며섯","표고버섯")
    .Replace("양짜구의","양파구이").Replace("상주쐄","상추쌈").Replace("콘지즈","콘치즈")
    .Replace("오의생재","오이생채").Replace("약재핫바","야채핫바").Replace("베의켠","베이컨")
    .Replace("후리가키I","후리가케").Replace("가쯔오장국","가쓰오장국");
   s=Regex.Replace(s,"목살[말같칼][미비]양념[찜찒찀]","목살갈비양념찜");
   s=Regex.Replace(s,"생선켜[틀를]렛","생선커틀렛");
   s=Regex.Replace(s,"(탁|Et)르(탁|Et)르소스","타르타르소스");
   s=Regex.Replace(s,"[셸셀섈일][근권럭력리러]1?드","샐러드").Replace("샐러드과일","샐러드,과일");
   foreach(var item in CorrectYoon(s).Replace(" · ",",").Split(',')){
    if(item.Length>=2&&item.Length<=30&&Regex.IsMatch(item,"^[가-힣&+()/0-9]+$"))items.Add(item.Replace("&"," & "));
   }
   return items;
 }
 static IEnumerable<string> CasaLines(BitmapImage pic,double left,double top,double right,double bottom,double scale){
  int w=pic.PixelWidth,h=pic.PixelHeight;
  var crop=new CroppedBitmap(pic,new System.Windows.Int32Rect((int)(w*left),(int)(h*top),(int)(w*(right-left)),(int)(h*(bottom-top))));
  var large=new TransformedBitmap(crop,new System.Windows.Media.ScaleTransform(scale,scale));
  return Recognize(Encode(large)).Lines.Select(line=>line.Text);
 }
 public static string LunchLines(byte[] data,bool casa,double scale,DateTime? day=null){
  if(!casa)return string.Join("|",Recognize(data).Lines.Select(l=>l.Text));
  var pic=new BitmapImage();pic.BeginInit();pic.CacheOption=BitmapCacheOption.OnLoad;pic.StreamSource=new MemoryStream(data);pic.EndInit();
  if(pic.PixelWidth<500)return "";
  if(day.HasValue){
   string reason;
   bool datedLunch;
   return CasaLunch(pic,day.Value,out reason,out datedLunch)??"";
  }
  return string.Join("|",CasaLines(pic,.137,.533,.316,.788,scale));
 }
 public const string Ss="_gdqxdn",Casa="_Bxebxon";
 public static bool Nearby(string key){return key==Ss||key==Casa;}
 static bool MatchesDate(string value,DateTime today){
  var text=Regex.Replace(value,@"\s","");
  var m=Regex.Match(text,@"(?<!\d)(\d{1,2})월(\d{1,2})일(?:\(?([월화수목금토일]))?");
  return m.Success&&int.Parse(m.Groups[1].Value)==today.Month&&int.Parse(m.Groups[2].Value)==today.Day&&
   (!m.Groups[3].Success||m.Groups[3].Value=="일월화수목금토"[(int)today.DayOfWeek].ToString());
 }
 public static string NearbyText(byte[] data,bool casa,DateTime day,string caption){
  if(casa){
   string reason;
   return ReadCasa(data,day,caption,out reason);
  }
  string[] lines=LunchLines(data,false,3,day).Split('|');
  int header=Array.FindIndex(lines,0,Math.Min(4,lines.Length),line=>MatchesDate(line,day));
  if(header<0)return null;
  var foods=new List<string>();
  foreach(string raw in lines.Skip(header+1)){
   var t=Regex.Replace(raw,@"\s","");if(t.Contains("재료공급")||t.Contains("원두")||t.Contains("국법"))break;
   if(t.Contains("월")||t.Contains("석식")||t.Contains("메뉴"))continue;
   t=t.Replace("양넘","양념").Replace("케잡","케찹").Replace("짓갈","젓갈").Replace("통들께","통들깨");
   if(t=="양념잎지")t="양념깻잎지";
   t=Regex.Replace(t,@"(?<=/)세우[짓젓]$","새우젓");
   if(t.Length>=2&&t.Length<35&&Regex.IsMatch(t,@"^[가-힣&./(),+]+$"))foods.Add(t.Replace(".","·"));
  }
  return foods.Count>=3?string.Join(" · ",foods.Select(v=>v.Replace("·",", "))):null;
 }
 internal static bool YoonWindow(DateTime published,DateTime day){
  return published.Date<=day.Date&&published.Date>=day.Date.AddDays(-7);
 }
 static Feed YoonPosts(IEnumerable<Item> posts,DateTime today){
  int photos=0;
  foreach(var p in posts.Where(p=>p.status=="published"&&!p.is_private&&!p.unlisted)
                        .OrderByDescending(p=>p.published_at).Take(8)){
   var day=new DateTime(1970,1,1).AddMilliseconds(p.published_at).AddHours(9).Date;
   if(!YoonWindow(day,today))continue;
   var caption=string.Join("\n",(p.contents??new Content[0]).Where(c=>c.t=="text").Select(c=>c.v as string));
   var compact=Regex.Replace(caption,@"[ \t]","");
   string pattern=@"(?<!\d)(?:(20\d\d)[년./-])?(\d{1,2})[월./-](\d{1,2})(?!\d)일?(?:\(([월화수목금토일])\))?";
   var dates=Regex.Matches(compact,pattern);
   if(dates.Count==1){
    var m=dates[0];
    if((!m.Groups[1].Success||m.Groups[1].Value==today.Year.ToString())&&
       int.Parse(m.Groups[2].Value)==today.Month&&int.Parse(m.Groups[3].Value)==today.Day&&
       (!m.Groups[4].Success||m.Groups[4].Value=="일월화수목금토"[(int)today.DayOfWeek].ToString())&&
       Regex.IsMatch(compact.Remove(m.Index,m.Length),@"(?m)^(?:휴무|(?:점심|중식)(?:은|는)?[:：]?(?:휴무|미운영|없음|미제공|취소|운영하지않습니다))[.!]?\r?$"))
     return new Feed{reason="점심 미제공"};
   }
   Feed candidate=null;
   int slide=0;
   foreach(var image in p.media??new Media[0]){
    slide++;
    if(image.type!="image"||!Regex.IsMatch(image.url??"",@"^https://[a-z0-9.-]+\.kakaocdn\.net/"))continue;
    if(photos>=12)return candidate??new Feed{reason="사진 검색 한도 내 점심 미확인"};
    photos++;
    try{
     int column;
     var photo=Photo(Get(image.url,8000000),today,true,out column);
     if(column==-2)return new Feed{reason="점심 날짜 중복 · 원문 확인"};
     if(photo==null)continue;
     var menu=MenuText(photo);
     if(menu==null)return new Feed{reason="점심 인식 불가 · 원문 확인"};
     if(candidate!=null){
      if(candidate.menu!=menu||candidate.column!=(column==0?"left":"right"))
       return new Feed{reason="점심 사진 불일치 · 원문 확인"};
      continue;
     }
     candidate=new Feed{date=today.ToString("yyyy-MM-dd"),menu=menu,slide=slide,
      column=column==0?"left":"right",post="https://pf.kakao.com/_aKxdLs/"+p.id};
    }catch(WebException){}catch(IOException){}catch(ArgumentException){}catch(FileFormatException){}
   }
   if(candidate!=null)return candidate;
  }
  return new Feed{reason="오늘 점심 식단 미확인"};
 }
 internal static string MissingState(bool post,bool failed,bool table){
  if(table)return "unreadable";
  if(failed)return "connection";
  return post?"posted":"missing";
 }
 internal sealed class CasaReview {
  public string post,menu,dinner,menu_sha256,dinner_sha256;
  public int slide,dinner_slide;
  public Feed Match(byte[] data,DateTime day,int number){
   if(number!=slide||string.IsNullOrEmpty(menu)||string.IsNullOrEmpty(menu_sha256))return null;
   string hash;
   using(var sha=System.Security.Cryptography.SHA256.Create())
    hash=BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
   if(hash!=menu_sha256)return null;
   return new Feed{date=day.ToString("yyyy-MM-dd"),post=post,slide=slide,menu=menu,
    dinner=dinner_slide==number&&dinner_sha256==hash?dinner:null};
  }
 }
 internal static CasaReview ReviewedCasa(DateTime day){
  using(var stream=typeof(Kakao).Assembly.GetManifestResourceStream("MenuReviews")){
   if(stream==null)return null;
   using(var reader=new StreamReader(stream)){
    var days=new JavaScriptSerializer().Deserialize<Dictionary<string,Dictionary<string,CasaReview>>>(reader.ReadToEnd());
    Dictionary<string,CasaReview> entries;
    CasaReview row;
    return days.TryGetValue(day.ToString("yyyy-MM-dd"),out entries)&&entries.TryGetValue(Casa,out row)?row:null;
   }
  }
 }
 public static Feed Read(string channel,DateTime today,Action<string> diagnostic=null){
  var raw=Get("https://pf.kakao.com/rocket-web/web/profiles/"+channel+"/posts",2000000);
  var posts=new JavaScriptSerializer().Deserialize<Posts>(Encoding.UTF8.GetString(raw));
  if(posts==null||posts.items==null)throw new InvalidDataException();
  if(channel=="_aKxdLs")return YoonPosts(posts.items,today);
  var review=channel==Casa?ReviewedCasa(today):null;
  DateTime latest=DateTime.MinValue;int tried=0;
  bool casaLunchFound=false, casaPostFound=false, downloadFailed=false;
  string datedPost=null;
  foreach(var p in posts.items.Where(p=>p.status=="published"&&!p.is_private&&!p.unlisted).OrderByDescending(p=>p.published_at)){
   var day=new DateTime(1970,1,1).AddMilliseconds(p.published_at).AddHours(9).Date;
   if(day>today.Date)continue;
   if(latest<day)latest=day;
   if(day<today.Date.AddDays(-1)||tried>=2)continue;
   var caption=string.Join(" ",(p.contents??new Content[0]).Where(c=>c.t=="text").Select(c=>c.v as string));
   if(channel==Casa&&CasaCaption(caption,today)&&MatchesDate(caption,today)&&Regex.IsMatch(caption,"메뉴|식단|중식|점심"))
   {
    casaPostFound=true;
    if(datedPost==null)datedPost="https://pf.kakao.com/"+channel+"/"+p.id;
   }
   if(p.media==null)continue;
   var image=p.media.FirstOrDefault(i=>i.type=="image");
   if(image==null)continue;
   if(Nearby(channel)){
    bool casa=channel==Casa;
    bool conflict=casa&&!CasaPhotoCaption(caption,today);
    bool reviewed=review!=null&&review.post=="https://pf.kakao.com/"+channel+"/"+p.id;
    if(conflict&&!reviewed){
     if(diagnostic!=null)diagnostic(p.id+" caption mismatch");
     continue;
    }
    tried++;
    var photos=p.media.Where(m=>m.type=="image"&&Regex.IsMatch(m.url??"",@"^https://[a-z0-9.-]+\.kakaocdn\.net/"));
    foreach(var pic in casa?photos.Reverse():photos.Take(10)){
     try{
      int slide=Array.IndexOf(p.media,pic)+1;
      if(conflict&&slide!=review.slide)continue;
      var data=Get(pic.url,8000000);
      if(reviewed){
       var confirmed=review.Match(data,today,slide);
       if(confirmed!=null)return confirmed;
       if(conflict)continue;
      }
      string reason=null;
      string text;
      if(casa){
       bool datedLunch;
       text=ReadCasa(data,today,caption,out reason,out datedLunch);
       casaLunchFound|=datedLunch;
      }else text=NearbyText(data,false,today,caption);
      if(casa&&diagnostic!=null)diagnostic("Casa "+p.id+" slide "+slide+" "+reason);
      if(text!=null)return new Feed{date=today.ToString("yyyy-MM-dd"),menu=text,slide=slide,post="https://pf.kakao.com/"+channel+"/"+p.id};
     }catch(Exception e){
      if(!(e is WebException||e is IOException||e is NotSupportedException||e is ArgumentException||
           e is FileFormatException||e is System.Runtime.InteropServices.COMException))throw;
      if(e is WebException)downloadFailed=true;
      if(diagnostic!=null)diagnostic(p.id+" slide "+(Array.IndexOf(p.media,pic)+1)+" "+e.GetType().Name);
     }
    }
    continue;
   }
   if(!Regex.IsMatch(image.url??"",@"^https://[a-z0-9.-]+\.kakaocdn\.net/"))continue;
   tried++;
   var photo=Photo(Get(image.url,8000000),today,false);
   if(photo!=null){
    var link="https://pf.kakao.com/"+channel+"/"+p.id;
    return new Feed{date=today.ToString("yyyy-MM-dd"),photo=photo,post=link};
   }
  }
  if(channel==Casa)
   return new Feed{post=datedPost,state=MissingState(casaPostFound,downloadFailed,casaLunchFound)};
  return new Feed{reason=tried>0?"사진에서 오늘 점심 확인 불가":latest==DateTime.MinValue?"공개 소식 없음":"오늘 공개 식단 미확인 · 최근 "+latest.ToString("MM.dd")};
 }
}
