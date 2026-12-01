using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
namespace PkxDepartures {
 internal static class QualityCheck {
  private static float Layout(string field) {
   return (float)typeof(BoardView).GetField(field,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetRawConstantValue();
  }
  private static void CheckLines(Bitmap image,int count) {
   float pw=Layout("PanelWidth"),ph=Layout("PanelHeight"),gap=Layout("PanelGap"),header=Layout("HeaderHeight"),rowHeight=Layout("RowHeight");
   float width=count*pw+(count-1)*gap,scale=Math.Min(image.Width/width,image.Height/ph);
   float left=(image.Width-width*scale)/2,top=(image.Height-ph*scale)/2;
   for(int panel=0;panel<count;panel++)for(int row=1;row<DepartureBoard.RowsPerPage;row++) {
    int x=(int)Math.Round(left+panel*(pw+gap)*scale),right=(int)Math.Round(left+(panel*(pw+gap)+pw)*scale),y=(int)Math.Round(top+(header+row*rowHeight)*scale);
    for(;x<right;x++)if(image.GetPixel(x,y).ToArgb()!=Color.White.ToArgb())throw new Exception("Incomplete separator at "+x+","+y);
   }
  }
  private static void CheckLayout(BoardView board,List<Departure> flights) {
   if(DepartureBoard.RowsPerPage!=20||Layout("RowHeight")>=73.125f)throw new Exception("Row density did not increase");
   if(Math.Abs(BoardView.AspectForPanels(3)-16f/9f)>.00001f)throw new Exception("Three-panel aspect ratio is not 16:9");
   var field=typeof(BoardView).GetField("yahei",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
   var font=(Font)field.GetValue(board);
   var measure=typeof(BoardView).GetMethod("MeasureInk",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
   float maximum=0;string longest="";
   foreach(var code in flights.SelectMany(f=>f.Codes)) {
    var bounds=(RectangleF)measure.Invoke(board,new object[]{code.Number,font});
    if(bounds.Width>maximum){maximum=bounds.Width;longest=code.Number;}
   }
   float numberLeft=Layout("CodeX")+Layout("CodeTextInset"),available=Layout("CodeWidth")-Layout("CodeTextInset");
   if(maximum+2>available)throw new Exception("Flight number clipped: "+longest);
   float timeInk=((RectangleF)measure.Invoke(board,new object[]{"23:59",font})).Width+2;
   float timeLeft=Layout("TimeX")+(Layout("TimeWidth")-timeInk)/2;
   if(timeLeft-numberLeft-maximum<10)throw new Exception("Flight/time gap too small");
   if(Layout("DestinationX")-Layout("TimeX")-Layout("TimeWidth")<16)throw new Exception("Time/destination gap did not increase");
   Console.WriteLine("Rows per panel: "+DepartureBoard.RowsPerPage+"; logical row height: "+Layout("RowHeight").ToString("F2")+"; longest flight: "+longest+" fits with flight/time ink gap "+(timeLeft-numberLeft-maximum).ToString("F2"));
  }
  private static void CheckFullScreen(Bitmap image) {
   foreach(var point in new[]{new Point(0,0),new Point(image.Width-1,0),new Point(0,image.Height-1),new Point(image.Width-1,image.Height-1)})
    if(image.GetPixel(point.X,point.Y).ToArgb()==Color.FromArgb(3,9,24).ToArgb())throw new Exception("Fullscreen letterbox at "+point);
  }
  [STAThread]private static void Main(string[] args) {
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   using(var feed=new AirportFeed()) {
    var rows=feed.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
    Console.WriteLine("Official T2 passenger flights: "+rows.Count+"; domestic="+rows.Count(r=>!r.International)+"; international/regional="+rows.Count(r=>r.International));
    if(rows.Count<30||rows.Any(r=>string.IsNullOrWhiteSpace(r.Destination)||string.IsNullOrWhiteSpace(r.EnglishDestination)))throw new Exception("Flight coverage check failed");
    foreach(var r in rows.Where(r=>r.Destination.Contains("成都")).Take(4))Console.WriteLine(r.Codes[0].Number+" "+r.Destination+" / "+r.EnglishDestination);
    var name=typeof(AirportFeed).GetMethod("Name",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
    foreach(var pair in new Dictionary<string,string[]>{{"NBO",new[]{"内罗毕","Nairobi"}},{"ZNZ",new[]{"桑给巴尔","Zanzibar"}},{"KJA",new[]{"克拉斯诺亚尔斯克","Krasnoyarsk"}},{"CXR",new[]{"芽庄","Nha Trang"}}})
     for(int i=0;i<2;i++)if((string)name.Invoke(feed,new object[]{pair.Key,"错误","错误",i==1})!=pair.Value[i])throw new Exception("Destination correction failed: "+pair.Key);
    foreach(var code in rows.SelectMany(r=>r.Codes).Select(c=>c.Airline).Distinct())
     using(var symbol=AirportBoards.RuntimeAssets.Open(typeof(BoardView).Assembly, "Can.Symbol."+code+".png"))if(symbol==null)throw new Exception("Missing operating/share symbol: "+code);
    foreach(string resource in AirportBoards.RuntimeAssets.Names(typeof(BoardView).Assembly).Where(s=>s.StartsWith("Can.Symbol.")))
     using(var stream=AirportBoards.RuntimeAssets.Open(typeof(BoardView).Assembly, resource))using(var logo=new Bitmap(stream)) {
      if(logo.Width!=128||logo.Height!=128)throw new Exception("Logo canvas is not uniform: "+resource);
      if((resource.EndsWith("CZ.png")||resource.EndsWith("QF.png"))&&logo.GetPixel(0,0).A!=0)throw new Exception("Tail background should be transparent");
      if(resource.EndsWith("VN.png")&&logo.GetPixel(0,0).ToArgb()!=ColorTranslator.FromHtml("#005e80").ToArgb())throw new Exception("VN brand background missing");
      if(resource.EndsWith("QR.png")&&logo.GetPixel(0,0).ToArgb()!=ColorTranslator.FromHtml("#662046").ToArgb())throw new Exception("QR brand background missing");
      if(resource.EndsWith("KQ.png")&&logo.GetPixel(0,0).ToArgb()!=ColorTranslator.FromHtml("#ed1c24").ToArgb())throw new Exception("KQ brand background missing");
     }
    var pages=DepartureBoard.Pages(rows,AirportFeed.BeijingTime(),3,true);
    if(pages.Count==0)throw new Exception("Missing international pages");
    var panels=new List<List<BoardRow>>();var labels=new List<string>();
    for(int i=0;i<3;i++){panels.Add(pages[i%pages.Count]);labels.Add((i+1)+"/"+pages.Count);}
    using(var b=new BoardView()) {
     b.Size=new Size(1920,1080);b.CreateControl();CheckLayout(b,rows);
     b.ShowPages(panels,labels,Traffic.International,false,true,false,"","",BoardView.AnimationTime,b);
     using(var bitmap=new Bitmap(b.Width,b.Height)){b.DrawToBitmap(bitmap,new Rectangle(Point.Empty,b.Size));CheckLines(bitmap,3);CheckFullScreen(bitmap);bitmap.Save(args[0]);}
     b.ShowPages(panels,labels,Traffic.International,true,true,false,"","",BoardView.AnimationTime,b);
     Thread.Sleep(700);
     Application.DoEvents();
     using(var bitmap=new Bitmap(b.Width,b.Height)){b.DrawToBitmap(bitmap,new Rectangle(Point.Empty,b.Size));CheckLines(bitmap,3);CheckFullScreen(bitmap);bitmap.Save(args[1]);}
     var watch=System.Diagnostics.Stopwatch.StartNew();
     using(var bitmap=new Bitmap(b.Width,b.Height))for(int i=0;i<60;i++){b.TickSaver(BoardView.AnimationTime);b.DrawToBitmap(bitmap,new Rectangle(Point.Empty,b.Size));}
     Console.WriteLine("Cached full-size render average ms: "+(watch.Elapsed.TotalMilliseconds/60).ToString("F2"));
     b.ShowPages(panels,labels,Traffic.International,false,true,true,"","",BoardView.AnimationTime,b);
     b.PrepareSaverSlide();b.StartSaverSlide(BoardView.AnimationTime);
     Thread.Sleep(250);
     using(var bitmap=new Bitmap(b.Width,b.Height)){b.DrawToBitmap(bitmap,new Rectangle(Point.Empty,b.Size));CheckLines(bitmap,3);bitmap.Save(System.IO.Path.ChangeExtension(args[0],"transition.png"));}
     Console.WriteLine("All separator pixels remained opaque white across all three panels in Chinese, English and mid-transition frames.");
    }
    using(var window=new DepartureWindow(true, false, false)) {
     var type=typeof(DepartureWindow);var field=type.GetField("english",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
     var key=type.GetMethod("ProcessCmdKey",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
     var message=Message.Create(IntPtr.Zero,0,IntPtr.Zero,IntPtr.Zero);
     key.Invoke(window,new object[]{message,Keys.E});if(!(bool)field.GetValue(window))throw new Exception("E key failed to select English");
     key.Invoke(window,new object[]{message,Keys.E});if((bool)field.GetValue(window))throw new Exception("E key failed to select Chinese");
    }
    float progress;
    if(BoardView.CodeAt(0,2,out progress)!=0 || BoardView.CodeAt(5000,2,out progress)!=0 || BoardView.CodeAt(5360,2,out progress)!=1 || BoardView.CodeAt(6720,2,out progress)!=0)throw new Exception("Codeshare timing failed");
    Console.WriteLine("Chinese/English render passed; resources loaded; live feed and codeshare timing passed.");
   }
  }
 }
}
