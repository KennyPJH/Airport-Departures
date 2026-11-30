#if PKX_HD
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
namespace PkxDepartures {
internal sealed partial class BoardView {
 internal const int HdRowsPerPanel = DepartureBoard.RowsPerPage;
 internal const int HdClockRows = HdRowsPerPanel;
 private const int VisibleRows = HdRowsPerPanel;
 private const float PanelWidth = StandardPanelWidth, HeaderHeight = StandardHeaderHeight, FooterHeight = StandardFooterHeight;
 private const float PanelHeight = StandardPanelHeight, PanelGap = StandardPanelGap;
 private const float CodeWidth = 248f, TimeX = 266f, TimeWidth = 110f, TimeYOffset = 0f, DestinationX = 408f, GateX = 630f, StatusX = 770f;
 private const float FontSize = 40f;
 private static readonly Color FrameColor = Color.FromArgb(3, 9, 24);
 private static readonly Brush Surface = new SolidBrush(Color.FromArgb(18, 48, 102));
 private static readonly Brush HdBar = new SolidBrush(Color.FromArgb(23, 46, 145));
 private static readonly Brush LogoPlaceholder = new SolidBrush(Color.FromArgb(16, 48, 100));
 private static readonly Brush HdPaper = Brushes.White;
 private static readonly Brush HdWarm = Brushes.White;
 private static readonly Brush DelayedText = new SolidBrush(Color.FromArgb(237, 243, 138));
 private static readonly Brush BoardingText = new SolidBrush(Color.FromArgb(47, 242, 125));
 private static readonly Brush LastCallText = new SolidBrush(Color.FromArgb(246, 160, 112));
 private readonly Font hdLabel = EmbeddedFont("SourceHanCNMedium",26f),
  hdHeaderEnglish = EmbeddedFont("HelveticaNeue",20f),
  small = DisplayFont(14f), smallEnglish = EmbeddedFont("HelveticaNeue",14f),
  hotlineChinese = EmbeddedFont("SourceHanCNMedium",12f),
  hotlineEnglish = EmbeddedFont("HelveticaNeue",10f), hotlineNumber = EmbeddedFont("HelveticaNeue",22f), pageNumber = EmbeddedFont("HelveticaNeue",20f);
 private void DrawHdHeader(Graphics g) {
  g.FillRectangle(HdBar,0,0,PanelWidth,HeaderHeight);
  DrawHdHeading(g,"航班","FLIGHT",0,256);
  DrawHdHeading(g,"计划","SCHED",TimeX,TimeX+TimeWidth);
  DrawHdHeading(g,"目的/经停","TO / VIA",DestinationX,GateX-DestinationRightGap);
  DrawHdHeading(g,"登机口","GATE",GateX,GateX+120);
  DrawHdHeading(g,"状态","STATUS",StatusX,PanelWidth-8);
 }
 private void DrawHdHeading(Graphics g,string cn,string en,float x,float next) {
  if(nativeLanguage&&drawingInternational){HeadingLine(g,en,hdHeaderEnglish,x,next,32);return;}
  HeadingLine(g,cn,hdLabel,x,next,16);
  HeadingLine(g,en,hdHeaderEnglish,x,next,53);
 }
 private void HeadingLine(Graphics g,string value,Font font,float x,float next,float y) {
  RectangleF ink=MeasureInk(value,font);var state=g.Save();
  g.TranslateTransform(x+(next-x-ink.Width)/2-ink.X,y);
  g.FillPath(HdPaper,outlines[Tuple.Create(value,font)]);g.Restore(state);
 }
 private static GraphicsPath Rounded(RectangleF cell,float r) {
  var p=new GraphicsPath();p.AddArc(cell.X,cell.Y,r,r,180,90);p.AddArc(cell.Right-r,cell.Y,r,r,270,90);p.AddArc(cell.Right-r,cell.Bottom-r,r,r,0,90);p.AddArc(cell.X,cell.Bottom-r,r,r,90,90);p.CloseFigure();return p;
 }
 private void DrawCanLineOverlay(Graphics g) {
  int count=Math.Max(1,panels.Count);float width=PanelWidth*count+PanelGap*(count-1);
  float inset=fullScreen?0:8;float scale=Math.Min((Width-inset)/width,(Height-inset)/PanelHeight);
  float left=(Width-width*scale)/2,top=(Height-PanelHeight*scale)/2;
  var state=g.Save();g.ResetTransform();g.CompositingMode=CompositingMode.SourceCopy;
  g.SmoothingMode=SmoothingMode.None;g.PixelOffsetMode=PixelOffsetMode.None;
  using(var headerRule=new SolidBrush(Color.FromArgb(244,240,194)))
  using(var rowRule=new SolidBrush(Color.FromArgb(176,195,216)))for(int i=0;i<count;i++) {
   int x=(int)Math.Round(left+i*(PanelWidth+PanelGap)*scale),right=(int)Math.Round(left+(i*(PanelWidth+PanelGap)+PanelWidth)*scale);
   for(int row=1;row<VisibleRows;row++) {
    int y=(int)Math.Round(top+(HeaderHeight+row*RowHeight)*scale);
    g.FillRectangle(rowRule,x,y,right-x,1);
   }
   g.FillRectangle(headerRule,x,(int)Math.Round(top+HeaderHeight*scale),right-x,2);
   g.FillRectangle(rowRule,x,(int)Math.Round(top+(PanelHeight-FooterHeight)*scale),right-x,1);
  }
  g.Restore(state);
 }
 private void DrawHdClock(Graphics g) { }
 private void DrawHdFooter(Graphics g,List<BoardRow> rows,int index,bool international,bool showClock) {
  float y=PanelHeight-FooterHeight;
  g.FillRectangle(HdBar,0,y,PanelWidth,FooterHeight);
  string range="";
  if(rows!=null) {
   var flights=rows.FindAll(r=>r.Flight!=null);
   if(flights.Count>0) {
    bool crossDate=flights[0].Flight.Scheduled.Date!=flights[flights.Count-1].Flight.Scheduled.Date;
    string dateFormat=crossDate?"MM-dd HH:mm":"HH:mm";
    range=flights[0].Flight.Scheduled.ToString(dateFormat)+"–"+flights[flights.Count-1].Flight.Scheduled.ToString(dateFormat);
   }
  }
  bool en=english&&(!nativeLanguage||international);
  string label=en?"Flight schedule period: ":"本屏显示航班计划出发时间段：";
  DrawText(g,label+range,en?smallEnglish:small,HdPaper,new RectangleF(12,y+9,520,35));
  DrawText(g,"白云机场服务热线",hotlineChinese,HdPaper,new RectangleF(PanelWidth-370,y+11,128,15),true);
  DrawText(g,"Customer Service Hotline",hotlineEnglish,HdPaper,new RectangleF(PanelWidth-370,y+28,128,13),true);
  DrawText(g,"020-96158",hotlineNumber,HdPaper,new RectangleF(PanelWidth-232,y+9,148,35),true);
  DrawText(g,index<pageLabels.Count?pageLabels[index]:"",pageNumber,HdPaper,new RectangleF(PanelWidth-70,y+9,64,35),true);
  if(offline.Length>0)DrawText(g,offline,small,Brushes.Orange,new RectangleF(12,y+35,520,18));
 }
 private static Brush RowTextColor(Departure f) {
  if(f.Delayed)return DelayedText;
  if(f.Status=="登机"||f.Status.Contains("正在登机"))return BoardingText;
  if(f.Status.Contains("催促")||f.Status.Contains("立即登机"))return LastCallText;
  return TextColor;
 }
 private void DrawCanGateAndStatus(Graphics g,Departure f,float y,bool en,long start) {
  if(!string.IsNullOrWhiteSpace(f.Gate)&&f.Gate.Trim()!="待定") {
   var box=new RectangleF(GateX,y+11,120,RowHeight-22);
   using(var shape=Rounded(box,20)) {
    using(var fill=new SolidBrush(Color.FromArgb(65,151,210)))g.FillPath(fill,shape);
    // The T3 gate tile has a flat blue fill without an outline.
   }
   DrawText(g,f.Gate,arial,Brushes.White,new RectangleF(box.X+8,box.Y,box.Width-16,box.Height),true,start);
  }
  string value=AirportFeed.DisplayStatus(f,en);
  if(nativeLanguage&&f.International)value=DestinationLanguages.TranslateStatus(f.Status,f.Locale,f.EnglishStatus);
  if(string.IsNullOrEmpty(value))return;
  var cell=new RectangleF(StatusX,y+11,PanelWidth-StatusX-6,RowHeight-22);
  Color color=Color.Transparent;
  string status=f.Status;
  if(status.Contains("取消"))color=Color.FromArgb(237,86,98);
  else if(f.Delayed)color=Color.FromArgb(208,216,64);
  else if(status.Contains("催促")||status.Contains("立即登机"))color=Color.FromArgb(208,138,46);
  else if(status=="登机"||status.Contains("正在登机"))color=Color.FromArgb(42,200,94);
  if(color!=Color.Transparent) {
   using(var path=Rounded(cell,20))
   using(var brush=new LinearGradientBrush(cell,color,ControlPaintLight(color),90f))g.FillPath(brush,path);
   using(var path=Rounded(cell,20))using(var pen=new Pen(ControlPaintLight(color),1.4f))g.DrawPath(pen,path);
  }
  var textCell=new RectangleF(cell.X+6,cell.Y,cell.Width-12,cell.Height);
  DrawText(g,value,TextFont(value),f.Delayed?Brushes.Black:TextColor,textCell,true,start);
 }
 private static Color ControlPaintLight(Color c){return Color.FromArgb(Math.Min(255,c.R+25),Math.Min(255,c.G+25),Math.Min(255,c.B+25));}
 private void DisposeHdFonts(){hdLabel.Dispose();hdHeaderEnglish.Dispose();small.Dispose();smallEnglish.Dispose();hotlineChinese.Dispose();hotlineEnglish.Dispose();hotlineNumber.Dispose();pageNumber.Dispose();}
}
}
#endif
