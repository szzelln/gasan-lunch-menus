using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class Kakao {
 internal static bool CasaCaption(string caption,DateTime day){
  string text=Regex.Replace(caption??"",@"\s+","");
  var years=Regex.Matches(text,@"(20\d{2})[년./-]");
  foreach(Match m in years)if(m.Groups[1].Value!=day.Year.ToString())return false;
  text=Regex.Replace(text,@"(?<!\d)(20\d\d)[./-](\d{1,2})[./-](\d{1,2})(?!\d)","$1년$2월$3일");
  text=Regex.Replace(text,@"(?<!\d)(\d{1,2})[./-](\d{1,2})(?!\d)","$1월$2일");
  var dates=Regex.Matches(text,@"\d{1,2}월\d{1,2}일");
  return dates.Count==0||dates.Count==1&&MatchesDate(text,day);
 }

 internal static bool CasaPhotoCaption(string caption,DateTime day){
  string text=Regex.Replace(caption??"",@"\s+","");
  var dates=Regex.Matches(text,@"(?<!\d)(?:(20\d{2})[년./-])?(\d{1,2})[월./-](\d{1,2})(?!\d)일?(?:\(?([월화수목금토일]))?");
  if(dates.Count!=1||!dates[0].Groups[4].Success)return CasaCaption(caption,day);
  var parts=dates[0].Groups;
  DateTime declared;
  try{
   declared=new DateTime(parts[1].Success?int.Parse(parts[1].Value):day.Year,
                         int.Parse(parts[2].Value),int.Parse(parts[3].Value));
  }catch(ArgumentOutOfRangeException){return false;}
  bool wrongWeekday=parts[4].Value[0]!="일월화수목금토"[(int)declared.DayOfWeek];
  if(wrongWeekday)return Math.Abs((declared-day.Date).Days)<=1;
  return CasaCaption(caption,day);
 }

 internal static string ReadCasa(byte[] data,DateTime day,string caption,out string reason){
  bool datedLunch;
  return ReadCasa(data,day,caption,out reason,out datedLunch);
 }
 internal static string ReadCasa(byte[] data,DateTime day,string caption,out string reason,out bool datedLunch){
  datedLunch=false;
  reason="caption mismatch";
  if(!CasaPhotoCaption(caption,day))return null;
  reason="invalid photo";
  if(data==null||data.Length==0)return null;
  var pic=new BitmapImage();
  try{
   using(var stream=new MemoryStream(data)){
    pic.BeginInit();pic.CacheOption=BitmapCacheOption.OnLoad;pic.StreamSource=stream;pic.EndInit();
   }
  }catch(NotSupportedException){return null;}catch(FileFormatException){return null;}catch(IOException){return null;}
  return CasaLunch(pic,day,out reason,out datedLunch);
 }

 // Only the left panel is lunch. Locate its horizontal rules before reading text.
 static string CasaLunch(BitmapImage pic,DateTime day,out string reason,out bool datedLunch){
  datedLunch=false;
  int w=pic.PixelWidth,h=pic.PixelHeight;
  reason="unsupported dimensions";
  if(w<500||h<400||w>4000||h>4000)return null;
  var bgr=new FormatConvertedBitmap(pic,PixelFormats.Bgr24,null,0);
  bool wide=w>h*1.45&&w<h*1.75;
  int left=(int)Math.Round(w*(wide?.089:.13264));
  int width=(int)Math.Round(w*(wide?.190:.17917));
  // Strong vertical rules can move together when the poster shifts in the frame.
  int scanWidth=(int)(w*.35);
  int scanHeight=(int)(h*.45);
  var scan=new byte[scanWidth*scanHeight*3];
  bgr.CopyPixels(new System.Windows.Int32Rect(0,(int)(h*.4),scanWidth,scanHeight),scan,scanWidth*3,0);
  var vertical=new int[scanWidth];
  for(int x=(int)(w*.04);x<scanWidth-3;x++){
   for(int y=0;y<scanHeight;y++){
    int i=(y*scanWidth+x)*3+1;
    if(scan[i]+24<Math.Min(scan[i-9],scan[i+9]))vertical[x]++;
   }
  }
  int first=BestRule(vertical,w,.04,.2);
  int last=BestRule(vertical,w,.22,.345);
  if(vertical[first]>scanHeight*.25&&vertical[last]>scanHeight*.25&&
     last-first>w*.125&&last-first<w*.24){
   if(Math.Abs(first-left)>w*.004)left=first;
   if(Math.Abs(last-first-width)>w*.004)width=last-first;
  }
  int pad=(int)Math.Round(w*.00972);
  var px=new byte[width*h*3];
  bgr.CopyPixels(new System.Windows.Int32Rect(left,0,width,h),px,width*3,0);
  var ink=new byte[width*h];
  var edges=new int[h];
  var counts=new int[h];
  int step=Math.Max(1,(int)Math.Round(h*.00185));
  for(int y=(int)(h*.35);y<h*.86;y++){
   for(int x=pad;x<=width-pad;x++){
    int i=y*width+x,j=i*3;
    ink[i]=Math.Min(px[j],Math.Min(px[j+1],px[j+2]));
    if(ink[i]<146)counts[y]++;
    if(px[j+1]+24<Math.Min(px[j+1-step*width*3],px[j+1+step*width*3]))edges[y]++;
   }
  }
  int top=0,mid=0;
  for(int y=(int)(.36*h);y<.60*h;y++){
   if(edges[y]<width*.22)continue;
   int second=BestRule(edges,h,(double)y/h+.012,(double)y/h+.026);
   if(edges[y]+edges[second]>edges[top]+edges[mid]){top=y;mid=second;}
  }
  // The body grows with the photographed table width.
  double bodyHeight=1.14*width/h;
  int bottom=wide?BestRule(edges,h,(double)mid/h+bodyHeight*.91,Math.Min(.86,(double)mid/h+bodyHeight*1.09))
                 :BestRule(edges,h,(double)mid/h+.24,(double)mid/h+.29);
  reason="lunch table not located";
  if(edges[top]<width*.22||edges[mid]<width*.22||edges[bottom]<width*.18)return null;
  foreach(double y in (wide?new[]{(top+1.0)/h}:new[]{.506,(top+1.1)/h,.513}).Distinct()){
   if(Math.Abs(y*h-top)>.012*h)continue;
   double offset=(double)(left-Math.Round(w*(wide?.089:.13264)))/w;
   var lines=wide?CasaLines(pic,.10+offset,y,.268+offset,(mid-1.0)/h,3)
                 :CasaLines(pic,.144+offset,y,.303+offset,y+.019,4);
   var header=Regex.Replace(string.Join("",lines),@"\s+","");
   header=CasaHeader(header);
   reason="header "+y.ToString("F3")+" "+header;
   if(Regex.IsMatch(header,"석식|저녁|샐러드"))return null;
   if(!Regex.IsMatch(header,@"\d{1,2}월\d{1,2}일"))continue;
   if(!CasaCaption(header,day))return null;
   if(Regex.IsMatch(header,"(?:중|죠)식")){datedLunch=true;break;}
  }
  if(!datedLunch&&!wide){
   // On small headers the day suffix can merge with the weekday. Retry
   // between the detected rules, requiring both weekday and meal to agree.
   var lines=CasaLines(pic,(left+10.0)/w,(double)top/h,(left+width-10.0)/w,(double)mid/h,3);
   var text=Regex.Replace(string.Join("",lines),@"\s+","");
   var match=Regex.Match(text,@"^(\d{1,2})월(\d{1,2})[일글들귿]\(?([월화수목금토일])\)?중식$");
   datedLunch=match.Success&&int.Parse(match.Groups[1].Value)==day.Month&&
    int.Parse(match.Groups[2].Value)==day.Day&&match.Groups[3].Value=="일월화수목금토"[(int)day.DayOfWeek].ToString();
   reason="ruled header "+text;
  }
  if(!datedLunch)return null;
  // Separate rows at low-ink gaps and exclude the footer rule and extras below it.
  var foods=new List<string>();
  int start=-1;
  for(int y=mid+step;y<=bottom-1;y++){
   if(y<bottom-1&&counts[y]>=Math.Round(width*.027)){
    if(start<0)start=y;
    continue;
   }
   if(start<0)continue;
   if(y-start>=h*.006){
    var food=CasaRow(ink,width,pad,start,y);
    if(food==null){
     reason+=" uncertain row "+start+"-"+y;
     return null;
    }
    foods.Add(food);
   }
   start=-1;
  }
  reason+=" rows "+foods.Count;
  return foods.Count>=4&&foods.Count<=20?string.Join(" · ",foods):null;
 }
 static int BestRule(int[] edges,int height,double from,double to){
  int best=(int)(from*height);
  for(int y=best+1;y<to*height;y++)if(edges[y]>edges[best])best=y;
  return best;
 }

 static string CasaRow(byte[] ink,int width,int pad,int start,int end){
  int height=end-start+14;
  var votes=new Dictionary<string,int>();
  // Re-read each row until two scales agree. Last pass uses binary contrast.
  foreach(double scale in new[]{1.8,2.5,3.0,2.0}){
   var pixels=Enumerable.Repeat((byte)255,width*height).ToArray();
   for(int y=start;y<end;y++)for(int x=pad;x<=width-pad;x++){
    int value=ink[y*width+x];
    pixels[(y-start+7)*width+x]=(byte)(scale==2?(value<145?0:255):Math.Min(255,Math.Max(0,(value-75)*3)));
   }
   var row=BitmapSource.Create(width,height,96,96,PixelFormats.Gray8,null,pixels,width);
   var big=new TransformedBitmap(row,new ScaleTransform(scale*(scale==2?1.25:1.38),scale));
   var raw=Regex.Replace(Recognize(Encode(big)).Text,@"\s+","");
   var food=CasaFood(raw);
   if(food==null)continue;
   int count;
   votes.TryGetValue(food,out count);
   votes[food]=count+1;
   if(count>0&&votes.Count==1)return food;
  }
  var agreed=votes.Where(pair=>pair.Value>=2).ToArray();
  return agreed.Length==1?agreed[0].Key:null;
 }
 internal static string CasaHeader(string header){
  // 일 can be the date suffix in 22일. Never collapse it to 2일.
  return Regex.Replace(header,@"(월\d{2})2(?=[월화수목금토일])","$1일");
 }
 internal static bool CasaSelfTest(){
  var day=new DateTime(2026,12,21);
  if(!CasaCaption(CasaHeader("12월22일(화)중식"),day.AddDays(1))||
     CasaCaption(CasaHeader("12월22일(화)중식"),new DateTime(2026,12,2)))return false;
  return CasaCaption("12월 21일 월요일 메뉴",day)&&!CasaCaption("12월 21일 화요일",day)&&
   !CasaCaption("2025/12/21",day)&&!CasaCaption("12/17",day)&&!CasaCaption("12월 17일, 12월 21일",day)&&
   CasaFood("생선까스&")==null&&CasaFood("석식")==null&&CasaFood("생과일")=="생과일";
 }
 static string CasaFood(string t){
  // Only normalize observed variants within the lunch column.
  if(t.Length<2||t.Length>35||t.EndsWith("&")||Regex.IsMatch(t,"석식|중식|원산지|원두|아이스크림|메뉴"))return null;
  t=t.Replace("삼겹살꽈리고주불고기","삼겹살꽈리고추불고기").Replace("오징억&브로콜리숙회","오징어&브로콜리숙회")
   .Replace("스위트콘김지전","스위트콘김치전").Replace("김지우동","김치우동").Replace("오븐지즈불닭","오븐치즈불닭")
   .Replace("구운짜래김","구운파래김").Replace("양녈장","양념장").Replace("오의백목의무짐","오이백목이무침");
  t=Regex.Replace(t,@"^(?:옥r기|폭r기|복r기|육미)밥/[백팩][이미]밥$","흑미밥/백미밥");
  t=Regex.Replace(t,@"^배주우겨\^l국$","배추우거지국");
  t=Regex.Replace(t,@"^삼겹살네리[약와]꽤구의$","삼겹살데리야끼구이");
  t=Regex.Replace(t,@"^방가루세우튀김&결리S$","빵가루새우튀김&칠리S");
  t=Regex.Replace(t,@"^그릴소세지구의&어스하드S$","그릴소세지구이&머스타드S");
  t=Regex.Replace(t,@"^그린[섇섈첄][근력]1?드$","그린샐러드");
  t=Regex.Replace(t,@"^장그t백숙$","장각백숙");
  t=Regex.Replace(t,@"^오징[의어]&브로[콜클]리숙회$","오징어&브로콜리숙회");
  t=Regex.Replace(t,@"^생[선신](?:11t|T1t)스&[여의]니언S$","생선까스&어니언소스");
  t=Regex.Replace(t,@"^(?:아삭이고주&穹장|Ot삭의고주&瞖장)$","아삭이고추&쌈장");
  if(t=="일Et리김지"||t=="알탁리김직")t="알타리김치";
  if(t=="옥미밥/백미밥"||t=="육미밥/백미밥")return "흑미밥/백미밥";
  if(t=="김지쯰개")return "김치찌개";
  if(t=="상점보쐄&세우섯"||t=="상접보쐄&세우섯"||t=="상접보쌈&세우섯")return "삼겹보쌈&새우젓";
  if(t=="잡쏼모쯰떡")return "찹쌀모찌떡";
  if(t=="모듬욱김지무짐")return "모듬묵김치무침";
  if(t=="말랑의무짐&배주쌈")return "말랭이무침&배추쌈";
  if(t=="배주일무결절의")return "배추열무겉절이";
  if(t=="옥이밥/백미밥")return "흑미밥/백미밥";
  if(t=="에울수제비"||t=="에물수제비")return "해물수제비";
  if(Regex.IsMatch(t,@"^[!:I]*수제\(양념&후락의드\)지(?:코!)?$"))return "수제(양념&후라이드)치킨";
  if(Regex.IsMatch(t,@"^숯불고주장구의$|^숮불고주장구의$"))return "숯불고추장구이";
  if(Regex.IsMatch(t,@"^I?새싹[역띄][갈칼]미구의$"))return "새싹떡갈비구이";
  if(Regex.IsMatch(t,@"^[1i]?연근혹임자무침$"))return "연근흑임자무침";
  if(t=="배주김지"||t=="배주김자")return "배추김치";
  if(t=="과두기")t="깍두기";
  return Regex.IsMatch(t,@"^[가-힣&./(),+]+S?$")?t:null;
 }
}
