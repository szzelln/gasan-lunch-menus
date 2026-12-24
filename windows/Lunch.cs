using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Shell;
using System.Net;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Globalization;
public class Shop {
 public string name,url,place,feed,day,menu,photo,status,post,route;
 public bool star,manual;
}
public class Feed {
 public string dinner,column;
 public string[] closed;
 public int slide;
 public string date,menu,name,post,photo,reason,state,sha256;
 public static string Guro(string n){return "https://xn--2e0bl1s.kr/cafeteria/"+Uri.EscapeDataString(n);}
 public static string Parse(string html,DateTime now){
  var s=Regex.Replace(html,@"(?is)<(script|style)\b[^>]*>.*?</\1>"," ");
  s=Regex.Replace(s,@"(?i)<img[^>]*alt=['""]메뉴 사진['""][^>]*>"," 메뉴 사진 ");
  s=Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(s,"<[^>]*>"," ")),@"\s+"," ");
  var m=Regex.Match(s,@"수집일시\s*:?\s*(?:(\d{4})년\s*)?(\d+)월\s*(\d+)일\s*\(([일월화수목금토])\)\s*\d{1,2}:\d\d");
  if(!m.Success || (m.Groups[1].Success && m.Groups[1].Value!=now.Year.ToString()) || int.Parse(m.Groups[2].Value)!=now.Month || int.Parse(m.Groups[3].Value)!=now.Day || m.Groups[4].Value!="일월화수목금토"[(int)now.DayOfWeek].ToString())return null;
  var part=s.Substring(m.Index+m.Length);
  if(part.Contains("대표 이미지")||part.Contains("샘플"))return null;
  var t=Regex.Match(part,@"메뉴 사진\s*(.{3,450}?)\s*[0-9,]{4,6}\s*원").Groups[1].Value;
  return t.Contains("/") && !t.Contains("http") ? t.Replace("/","  ·  ") : null;
 }
 public static Feed Read(string link,DateTime now){
  var req=(HttpWebRequest)WebRequest.Create(link);
  req.Timeout=8000;req.ReadWriteTimeout=8000;req.AllowAutoRedirect=false;req.UserAgent="LunchDesk/1.0";
  using(var r=(HttpWebResponse)req.GetResponse()){
   if(r.StatusCode!=HttpStatusCode.OK)throw new IOException();
   using(var reader=new StreamReader(r.GetResponseStream(),Encoding.UTF8)){
    var buf=new char[1500000];int count=reader.ReadBlock(buf,0,buf.Length);
    if(count==buf.Length)throw new IOException();
    var body=new string(buf,0,count);
    if(new Uri(link).IdnHost=="xn--2e0bl1s.kr")return new Feed{date=now.ToString("yyyy-MM-dd"),menu=Parse(body,now)};
    return new JavaScriptSerializer().Deserialize<Feed>(body);
   }
  }
 }
}
class Lunch:Window {
 static string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GasanLunch");
 static string file=Path.Combine(folder,"shops.json");
 static JavaScriptSerializer json=new JavaScriptSerializer();
 static DateTime Now {get{return DateTime.UtcNow.AddHours(9);}}
 static string Day {get{return Now.ToString("yyyy-MM-dd");}}
 static Brush C(string x){return (Brush)new BrushConverter().ConvertFromString("#"+x);}
 const string mint="226A63",gray="596978",bg="FFFBED",white="273B4D";
 StackPanel cards=new StackPanel();TextBlock time,date;Button all,fav;bool stars,busy;string day=Day;
 List<Shop> shops;
 static TextBlock T(string s,int size=13,string col=white,bool bold=false){
  return new TextBlock{Text=s,Foreground=C(col),FontSize=size,TextWrapping=TextWrapping.Wrap,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,3,0,3)};
 }
 static Button B(string s,Action action,string col=mint){
  var b=new Button{Content=s,Background=Brushes.Transparent,Foreground=C(col),BorderThickness=new Thickness(0),FontSize=13,Padding=new Thickness(7,5,7,5),Cursor=System.Windows.Input.Cursors.Hand};
  var border=new FrameworkElementFactory(typeof(Border));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Button.BackgroundProperty));
  var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(FrameworkElement.MarginProperty,new TemplateBindingExtension(Button.PaddingProperty));cp.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(cp);
  b.Template=new ControlTemplate(typeof(Button)){VisualTree=border};
  b.MouseEnter+=(o,e)=>b.Opacity=.68;b.MouseLeave+=(o,e)=>b.Opacity=1;
  b.Click+=(o,e)=>action();return b;
 }
 static Button DayArrow(bool back,Action click){
  var turn=B("",click);
  turn.Tag=back?"‹":"›";turn.Width=26;turn.Height=36;turn.Padding=new Thickness(0);
  turn.VerticalAlignment=VerticalAlignment.Center;
  var arrow=new System.Windows.Shapes.Path{Width=14,Height=16,Stroke=C(mint),StrokeThickness=2.2,
   StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
   Data=Geometry.Parse(back?"M 9.5,3 L 4.5,8 L 9.5,13":"M 4.5,3 L 9.5,8 L 4.5,13")};
  turn.Content=arrow;
  turn.MouseEnter+=(o,e)=>{turn.Opacity=1;arrow.Stroke=C(white);};
  turn.MouseLeave+=(o,e)=>arrow.Stroke=C(mint);
  return turn;
 }
 static DockPanel Row(UIElement main,params UIElement[] right){
  var p=new DockPanel();foreach(var x in right.Reverse()){DockPanel.SetDock(x,Dock.Right);p.Children.Add(x);}p.Children.Add(main);return p;
 }
 void Save(){
  try{Directory.CreateDirectory(folder);File.WriteAllText(file+".tmp",json.Serialize(shops));if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);File.WriteAllText(file+".nearby-v1","1");}
  catch{MessageBox.Show("설정을 저장할 수 없습니다. 저장 공간을 확인하세요.");}
 }
 static Shop New(string n,string place,string url=null){
  return new Shop{name=n,place=place,url=url??Feed.Guro(n),feed=Feed.Guro(n)};
 }
 static Brush Paper(){
  var d=new DrawingGroup();
  using(var g=d.Open()){
   g.DrawRectangle(C(bg),null,new Rect(0,0,18,18));
   g.DrawRectangle(C("E3EBDD"),null,new Rect(0,0,18,0.8));
   g.DrawRectangle(C("E3EBDD"),null,new Rect(0,0,0.8,18));
  }
  return new DrawingBrush(d){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,18,18)};
 }
 public static Image Tray(){
  var d=new DrawingGroup();var pen=new Pen(C(white),1.9);
  using(var g=d.Open()){
   g.DrawRoundedRectangle(C("9CBFC8"),pen,new Rect(2,6,65,48),10,10);
   g.DrawRoundedRectangle(C("DAF1EE"),pen,new Rect(2,2,65,48),10,10);
   for(int i=0;i<3;i++)g.DrawRoundedRectangle(C(new[]{"F89B7F","FFDB79","91CDA2"}[i]),pen,new Rect(8+18*i,8,16,11),4,4);
   g.DrawEllipse(C("FFFDF6"),pen,new Point(22,33),14,11);
   g.DrawEllipse(C("FFBC77"),pen,new Point(50,33),11,11);
   for(int j=0;j<2;j++){
    double x=j==0?22:50;
    foreach(int i in new[]{-1,1}){
     g.DrawEllipse(C(white),null,new Point(x+i*4,31),1.3,1.8);
     g.DrawEllipse(C("F58980"),null,new Point(x+i*7,35),2.1,1.4);
    }
    g.DrawGeometry(null,pen,Geometry.Parse(j==0?"M19,34 Q22,39 25,34":"M47,34 Q50,39 53,34"));
   }
   g.DrawLine(new Pen(C("FFFEDE"),2),new Point(12,15),new Point(18,11));
   g.DrawEllipse(C("FFFEDE"),null,new Point(34,13),3,3);
   g.DrawEllipse(C("43785B"),null,new Point(52,13),3,3);
  }
  return new Image{Source=new DrawingImage(d),Width=66,Margin=new Thickness(0,0,12,0),RenderTransform=new RotateTransform(-6,30,25)};
 }
 const string Office="14124437.2359,4505999.5755,";
 static string Walking(Shop shop){
  string start="https://map.naver.com/p/directions/"+Office+Uri.EscapeDataString("에이스하이엔드타워3차")+",,SIMPLE_POI/";
  string end=null;
  if(!string.IsNullOrWhiteSpace(shop.route)){
   var m=Regex.Match(shop.route,@"^https://map\.naver\.com/p/directions/[^/]+/([0-9.]+,[0-9.]+,[^/?#]+)/");
   if(m.Success)end=m.Groups[1].Value;
  }
  if(end==null){
   string channel=Kakao.Channel(shop.feed);
   string coords=Office,label=null;
   if(Donto(shop))label="돈토 지하1층 B108–111";
   else if(channel=="_aKxdLs")label="윤스푸드 지하1층 B106";
   else if(channel==Kakao.Ss){coords="14124569.0397,4506043.9763,";label="씽씽푸드 대륭테크노타운22차";}
   else if(channel==Kakao.Casa){coords="14124290.4850,4505930.1997,";label="까사미아푸드 뉴티캐슬";}
   if(label!=null)end=coords+Uri.EscapeDataString(label)+",,SIMPLE_POI";
  }
  return start+(end??"-")+"/-/walk";
 }
 static Button NameLabel(Shop shop,string color){
  var link=Walking(shop);
  var b=B("",()=>Open(link));b.Background=C(color);b.HorizontalAlignment=HorizontalAlignment.Left;b.VerticalAlignment=VerticalAlignment.Center;b.Padding=new Thickness(10,1,11,2);
  var row=new StackPanel{Orientation=Orientation.Horizontal};
  row.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("F0 M7,17 C6,15 0,10 0,7 A7,7 0 1 1 14,7 C14,10 8,15 7,17 Z M10,7 A3,3 0 1 1 4,7 A3,3 0 1 1 10,7 Z"),Fill=C(white),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,1,6,0)});
  var t=T(shop.name,17,white,true);t.FontFamily=new FontFamily("HY견고딕, Malgun Gothic");t.MaxWidth=202;row.Children.Add(t);b.Content=row;
  b.ToolTip=link.EndsWith("/-/-/walk")?"회사 출발 · 네이버 지도에서 목적지 입력":"네이버 지도 도보 길찾기\n에이스하이엔드타워3차 → "+Uri.UnescapeDataString(link.Split('/')[6].Split(',')[2]);
  System.Windows.Automation.AutomationProperties.SetName(b,shop.name+" 네이버 지도 길찾기");return b;
 }
 const string schedule="07:30–13:00 (30분) · 16:30 · 17:30";
 Button dinnerTab;
 TextBlock mealHeading;
 bool evening;
 static bool Excluded(Shop x){return x.name=="더소울푸드"||Kakao.Channel(x.url)=="_NHxgEn"||Kakao.Channel(x.feed)=="_NHxgEn"||x.url==Feed.Guro("더소울푸드");}
 static int Slot(DateTime now){
  int m=now.Hour*60+now.Minute;
  if(m>=990&&m<1141)return m<1050?12:13;
  return m<450||m>780?-1:(m-450)/30;
 }
 DateTime lastCheck=DateTime.MinValue;
 static bool ShouldRefresh(DateTime now,DateTime last){
  int slot=Slot(now);
  return slot>=0&&(now<last||now.Date!=last.Date||slot!=Slot(last));
 }
 void Tick(){
  var now=Now;
  if(day!=Day){day=Day;flipped.Clear();foreach(var x in shops)x.status=null;ShowPublished(Current(published,now.Date),Day);time.Text=schedule;Draw();}
  if(!busy&&ShouldRefresh(now,lastCheck))Refresh();
 }

 void IncludeNearby(string key,string name,string place){
  var url="https://pf.kakao.com/"+key+"/posts";
  if(!shops.Any(x=>x.name==name||Kakao.Channel(x.url)==key||Kakao.Channel(x.feed)==key))
   shops.Add(new Shop{name=name,url=url,feed=url,place=place});
 }
 void Nearby(){
  if(!File.Exists(file)||!File.Exists(file+".nearby-v1")){
   IncludeNearby(Kakao.Ss,"씽씽푸드","대륭테크노타운 22차 1층  ·  약 3분  ·  7,500원");
   IncludeNearby(Kakao.Casa,"까사미아푸드","뉴티캐슬  ·  약 8분  ·  8,000원");
  }
  try{
   var path=Path.Combine(Path.GetDirectoryName(localFile),"lunch-cache.json");
   if(!File.Exists(path)||new FileInfo(path).Length>30000)return;
   foreach(var f in json.Deserialize<Feed[]>(File.ReadAllText(path))??new Feed[0]){
    if(f==null||f.date!=Day||string.IsNullOrWhiteSpace(f.menu)||f.menu.Length>1000)continue;
    foreach(var x in shops.Where(x=>x.day!=Day)){
     var id=Kakao.Channel(x.feed);
     if((id=="_aKxdLs"||Kakao.Nearby(id))&&Regex.IsMatch(f.post??"", @"\Ahttps://pf\.kakao\.com/"+id+@"/\d+\z")){
      x.day=Day;x.menu=f.menu;x.post=f.post;x.photo=null;x.status=null;x.manual=false;
     }
    }
   }
  }catch(IOException){}catch(ArgumentException){}catch(InvalidOperationException){}
 }
 static Rect FitWindow(Rect saved,Rect primary,Rect[] screens){
  var area=primary;double best=0;
  foreach(var screen in screens){
   var overlap=Rect.Intersect(screen,saved);
   if(overlap.IsEmpty)continue;
   double score=overlap.Width*overlap.Height;
   if(score>best){area=screen;best=score;}
  }
  double w=Math.Min(saved.Width,area.Width),h=Math.Min(saved.Height,area.Height);
  double x=best>0?saved.Left:area.Right-w-16,y=best>0?saved.Top:area.Top+14;
  return new Rect(Math.Max(area.Left,Math.Min(x,area.Right-w)),Math.Max(area.Top,Math.Min(y,area.Bottom-h)),w,h);
 }
 void ConfigureFrame(){
  WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanResize;AllowsTransparency=true;Background=Brushes.Transparent;
  WindowChrome.SetWindowChrome(this,new WindowChrome{
   CaptionHeight=0,ResizeBorderThickness=new Thickness(10),GlassFrameThickness=new Thickness(0),
   CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false
  });
  MinWidth=380;MinHeight=320;
  var area=SystemParameters.WorkArea;
  var path=Path.Combine(folder,"window-size.json");
  WindowStartupLocation=WindowStartupLocation.Manual;
  var bounds=new Rect(area.Right-446,area.Top+14,430,Math.Max(MinHeight,Math.Min(800,area.Height-26)));
  try{
   var size=json.Deserialize<double[]>(File.ReadAllText(path));
   if(size!=null && (size.Length==2||size.Length==4) && size.All(n=>!double.IsNaN(n)&&!double.IsInfinity(n)) && size[0]>=MinWidth && size[1]>=MinHeight){
    bounds=FitWindow(new Rect(area.Right-size[0]-16,area.Top+14,size[0],size[1]),area,new[]{area});
    if(size.Length==4){
     // Screen reports pixels, while WPF saves window bounds in device-independent units.
     double scale=SystemParameters.PrimaryScreenWidth/System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width;
     var screens=System.Windows.Forms.Screen.AllScreens.Select(s=>{
      var a=s.WorkingArea;return new Rect(a.X*scale,a.Y*scale,a.Width*scale,a.Height*scale);
     }).ToArray();
     bounds=FitWindow(new Rect(size[2],size[3],size[0],size[1]),area,screens);
    }
   }
  }catch{}
  Width=bounds.Width;Height=bounds.Height;Left=bounds.Left;Top=bounds.Top;
  Closing+=(o,e)=>{
   try{
    var b=RestoreBounds;
    if(b.Width>=MinWidth && b.Height>=MinHeight){
     Directory.CreateDirectory(folder);File.WriteAllText(path,json.Serialize(new[]{b.Width,b.Height,b.Left,b.Top}));
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}
  };
 }
 public Lunch(){
  Title="직딩급식표";FontFamily=new FontFamily("Malgun Gothic");ConfigureFrame();
  if(File.Exists(file))shops=json.Deserialize<List<Shop>>(File.ReadAllText(file));
  else{
   shops=new List<Shop>{New("돈토","우리 건물  B108–111   ·   8,000원","https://www.instagram.com/donto_gasan/"),New("윤스푸드","우리 건물  B106   ·   8,000원","https://pf.kakao.com/_aKxdLs/posts")};
   shops[0].star=true;

  }
  foreach(var item in shops)if(!Excluded(item))Kakao.Upgrade(item);
  Nearby();
  foreach(var shop in shops.Where(x=>Donto(x)&&!x.manual&&(x.day!=Day||string.IsNullOrWhiteSpace(x.menu)))){
   shop.status="오늘 메뉴 확인 중…";
  }
  foreach(var x in shops)if(Kakao.Channel(x.feed)==Kakao.Ss&&x.place=="대륭테크노타운 22차 1층  ·  약 2분  ·  7,500원")x.place=x.place.Replace("약 2분","약 3분");
  foreach(var x in shops.Where(z=>Kakao.Channel(z.feed)=="_aKxdLs"&&z.day==Day&&z.photo!=null&&!z.manual)){
   try{x.menu=Task.Run(()=>Kakao.MenuText(x.photo)).Result;}catch{x.menu=null;}
   x.photo=null;if(x.menu==null)x.status="게시물에서 메뉴 확인";
  }
  var root=new DockPanel();Content=new Border{Background=Paper(),CornerRadius=new CornerRadius(21),BorderBrush=C(white),BorderThickness=new Thickness(2),Padding=new Thickness(17,10,17,10),Child=root};
  var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  using(var stream=typeof(Lunch).Assembly.GetManifestResourceStream("LunchIcon"))
   Icon=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames.OrderByDescending(f=>f.PixelWidth).First();
  releaseButton=B(Updates.Label,()=>CheckRelease(true));
  releaseButton.ToolTip="앱 업데이트 확인";
  mealHeading=T("",12,mint,true);
  var top=Row(mealHeading,releaseButton,B("↻",()=>Refresh(true)),B("─",()=>WindowState=WindowState.Minimized,gray),B("✕",Close,gray));
  top.MouseLeftButtonDown+=(o,e)=>DragMove();header.Children.Add(top);
  date=T("",13,white,true);var heading=T("오늘의 급식표",26,white,true);heading.FontFamily=new FontFamily("HY견고딕, Malgun Gothic");var title=Row(heading,new Border{Child=date,Background=C("FFE5A1"),CornerRadius=new CornerRadius(10),Padding=new Thickness(8,3,8,3),VerticalAlignment=VerticalAlignment.Center});var tray=Tray();DockPanel.SetDock(tray,Dock.Left);title.Children.Insert(0,tray);title.MouseLeftButtonDown+=(o,e)=>DragMove();header.Children.Add(title);
  title.SizeChanged+=(o,e)=>{
   bool compact=e.NewSize.Width<385;
   heading.FontSize=compact?20:26;tray.Width=compact?50:66;
  };
  var tabs=new StackPanel{Orientation=Orientation.Horizontal};
  tabs.Children.Add(all=B("점심반",()=>{evening=stars=false;flipped.Clear();Draw();}));
  tabs.Children.Add(dinnerTab=B("저녁반",()=>{evening=true;stars=false;flipped.Clear();Draw();}));
  tabs.Children.Add(fav=B("★ 즐겨찾기",()=>{stars=true;evening=false;flipped.Clear();Draw();}));
  var nav=Row(tabs,B("＋ 식당 추가",()=>Edit(null)));nav.Margin=new Thickness(0,10,0,10);header.Children.Add(nav);
  time=T(schedule,12,mint,true);time.TextAlignment=TextAlignment.Center;
  var footer=new Grid();footer.Children.Add(time);
  var grip=new Border{Width=20,Height=20,Background=Brushes.Transparent,Child=new System.Windows.Shapes.Path{
   Data=Geometry.Parse("M 4,16 L 16,4 M 10,16 L 16,10"),Stroke=C(mint),StrokeThickness=2},
   HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,
   Margin=new Thickness(0,0,-8,-3),Cursor=System.Windows.Input.Cursors.SizeNWSE,ToolTip="끌어서 창 크기 조절"};
  WindowChrome.SetResizeGripDirection(grip,ResizeGripDirection.BottomRight);
  footer.Children.Add(grip);DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
  root.Children.Add(new ScrollViewer{Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
  Draw();Loaded+=(o,e)=>{Refresh();CheckRelease(false,true);};
  var checkTimer=new DispatcherTimer{Interval=TimeSpan.FromHours(6)};
  checkTimer.Tick+=(o,e)=>CheckRelease(false);checkTimer.Start();
  var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};timer.Tick+=(o,e)=>Tick();timer.Start();
 }
 public class DailyList { public string date {get;set;} public string @checked {get;set;} public Feed[] list {get;set;} public Feed[] tomorrow {get;set;} }
 const string Site="https://lunch-menus-27257.web.app";
 static DailyList PublicMenus(){
  var req=(HttpWebRequest)WebRequest.Create(Site+"/today.json?m="+DateTime.UtcNow.Ticks/TimeSpan.TicksPerMinute);
  req.Timeout=12000;req.ReadWriteTimeout=12000;req.AllowAutoRedirect=false;
  req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
  using(var res=(HttpWebResponse)req.GetResponse()){
   if(res.StatusCode!=HttpStatusCode.OK||res.ContentLength>64000)throw new IOException();
   using(var sr=new StreamReader(res.GetResponseStream(),Encoding.UTF8)){
    var buf=new char[64000];int n=sr.ReadBlock(buf,0,buf.Length);
    if(n==buf.Length)throw new IOException();
    return new JavaScriptSerializer().Deserialize<DailyList>(new string(buf,0,n));
   }
  }
 }
 DailyList published;
 readonly HashSet<Shop> flipped=new HashSet<Shop>();
 static DailyList Current(DailyList data,DateTime date){
  if(data==null||data.date==date.ToString("yyyy-MM-dd"))return data;
  if(data.date!=date.AddDays(-1).ToString("yyyy-MM-dd"))return null;
  return new DailyList{date=date.ToString("yyyy-MM-dd"),list=data.tomorrow};
 }
 static bool HasMeal(string value){return !string.IsNullOrWhiteSpace(value)&&value.Length<900;}
 static Feed FindSource(Shop x,Feed[] feeds,string stamp){
  if(feeds==null)return null;
  var id=Kakao.Channel(x.feed);
  var regex=Donto(x)?@"\Ahttps://www\.instagram\.com/donto_gasan/p/[a-zA-Z0-9_-]+/\z":
   (id=="_aKxdLs"||Kakao.Nearby(id))?@"\Ahttps://pf\.kakao\.com/"+id+@"/\d+\z":null;
  if(regex==null)return null;
  return feeds.FirstOrDefault(v=>v!=null&&v.date==stamp&&Regex.IsMatch(v.post??"",regex));
 }
 static Feed FindMenu(Shop x,Feed[] feeds,string stamp,bool eveningMeal=false){
  var found=FindSource(x,feeds,stamp);
  if(found==null||!HasMeal(eveningMeal?found.dinner:found.menu))return null;
  if(!eveningMeal&&Kakao.Channel(x.feed)=="_aKxdLs")found.menu=Kakao.CorrectYoon(found.menu);
  return found;
 }
 static bool ApplyDaily(Shop x,DailyList data,string stamp){
  if(data==null||data.list==null||data.date!=stamp||stamp!=Day||(x.manual&&x.day==stamp))return false;
  var source=FindSource(x,data.list,stamp);
  if(source!=null&&source.closed!=null&&source.closed.Contains("menu")){
   x.day=stamp;x.menu=x.photo=x.post=null;x.status="점심 미제공";return true;
  }
  var f=FindMenu(x,data.list,stamp);
  if(f==null){
   if(Donto(x)&&x.day==stamp&&!string.IsNullOrWhiteSpace(x.menu))return true;
   return false;
  }
  x.day=stamp;x.menu=f.menu;x.post=f.post;x.manual=false;x.photo=null;x.status=null;
  if(Donto(x)&&f.post.Contains("/p/")&&f.slide>1&&f.slide<=20)x.post+="?img_index="+f.slide;
  return true;
 }
 Button releaseButton;
 bool restartForUpdate;
 async void CheckRelease(bool manual,bool startup=false){
  if(!releaseButton.IsEnabled||restartForUpdate)return;
  releaseButton.IsEnabled=false;
  bool installing=false;
  try{
   var offer=await Task.Run(()=>Updates.Check());
   if(!IsVisible)return;
   if(offer==null){
    releaseButton.Content=Updates.Label;
    releaseButton.ToolTip="앱 업데이트 확인";
    if(manual)MessageBox.Show(this,"최신 버전입니다.",Title);
    return;
   }
   releaseButton.Content="업데이트 "+offer.Label;
   releaseButton.ToolTip="클릭하여 업데이트";
   if(!manual&&!startup)return;
   var prompt="직딩급식표 "+offer.Label+" 업데이트가 있습니다. 지금 업데이트하시겠어요?\n\n"+
    "확인을 누르면 다운로드와 검증을 마친 뒤 앱이 자동으로 종료되고 새 버전으로 다시 열립니다.\n"+
    "취소하면 현재 버전을 계속 사용합니다.";
   if(MessageBox.Show(this,prompt,"직딩급식표 업데이트",MessageBoxButton.OKCancel,
                       MessageBoxImage.Information,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
   installing=true;
   IsEnabled=false;
   releaseButton.Content="업데이트 중…";
   await Task.Run(()=>offer.Install());
   if(!IsVisible)return;
   restartForUpdate=true;
   Application.Current.Shutdown();
  }catch{
   restartForUpdate=false;
   releaseButton.Content=Updates.Label;
   var message=installing?"업데이트를 완료하지 못했습니다. 현재 버전을 계속 사용합니다.":"업데이트를 확인하지 못했습니다.";
   releaseButton.ToolTip=message+" (클릭하여 다시 확인)";
   if(IsVisible&&(manual||installing))MessageBox.Show(this,message+"\n버전 버튼에서 다시 시도해 주세요.",Title);
  }finally{
   if(!restartForUpdate){
    if(installing)IsEnabled=true;
    releaseButton.IsEnabled=true;
   }
  }
 }
 static string MenuStatus(Feed feed){
  if(feed==null)return "오늘 메뉴 미확인";
  switch(feed.state){
   case "posted":return "오늘 게시물 확인 · 원문에서 메뉴를 확인해 주세요";
   case "connection":return "메뉴 사진 연결 실패";
   case "unreadable":return "오늘 점심 메뉴판 판독 불가";
   case "missing":return "오늘 점심 게시물 미확인";
   default:return feed.reason??"오늘 메뉴 미확인";
  }
 }
 public class StatusCase {public bool post,failed,table;public string expected;}
 public class DateCase {public string day,header;public bool expected;}
 public class CasaCases {public StatusCase[] states;public Feed[] boards;public DateCase[] dates;}
 async void Refresh(bool manual=false){
  if(busy)return;busy=true;var start=Now;lastCheck=start;time.Text="오늘 메뉴 확인 중…";
  var stamp=Day;var now=start;bool canReadSources=Slot(start)>=0;
  DailyList shared=null;
  try{shared=Current(await Task.Run(()=>PublicMenus()),start.Date);}catch{}
  ShowPublished(shared,stamp);
  var donto=shops.FirstOrDefault(Donto);
  var nextStamp=start.Date.AddDays(1).ToString("yyyy-MM-dd");
  bool needToday=donto!=null&&!(donto.manual&&donto.day==stamp)&&MissingDonto(FindSource(donto,shared==null?null:shared.list,stamp));
  bool needTomorrow=donto!=null&&MissingDonto(FindSource(donto,shared==null?null:shared.tomorrow,nextStamp));
  if((canReadSources||manual)&&(needToday||needTomorrow)){
   try{
    var meals=await Task.Run(()=>DontoMenu.Read(start.Date));
    if(meals.Any(m=>m!=null)){
     if(shared==null||shared.date!=stamp)shared=new DailyList{date=stamp};
     if(needToday&&meals[0]!=null&&meals[0].date==stamp&&!(donto.manual&&donto.day==stamp))
      shared.list=MergeDonto(donto,shared.list,meals[0]);
     if(needTomorrow&&meals[1]!=null&&meals[1].date==nextStamp)
      shared.tomorrow=MergeDonto(donto,shared.tomorrow,meals[1]);
    }
   }catch{}
  }
  ShowPublished(shared,stamp);
  if(Day==stamp&&donto!=null&&!donto.manual&&string.IsNullOrWhiteSpace(donto.menu)&&donto.status==null)
   donto.status="오늘 메뉴 미확인";
  await Task.WhenAll(shops.Where(a=>!Excluded(a)).ToArray().Select(async x=>{
   if(ApplyDaily(x,shared,stamp))return;
   if(Donto(x)||(!canReadSources&&(!manual||x.feed==null||Kakao.Channel(x.feed)=="")))return;
   if(x.day==stamp&&HasMeal(x.menu)&&shared!=null&&FindMenu(x,shared.list,stamp,true)!=null)return;
   if(x.feed==null || (x.day==stamp && x.manual))return;
   if(Kakao.Channel(x.feed)==Kakao.Casa&&x.day==stamp&&HasMeal(x.menu)&&Kakao.ReviewedCasa(start)==null)return;
   try{
    var link=x.feed;var channel=Kakao.Channel(link);
    var f=await Task.Run(()=>channel==""?Feed.Read(link,now):Kakao.Read(channel,now));
    if(x.feed!=link)return;
    if(Day!=stamp || (x.manual && x.day==stamp))return;
    if(f!=null && f.date==stamp && ((channel!=""&&f.photo!=null)||(!string.IsNullOrWhiteSpace(f.menu) && f.menu.Length<=1000))){
     x.menu=f.menu;x.day=stamp;x.manual=false;x.photo=channel==""?null:f.photo;x.post=channel==""?null:f.post;x.status=null;
     if(channel==Kakao.Casa&&HasMeal(f.dinner)&&FindSource(x,shared==null?null:shared.list,stamp)==null){
      if(shared==null)shared=new DailyList{date=stamp};
      shared.list=(shared.list??new Feed[0]).Concat(new[]{f}).ToArray();
      published=shared;
     }
     if(!string.IsNullOrWhiteSpace(f.name)&&f.name.Length<=30)x.name=f.name;
    }else{
     x.status=MenuStatus(f);
     if(channel==Kakao.Casa&&!HasMeal(x.menu)){
      x.day=stamp;
      x.post=f==null?null:f.post;
     }
    }
   }catch(NotSupportedException){x.status="한국어 OCR 설치 필요";}catch(WebException){x.status="채널 연결 실패";}catch{x.status="메뉴 형식 확인 필요";}
  }));
  busy=false;time.Text=schedule+"    |    "+Now.ToString("HH:mm")+" 조회";Save();Draw();
 }
 void ShowPublished(DailyList data,string stamp){
  if(data==null||data.date!=stamp||Day!=stamp)return;
  published=data;
  foreach(var shop in shops.Where(x=>!Excluded(x)))ApplyDaily(shop,data,stamp);
  Draw();
 }
 static bool MealClosed(Feed row,string meal){
  return row.closed!=null&&row.closed.Contains(meal);
 }
 static bool MissingDonto(Feed row){
  return row==null||(!MealClosed(row,"menu")&&!HasMeal(row.menu))||
   (!MealClosed(row,"dinner")&&!HasMeal(row.dinner));
 }
 static Feed[] MergeDonto(Shop shop,Feed[] meals,Feed found){
  var existing=FindSource(shop,meals,found.date);
  if(existing==null)return (meals??new Feed[0]).Concat(new[]{found}).ToArray();
  if(existing.post!=found.post||existing.slide!=found.slide||
   (existing.column!=null&&existing.column!=found.column))return meals;
  if(!MealClosed(existing,"menu")&&!HasMeal(existing.menu))existing.menu=found.menu;
  if(!MealClosed(existing,"dinner")&&!HasMeal(existing.dinner))existing.dinner=found.dinner;
  return meals;
 }
 static string localFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"donto.json");
 static bool Donto(Shop x){return x.url.TrimEnd('/')=="https://www.instagram.com/donto_gasan";}
 void Draw(){
  mealHeading.Text=evening?"직딩급식표   /   저녁반":"직딩급식표   /   점심반";
  date.Text=Now.ToString("M월 d일  dddd",new CultureInfo("ko-KR"));
  all.Background=stars||evening?Brushes.Transparent:C("FFE294");
  dinnerTab.Background=evening?C("FFE294"):Brushes.Transparent;
  fav.Background=stars?C("FFE294"):Brushes.Transparent;
  cards.Children.Clear();
  foreach(var x in shops.Where(a=>!Excluded(a)).OrderByDescending(a=>a.star).Where(a=>!stars||a.star)){
   if(x.day!=Day){x.menu=x.photo=x.post=null;x.manual=false;}
   var nextDay=Now.Date.AddDays(1);
   var next=published!=null&&published.date==Day?FindMenu(x,published.tomorrow,nextDay.ToString("yyyy-MM-dd"),evening):null;
   var dinner=evening&&published!=null&&published.date==Day?FindMenu(x,published.list,Day,true):null;
   if(evening){
    if(next!=null&&string.IsNullOrWhiteSpace(next.dinner))next=null;
    if((dinner==null||string.IsNullOrWhiteSpace(dinner.dinner))&&next==null)continue;
   }
   if(next==null)flipped.Remove(x);
   bool back=next!=null&&flipped.Contains(x);
   var reading=back?next:dinner;
   string post=reading!=null?reading.post:evening?x.url:x.post??x.url;
   if(reading!=null&&Donto(x)&&reading.slide>1&&reading.slide<=20)post+="?img_index="+reading.slide;
   string meal=evening?(reading==null?null:reading.dinner):back?next.menu:x.menu;
   string photo=back||evening?null:x.photo;
   var p=new StackPanel();
   cards.Children.Add(new Border{Background=C("FFFEFA"),CornerRadius=new CornerRadius(15),BorderBrush=C("829897"),BorderThickness=new Thickness(1.4),Padding=new Thickness(14,9,14,8),Margin=new Thickness(0,0,2,10),Child=p});
   var star=B(x.star?"★":"☆",()=>{x.star=!x.star;Save();Draw();},x.star?"D47D06":gray);star.FontSize=19;star.ToolTip="즐겨찾기 전환";
   p.Children.Add(Row(NameLabel(x,Donto(x)?"FFD3C1":Kakao.Channel(x.feed)==Kakao.Ss?"FFE298":Kakao.Channel(x.feed)==Kakao.Casa?"E3D6F7":"BFE9DC"),star,B("•••",()=>Edit(x),gray)));
   p.Children.Add(T(x.place,12,gray));p.Children.Add(new Border{Background=C("D7E4DF"),Height=1,Margin=new Thickness(0,4,0,3)});
   var body=new StackPanel();
   if(next==null)p.Children.Add(body);
   else{
    var turn=DayArrow(back,()=>{if(back)flipped.Remove(x);else flipped.Add(x);Draw();});
    turn.ToolTip=back?"오늘 메뉴":"내일 메뉴";
    System.Windows.Automation.AutomationProperties.SetName(turn,x.name+" "+turn.ToolTip);
    var strip=new DockPanel{Margin=back?new Thickness(-8,0,0,0):new Thickness(0,0,-8,0)};
    DockPanel.SetDock(turn,back?Dock.Left:Dock.Right);
    strip.Children.Add(turn);strip.Children.Add(body);p.Children.Add(strip);
   }
   var menu=T(meal??(evening?"오늘 저녁 메뉴 미확인":photo!=null?"오늘의 메뉴 사진":x.status??(x.feed==null?"원문에서 메뉴 확인":"오늘 메뉴 미확인")),14,meal!=null?white:mint,true);
   menu.LineHeight=24;menu.Margin=new Thickness(0,5,0,6);menu.TextAlignment=TextAlignment.Center;   if(menu.Text.Contains("·") && (meal!=null)){
    var foods=new WrapPanel{Margin=new Thickness(0,3,0,3)};
    int idx=0;
    foreach(string food in menu.Text.Split('·')){
     if(food.Trim()=="")continue;
     var part=T(food.Trim(),14,white,true);part.MaxWidth=next==null?270:252;
     var cell=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,8,0)};
     cell.Children.Add(new Border{Width=5,Height=5,CornerRadius=new CornerRadius(3),Background=C(idx++%2==0?"EE916F":"6CB8A3"),Margin=new Thickness(0,1,5,0)});
     cell.Children.Add(part);foods.Children.Add(cell);
    }
    body.Children.Add(foods);
   }else if(photo==null||meal!=null)body.Children.Add(menu);
   if(photo!=null){
    var pic=new Image{Source=Load(photo),MaxHeight=228,ToolTip="눌러서 크게 보기",Cursor=System.Windows.Input.Cursors.Hand};
    pic.MouseLeftButtonDown+=(o,e)=>new Window{Owner=this,Title=x.name,Width=600,Height=720,Content=new Image{Source=pic.Source}}.ShowDialog();body.Children.Add(pic);
   }
   string note=back?(evening?"내일 저녁 · ":"내일 식단 · ")+nextDay.ToString("M월 d일"):evening?"오늘 저녁":x.manual?"오늘 식단 · 직접 입력":"오늘 식단";
   var source=B("원문보기",()=>Open(post));
   source.Background=C("E2F4EC");source.FontWeight=FontWeights.SemiBold;source.FontSize=12;
   source.Margin=new Thickness(3,1,0,0);source.Padding=new Thickness(9,4,9,4);
   if(Donto(x)&&post.Contains("?img_index="))source.ToolTip="인스타그램 · "+post.Split('=').Last()+"장째";
   var caption=T(note,11,back?mint:gray,back);
   p.Children.Add(back||evening?Row(caption,source):Row(caption,B("메뉴 입력",()=>Input(x),gray),source));
  }
  if(cards.Children.Count==0)cards.Children.Add(T(evening?"확인된 저녁 메뉴가 없어요.":stars?"점심반에서 ☆을 눌러 즐겨찾기에 추가하세요.":"식당 링크를 추가하세요.",14,gray));
 }
 static void Open(string url){try{if(Valid(url))Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch{MessageBox.Show("링크를 열지 못했습니다.");}}
 static bool Valid(string s){Uri u;return Uri.TryCreate(s,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.UserInfo==""&&!u.IsLoopback&&u.HostNameType==UriHostNameType.Dns;}
 static BitmapImage Load(string data){
  var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=new MemoryStream(Convert.FromBase64String(data));b.EndInit();b.Freeze();return b;
 }
 Window Dialog(string title,StackPanel p){
  p.Margin=new Thickness(18);p.Children.Add(T(title,19,white,true));
  return new Window{Title=title,Owner=this,Width=360,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=C(bg),Content=p,FontFamily=FontFamily};
 }
 static TextBox Box(StackPanel p,string label,string value){
  p.Children.Add(T(label,12,gray));var t=new TextBox{Text=value??"",Padding=new Thickness(7),Background=C("E4EFEB"),Foreground=C(white),CaretBrush=C(white),BorderThickness=new Thickness(0),Margin=new Thickness(0,2,0,10)};
  p.Children.Add(t);return t;
 }
 void Edit(Shop x){
  var p=new StackPanel();var w=Dialog(x==null?"링크로 식당 추가":x.name,p);
  var link=Box(p,"식당 링크  ·  HTTPS",x==null?"":x.url);
  var name=Box(p,"이름  ·  비워 두면 링크에서 가져옵니다",x==null?"":x.name);name.MaxLength=30;
  var place=Box(p,"위치 또는 도보 시간  ·  선택",x==null?"":x.place);
  var route=Box(p,"네이버 지도 길찾기 주소  ·  선택",x==null?"":x.route);
  var feed=Box(p,"자동 조회 주소  ·  선택",x==null?"":x.feed);
  p.Children.Add(T("카카오톡 채널, 구로.kr 식당, .json 링크는 자동 조회를 시도합니다. 일반 링크는 원문을 열어 메뉴를 입력할 수 있어요.",12,gray));
  var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
  if(x!=null)buttons.Children.Add(B("삭제",()=>{if(MessageBox.Show(w,"목록에서 삭제할까요?",x.name,MessageBoxButton.YesNo)==MessageBoxResult.Yes){shops.Remove(x);Save();Draw();w.Close();}},"B63D37"));
  buttons.Children.Add(B("취소",w.Close,gray));buttons.Children.Add(B("저장",()=>{
   var s=link.Text.Trim();if(s.StartsWith("@"))s="https://www.instagram.com/"+s.Substring(1)+"/";else if(!s.Contains("://"))s="https://"+s;
   var f=feed.Text.Trim();
   if(route.Text.Trim()!=""&&!Regex.IsMatch(route.Text.Trim(),@"^https://map\.naver\.com/p/directions/[^/]+/[0-9.]+,[0-9.]+,[^/?#]+/")){MessageBox.Show("도착지가 지정된 네이버 지도 PC 길찾기 주소를 붙여 넣어 주세요.");return;}
   if(!Valid(s)||(f!=""&&!Valid(f))){MessageBox.Show("올바른 HTTPS 링크를 입력하세요.");return;}
   var u=new Uri(s);var path=u.AbsolutePath.TrimEnd('/');
   if(shops.Any(a=>a!=x && new Uri(a.url).IdnHost==u.IdnHost && new Uri(a.url).AbsolutePath.TrimEnd('/')==path && new Uri(a.url).Query==u.Query)){MessageBox.Show("이미 등록된 링크입니다.");return;}
   if(f=="" && (Kakao.Channel(s)!=""||(u.IdnHost=="xn--2e0bl1s.kr" && path.StartsWith("/cafeteria/"))||path.EndsWith(".json")))f=s;
   if(Kakao.Channel(s)=="_NHxgEn"||Kakao.Channel(f)=="_NHxgEn"||name.Text.Trim()=="더소울푸드"||s==Feed.Guro("더소울푸드")){MessageBox.Show("더소울푸드는 현재 제외된 식당입니다.");return;}var a1=x??new Shop();if(a1.url!=s||(a1.feed??"")!=f){a1.day=null;a1.status=null;}
   a1.route=route.Text.Trim();a1.url=s;a1.feed=f==""?null:f;a1.name=name.Text.Trim();
   if(a1.name=="")a1.name=path==""?u.Host:Uri.UnescapeDataString(path.Split('/').Last());
   a1.place=place.Text.Trim()==""?u.Host:place.Text.Trim();
   if(x==null)shops.Add(a1);stars=false;Save();Draw();w.Close();Tick();
  }));p.Children.Add(buttons);w.ShowDialog();
 }
 void Input(Shop x){
  string stamp=Day;var p=new StackPanel();var w=Dialog("오늘 메뉴  ·  "+x.name,p);
  var box=Box(p,stamp+"   직접 확인한 오늘 메뉴만 입력하세요.",x.menu);box.AcceptsReturn=true;box.TextWrapping=TextWrapping.Wrap;box.Height=110;box.MaxLength=1000;
  string photo=x.photo;var preview=new Image{MaxHeight=145,Source=photo==null?null:Load(photo)};p.Children.Add(preview);
  p.Children.Add(B("클립보드 사진 붙여넣기",()=>{
   try{var img=Clipboard.GetImage();if(img==null||img.PixelWidth*(long)img.PixelHeight>16000000)throw new Exception();
    var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));using(var ms=new MemoryStream()){enc.Save(ms);if(ms.Length>4000000)throw new Exception();photo=Convert.ToBase64String(ms.ToArray());preview.Source=img;}}
   catch{MessageBox.Show("4MB 이하의 메뉴 사진을 복사해 주세요.");}
  }));
  p.Children.Add(Row(B("사진 지우기",()=>{photo=null;preview.Source=null;},gray),B("취소",w.Close,gray),B("오늘만 저장",()=>{
   if(stamp!=Day){w.Close();return;}x.day=Day;x.post=null;x.photo=photo;x.menu=string.IsNullOrWhiteSpace(box.Text)?null:box.Text.Trim();x.manual=x.photo!=null||x.menu!=null;Save();Draw();w.Close();
  })));w.ShowDialog();
 }
 [STAThread]static int Main(string[] args){
  json.MaxJsonLength=100000000;ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  if(args.Length==0 && Updates.LaunchCached())return 0;
  if(args.Length>0 && (args[0]=="updatetest"||args[0]=="versioncheck"))return Updates.Test(args[0]=="versioncheck");
  if(args.Length>0 && args[0]=="near"){
   File.WriteAllText("work/nlog.txt",Kakao.LunchLines(File.ReadAllBytes("work/_gdqxdn.jpg"),false,1)+"\n");
   foreach(var scale in new double[]{1,1.5,2,2.5,3})File.AppendAllText("work/nlog.txt",scale+" "+Kakao.LunchLines(File.ReadAllBytes("work/casa.jpg"),true,scale)+"\n");
   return 0;
  }
  if(args.Length>0 && args[0]=="scan"){
   for(int i=0;i<=3;i++){
    var day=new DateTime(2026,12,new int[]{15,14,11,10}[i]);
    var bytes=File.ReadAllBytes(i==0?"work/_aKxdLs.jpg":"work/y"+i+".jpg");
    var raw=Task.Run(()=>Kakao.Photo(bytes,day,true)).Result;
    if(raw!=null)File.AppendAllText("work/textlog.txt",day.Day+" "+Task.Run(()=>Kakao.MenuText(raw)).Result+"\n");
   }
   return 0;
  }
  if(args.Length>0 && args[0]=="publiccheck"){
   try{
    folder=Path.GetFullPath("work/test");file=Path.Combine(folder,Guid.NewGuid()+".json");
    localFile=Path.Combine(folder,"no-file.json");var data=PublicMenus();var ui=new Lunch();
    data=Current(data,Now.Date);
    if(data==null)return 41;
    ui.ShowPublished(data,Day);
    var next=Now.Date.AddDays(1).ToString("yyyy-MM-dd");
    if(!ui.shops.Any(x=>FindMenu(x,data.list,Day)!=null||FindMenu(x,data.list,Day,true)!=null||
       FindMenu(x,data.tomorrow,next)!=null||FindMenu(x,data.tomorrow,next,true)!=null))return 41;
    var first=ui.shops[0];first.manual=true;if(ApplyDaily(first,data,Day))return 42;first.manual=false;
    if(ApplyDaily(first,data,"2000-01-01"))return 43;
    ui.Save();ui.Draw();if(ui.cards.Children.Count!=4)return 44;
    File.WriteAllText("work/publiccheck.txt",string.Join("\n",ui.shops.Select(x=>x.name+" "+x.post)));
    return 0;
   }catch(Exception e){File.WriteAllText("work/publiccheck.txt",e.Message);return 45;}
  }
  if(args.Length==3&&args[0]=="dontocheck"){
   try{
    var expected=json.Deserialize<Feed[]>(File.ReadAllText(args[2]));
    var date=DateTime.ParseExact(expected[0].date,"yyyy-MM-dd",CultureInfo.InvariantCulture);
    var bytes=File.ReadAllBytes(args[1]);
    var code=expected[0].post.TrimEnd('/').Split('/').Last();
    for(int offset=-1;offset<=2;offset++){
     var actual=DontoMenu.FromPhoto(bytes,date.AddDays(offset),code,1);
     for(int i=0;i<actual.Length;i++){
      int index=offset+i;
      if(index<0||index>=expected.Length){if(actual[i]!=null)return 85;continue;}
      var row=expected[index];
      if(actual[i]==null||actual[i].date!=row.date||actual[i].post!=row.post||actual[i].slide!=row.slide||
       actual[i].column!=(index==0?"left":"right")||actual[i].menu!=row.menu||actual[i].dinner!=row.dinner)
       return 86;
     }
    }
    var manual=new Shop{url="https://www.instagram.com/donto_gasan/"};
    var existing=new Feed{date=expected[0].date,post=expected[0].post,slide=1,menu="검수 식단"};
    if(!MissingDonto(existing))return 87;
    MergeDonto(manual,new[]{existing},expected[0]);
    if(existing.menu!="검수 식단"||existing.dinner!=expected[0].dinner)return 88;
    existing.dinner=null;existing.closed=new[]{"dinner"};
    MergeDonto(manual,new[]{existing},expected[0]);
    if(existing.dinner!=null||MissingDonto(existing))return 89;
    existing.closed=null;existing.column="right";
    expected[0].column="left";
    MergeDonto(manual,new[]{existing},expected[0]);
    return existing.dinner==null?0:89;
   }catch(Exception e){File.WriteAllText("donto-check-error.txt",e.ToString());return 90;}
  }
  if(args.Length==1&&args[0]=="casacheck"){
   try{
    var cases=File.Exists("casa_cases.json")?json.Deserialize<CasaCases>(File.ReadAllText("casa_cases.json")):null;
    if(cases!=null)foreach(var c in cases.states)
     if(Kakao.MissingState(c.post,c.failed,c.table)!=c.expected)return 87;
    if(cases!=null)foreach(var c in cases.dates){
     var date=DateTime.ParseExact(c.day,"yyyy-MM-dd",CultureInfo.InvariantCulture);
     if(Kakao.CasaCaption(Kakao.CasaHeader(c.header),date)!=c.expected)return 89;
    }
    var fixtures=cases!=null?cases.boards:json.Deserialize<Feed[]>(File.ReadAllText("work/casa-fixtures.json"));
    if(fixtures==null||fixtures.Length==0)return 81;
    foreach(var row in fixtures){
     var d=DateTime.ParseExact(row.date,"yyyy-MM-dd",CultureInfo.InvariantCulture);
     var data=File.ReadAllBytes("work/"+row.date+".jpg");
     var review=Kakao.ReviewedCasa(d);
     if(cases!=null&&(review==null||review.post!=row.post||review.Match(data,d,row.slide)==null||
        review.Match(data,d,row.slide+1)!=null||review.Match(new byte[]{1},d,row.slide)!=null))return 91;
     if(cases!=null)using(var sha=System.Security.Cryptography.SHA256.Create())
      if(BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant()!=row.sha256)return 88;
     string reason;
     bool datedLunch;
     string text=Kakao.ReadCasa(data,d,d.ToString("M월 d일"),out reason,out datedLunch);
     if(!datedLunch)return 85;
     Kakao.ReadCasa(data,d.AddDays(1),"",out reason,out datedLunch);
     if(datedLunch)return 86;
     File.AppendAllText("work/casa-log.txt",row.post+" slide "+row.slide+" "+reason+"\n"+text+"\n");
     if(!HasMeal(row.menu)||text!=row.menu)return 82;
     if(Kakao.NearbyText(data,true,d.AddDays(1),"")!=null||Kakao.NearbyText(data,true,d.AddDays(-1),"")!=null)return 83;
    }
    return 0;
   }catch(Exception e){File.AppendAllText("work/casa-log.txt",e.ToString());return 84;}
  }
  if(args.Length>0 && args[0]=="livecheck"){
   try{
    var today=Now;
    var a=Task.Run(()=>Kakao.Read("_aKxdLs",today)).Result;

    File.WriteAllText("work/check.txt",a.post+" "+a.reason);
    if(a.menu==null||a.post==null||a.photo!=null)return 11;File.AppendAllText("work/check.txt",a.menu);

    if(File.Exists("work/_aKxdLs.jpg")){var fixture=File.ReadAllBytes("work/_aKxdLs.jpg");var date=new DateTime(2026,12,15);
    if(Kakao.Photo(fixture,date.AddDays(-1),true)!=null || Kakao.Photo(fixture,date.AddDays(1),true)==null)return 12;}
    folder=Path.GetFullPath("work/test");file=Path.Combine(folder,Guid.NewGuid()+".json");
    localFile=Path.GetFullPath("outputs/donto.json");var win=new Lunch();
    if(win.shops.Count!=4||win.shops[1].feed!=Kakao.Y)return 13;
    var results=new List<Feed>{a};
    foreach(var key in new[]{Kakao.Ss,Kakao.Casa}){
     var near=Task.Run(()=>Kakao.Read(key,today,message=>File.AppendAllText("work/check.txt","\n"+message))).Result;
     File.AppendAllText("work/check.txt","\n"+near.post+" "+near.menu+near.reason);
     if(near.post==null||near.menu==null)return 17;
     if(key==Kakao.Casa){
      File.AppendAllText("work/check.txt","\n"+near.date+" slide "+near.slide);
      if(near.date!=today.ToString("yyyy-MM-dd")||near.slide<1||near.menu.Contains("석식"))return 18;
      if(File.Exists("work/casa-fixtures.json")){
       var expected=json.Deserialize<Feed[]>(File.ReadAllText("work/casa-fixtures.json")).FirstOrDefault(v=>v.date==near.date);
       if(expected!=null&&(near.post!=expected.post||near.slide!=expected.slide||near.menu!=expected.menu))return 19;
      }
     }
     var shop=win.shops.Single(x=>Kakao.Channel(x.feed)==key);
     shop.menu=near.menu;shop.day=near.date;shop.post=near.post;results.Add(near);
    }
    File.WriteAllText("work/lunch-cache.json",json.Serialize(results));
    var y=win.shops[1];y.day=a.date;y.menu=a.menu;y.post=a.post;win.Save();win.Draw();win.time.Text=schedule+"    |    "+Now.ToString("HH:mm")+" 조회";
    var frame=(Border)win.Content;win.Content=null;frame.Measure(new Size(430,1100));frame.Arrange(new Rect(0,0,430,1100));frame.UpdateLayout();
    var bmp=new RenderTargetBitmap(430,1100,96,96,PixelFormats.Pbgra32);bmp.Render(frame);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var fs=File.Create("work/live.png"))png.Save(fs);
    return 0;
   }catch(Exception ex){File.WriteAllText("work/check.txt",ex.ToString());return 14;}
  }
  if(args.Length>0 && args[0]=="test"){
   if(!Kakao.CasaSelfTest())return 37;
   var monday=new DateTime(2026,12,21);
   if(!Kakao.YoonWindow(monday.AddDays(-3),monday)||!Kakao.YoonWindow(monday.AddDays(-7),monday)||
      Kakao.YoonWindow(monday.AddDays(-8),monday)||Kakao.YoonWindow(monday.AddDays(1),monday))return 35;
   if(Kakao.CorrectYoon("전주공나물해장국&수란 · 에물완자전 · 통하몬드일지볶음")!="전주콩나물해장국&수란 · 해물완자전 · 통아몬드멸치볶음")return 38;
   if(Kakao.CorrectYoon("소고기쏼국수 · 지코바지코! · 잡재말의억묵볶음 · 감자재볶음")!="소고기쌀국수 · 지코바치킨 · 잡채말이어묵볶음 · 감자채볶음")return 36;
   if(Kakao.CorrectYoon("중화미빔밥 · 계란후락의 · 짜샤이무짐/김지 · 탕수육/소스")!="중화비빔밥 · 계란후라이 · 짜샤이무침 · 김치 · 탕수육/소스")return 28;
   var d=new DateTime(2026,12,15);if(Slot(d.AddMinutes(449))!=-1||Slot(d.AddMinutes(450))!=0||Slot(d.AddHours(8))!=1||Slot(d.AddHours(9))!=3||Slot(d.AddHours(13))!=11||Slot(d.AddMinutes(990))!=12||Slot(d.AddMinutes(1050))!=13||Slot(d.AddMinutes(1141))!=-1||Slot(d.AddMinutes(781))!=-1)return 21;string s="수집일시 : 12월15일(화) 10:37 <img alt='메뉴 사진'>국/밥 8,000 원";
   if(Feed.Parse(s,d)==null||Feed.Parse(s,d.AddDays(1))!=null||Feed.Parse(s+"샘플",d)!=null||Valid("file:///C:/x"))return 2;
   folder=Path.GetFullPath("work/test");file=Path.Combine(folder,Guid.NewGuid()+".json");
   localFile=Path.GetFullPath("outputs/donto.json");var ui=new Lunch();ui.shops.Add(New("더소울푸드","기존 항목",Kakao.S));ui.Draw();if(ui.cards.Children.Count!=4)return 22;
   var meal=DontoMenu.FromLines(new[]{"12월15일","석식","굴국밥","석박지"},d,"latest",2);
   if(meal==null||meal.dinner!="굴국밥 · 석박지"||HasMeal(meal.menu))return 31;
   var shop=ui.shops.First(Donto);meal.date=Day;
   var casaDate=new DateTime(2026,12,23);
   if(!Kakao.CasaPhotoCaption("12월 24일 수요일 메뉴",casaDate)
      ||Kakao.CasaPhotoCaption("12월 24일 목요일 메뉴",casaDate)
      ||Kakao.CasaPhotoCaption("12월 23일 화요일 메뉴",casaDate.AddDays(2)))return 49;
   if(Kakao.CorrectYoon("목살김지찜 · 한씩잡채 · 게절나물 · 교존지퀸")!="목살김치찜 · 한식잡채 · 계절나물 · 교촌치킨")return 50;
   var onlyDinner=Current(new DailyList{date=Now.Date.AddDays(-1).ToString("yyyy-MM-dd"),tomorrow=new[]{meal}},Now.Date);
   if(FindMenu(shop,onlyDinner.list,Day)!=null||FindMenu(shop,onlyDinner.list,Day,true)!=meal)return 32;
   shop.day=Day;shop.menu="직접 조회";ApplyDaily(shop,onlyDinner,Day);
   if(shop.menu!="직접 조회")return 33;
   ui.evening=true;ui.ShowPublished(onlyDinner,Day);
   if(ui.cards.Children.Count!=1)return 34;
   ui.evening=false;ui.published=null;ui.Draw();
   if(ui.shops.Take(4).Select(Walking).Distinct().Count()!=4||ui.shops.Take(4).Any(x=>!Walking(x).EndsWith(",,SIMPLE_POI/-/walk")||!Valid(Walking(x))))return 26;
   if(Walking(new Shop{route=Walking(ui.shops[2])})!=Walking(ui.shops[2]))return 27;ui.shops[0].day="2000-01-01";ui.shops[0].menu="old";ui.Draw();if(ui.shops[0].menu!=null)return 5;ui.shops[0].star=true;ui.Save();ui.stars=true;ui.Draw();ui.Measure(new Size(430,1100));ui.Arrange(new Rect(0,0,430,1100));
      var restored=new Lunch();
      if(!restored.shops[0].star || ui.cards.Children.Count!=1||restored.shops.Count!=5)return 3;
   restored.shops.RemoveAll(x=>Kakao.Channel(x.feed)==Kakao.Casa);restored.Save();
   if(new Lunch().shops.Any(x=>Kakao.Channel(x.feed)==Kakao.Casa))return 23;
   if(File.Exists("work/ssold.jpg")&&Kakao.NearbyText(File.ReadAllBytes("work/ssold.jpg"),false,d,"")!=null)return 24;
   if(Kakao.NearbyText(new byte[0],true,d,"12월 14일 월요일 메뉴")!=null)return 25;
   var source=new JavaScriptSerializer().Deserialize<Feed>("{\"date\":\"2026-12-15\",\"menu\":\"국밥\"}");
   if(source.menu!="국밥")return 4;
   restored.time.Text="가산디지털단지   ·   당일 식단";restored.Measure(new Size(430,1100));restored.Arrange(new Rect(0,0,430,1100));restored.UpdateLayout();
   var bmp=new RenderTargetBitmap(430,1100,96,96,PixelFormats.Pbgra32);var frame=(Border)restored.Content;restored.Content=null;frame.Measure(new Size(430,1100));frame.Arrange(new Rect(0,0,430,1100));frame.UpdateLayout();bmp.Render(frame);
   var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var fs=File.Create("work/ui.png"))png.Save(fs);
   return 0;
  }
  Lunch window;
  using(var mutex=new System.Threading.Mutex(true,"GasanLunchPersonalWidget",out created)){
   if(!created)return 0;
   try{
    var app=new Application();
    window=new Lunch();
    app.Run(window);
   }catch(Exception e){MessageBox.Show(e.Message,"직딩급식표");return 1;}
  }
  // Release the single-instance mutex before starting the verified executable.
  if(window.restartForUpdate&&!Updates.LaunchCached()){
   MessageBox.Show("새 버전을 열지 못했습니다. 직딩급식표를 다시 실행해 주세요.","직딩급식표 업데이트");
   return 1;
  }
  return 0;
 }
 static bool created;
}
