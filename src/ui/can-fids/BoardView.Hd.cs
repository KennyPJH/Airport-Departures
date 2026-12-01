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
 private const float CodeWidth = 162f, TimeX = 173f, TimeWidth = 91f, TimeYOffset = 0f, DestinationX = 280f, GateX = 550f, StatusX = 760f;
 private const float FontSize = 27f;
 private static readonly Color FrameColor = Color.FromArgb(3, 9, 24);
 private static readonly Brush Surface = new SolidBrush(Color.FromArgb(20, 43, 76));
 private static readonly Brush HdBar = new SolidBrush(Color.FromArgb(0, 23, 164));
 private static readonly Brush LogoPlaceholder = new SolidBrush(Color.FromArgb(16, 48, 100));
 private static readonly Brush HdPaper = Brushes.White;
 private static readonly Brush HdWarm = Brushes.White;
 private static readonly Pen Separator = new Pen(Color.FromArgb(139, 217, 246), 1.5f);
 private readonly Font hdLabel = DisplayFont(24f), hdHeaderEnglish = EmbeddedFont("Arial", 23f), small = DisplayFont(18f);
 private void DrawHdHeader(Graphics g) {
  g.FillRectangle(HdBar,0,0,PanelWidth,HeaderHeight);
  DrawHdHeading(g,"航班","Flight",CodeX,CodeX+CodeWidth);
  DrawHdHeading(g,"计划","STD",TimeX,TimeX+TimeWidth);
  DrawHdHeading(g,"终点/经停","To/Via",DestinationX,GateX-5);
  DrawHdHeading(g,"登机口","Gate",GateX+3,GateX+91);
  DrawHdHeading(g,"登机时间","BDT",650,StatusX);
  DrawHdHeading(g,"状态","Status",StatusX+3,PanelWidth-8);
 }
 private void DrawHdHeading(Graphics g,string cn,string en,float x,float next) {
  if(nativeLanguage&&drawingInternational){HeadingLine(g,en,hdHeaderEnglish,x,next,35);return;}
  HeadingLine(g,cn,hdLabel,x,next,16);
  HeadingLine(g,en,hdHeaderEnglish,x,next,54);
 }
 private void HeadingLine(Graphics g,string value,Font font,float x,float next,float y) {
  RectangleF ink=MeasureInk(value,font);var state=g.Save();
  g.TranslateTransform(x+(next-x-ink.Width)/2-ink.X,y);
  g.FillPath(HdPaper,outlines[Tuple.Create(value,font)]);g.Restore(state);
 }
 private static Font EmbeddedFont(string family, float size, GraphicsUnit unit = GraphicsUnit.Pixel)
 {
  return BundledDisplayFonts.Create(typeof(BoardView).Assembly, family, size, unit);
 }
 internal static Font DisplayFont(float size, GraphicsUnit unit = GraphicsUnit.Pixel)
 {
  return EmbeddedFont("SourceHanCNMedium", size, unit);
 }
 private void DrawCanSeparators(Graphics g) {
  using(var cyan=new Pen(Color.FromArgb(0,212,255),3f)) {
   g.DrawLine(cyan,0,HeaderHeight,PanelWidth,HeaderHeight);
   g.DrawLine(cyan,0,PanelHeight-FooterHeight,PanelWidth,PanelHeight-FooterHeight);
  }
  for(int i=1;i<VisibleRows;i++)g.DrawLine(Separator,0,HeaderHeight+i*RowHeight,PanelWidth,HeaderHeight+i*RowHeight);
 }
 private void DrawCanLineOverlay(Graphics g) {
  int count=Math.Max(1,panels.Count), columns=PanelColumns(count), rows=PanelRows(count);
  float width=PanelWidth*columns+PanelGap*(columns-1), height=PanelHeight*rows+PanelGap*(rows-1);
  float inset=fullScreen?0:8;float scale=Math.Min((Width-inset)/width,(Height-inset)/height);
  float left=(Width-width*scale)/2,firstTop=(Height-height*scale)/2;
  var state=g.Save();g.ResetTransform();g.CompositingMode=CompositingMode.SourceCopy;
  g.SmoothingMode=SmoothingMode.None;g.PixelOffsetMode=PixelOffsetMode.None;
  using(var cyan=new SolidBrush(Color.FromArgb(0,212,255)))for(int i=0;i<count;i++) {
   float panelLeft=left+(i%columns)*(PanelWidth+PanelGap)*scale;
   float top=firstTop+(i/columns)*(PanelHeight+PanelGap)*scale;
   int x=(int)Math.Round(panelLeft),right=(int)Math.Round(panelLeft+PanelWidth*scale);
   for(int row=1;row<VisibleRows;row++) {
    int y=(int)Math.Round(top+(HeaderHeight+row*RowHeight)*scale);
    g.FillRectangle(Brushes.White,x,y,right-x,1);
   }
   g.FillRectangle(cyan,x,(int)Math.Round(top+HeaderHeight*scale),right-x,2);
   g.FillRectangle(cyan,x,(int)Math.Round(top+(PanelHeight-FooterHeight)*scale),right-x,2);
  }
  g.Restore(state);
 }
 internal Func<DateTime> SourceClock { get; set; }
 private void DrawHdClock(Graphics g) { }
 private void DrawHdFooter(Graphics g,List<BoardRow> rows,int index,bool international,bool showClock) {
  float y=PanelHeight-FooterHeight;
  g.FillRectangle(Surface,0,y,PanelWidth,FooterHeight);
  g.FillRectangle(HdBar,PanelWidth-82,y,82,FooterHeight);
  string range="";
  if(rows!=null) {
   var flights=rows.FindAll(r=>r.Flight!=null&&!r.DelayDetail);
   if(flights.Count>0)range=flights[0].Flight.Scheduled.ToString("MM-dd HH:mm")+" — "+flights[flights.Count-1].Flight.Scheduled.ToString("MM-dd HH:mm");
  }
  DrawText(g,"本屏显示航班计划出发时间段：",small,HdPaper,new RectangleF(10,y+12,440,24));
  DrawText(g,range,small,HdPaper,new RectangleF(10,y+37,440,24));
  DrawText(g,"This screen shows the departure time of flights",small,HdPaper,new RectangleF(10,y+67,470,25));
  using(var blue=new SolidBrush(Color.FromArgb(0,204,255))) {
   DateTime now=SourceClock == null ? AirportFeed.BeijingTime() : SourceClock();
   DrawText(g,now.ToString("yyyy-MM-dd"),hdHeaderEnglish,blue,new RectangleF(500,y+24,185,28),true);
   DrawText(g,now.ToString("HH:mm"),hdHeaderEnglish,blue,new RectangleF(500,y+54,185,28),true);
  }
  DrawText(g,index<pageLabels.Count?pageLabels[index]:"",hdHeaderEnglish,HdPaper,new RectangleF(PanelWidth-82,y,82,FooterHeight),true);
  if(offline.Length>0)DrawText(g,offline,small,Brushes.Orange,new RectangleF(10,y,480,22));
 }
 private void DrawCanGateAndStatus(Graphics g,Departure f,float y,bool en,long start) {
  if(!string.IsNullOrWhiteSpace(f.Gate)&&f.Gate.Trim()!="待定") {
   var box=new RectangleF(GateX+3,y+14,88,RowHeight-28);
   using(var shape=DisplayDrawing.Rounded(box,10))g.FillPath(Brushes.Azure,shape);
   DrawText(g,f.Gate,arial,Brushes.SlateGray,box,true);
  }
  DrawText(g,f.BoardingTime,arial,TextColor,new RectangleF(650,y,110,RowHeight),true);
  string value=en?f.EnglishStatus:f.Status;
  if(nativeLanguage&&f.International)value=DestinationLanguages.TranslateStatus(f.Status,f.Locale,f.EnglishStatus);
  if(string.IsNullOrEmpty(value))return;
  var cell=new RectangleF(StatusX+3,y+13,PanelWidth-StatusX-8,RowHeight-26);
  Color color=Color.Transparent;
  string status=f.Status;
  if(status.Contains("取消"))color=Color.FromArgb(221,25,37);
  else if(status.Contains("延误")||status.Contains("催促"))color=Color.FromArgb(255,211,0);
  else if(status=="登机"||status.Contains("正在登机"))color=Color.FromArgb(0,238,10);
  else if(status.Contains("值机"))color=Color.FromArgb(0,181,243);
  if(color!=Color.Transparent) {
   using(var path=new GraphicsPath()) {
    float r=8;path.AddArc(cell.X,cell.Y,r,r,180,90);path.AddArc(cell.Right-r,cell.Y,r,r,270,90);path.AddArc(cell.Right-r,cell.Bottom-r,r,r,0,90);path.AddArc(cell.X,cell.Bottom-r,r,r,90,90);path.CloseFigure();
    using(var brush=new LinearGradientBrush(cell,color,ControlPaintLight(color),90f))g.FillPath(brush,path);
   }
  }
  var textCell=new RectangleF(cell.X+5,cell.Y,cell.Width-10,cell.Height);
  DrawText(g,value,yahei,status.Contains("催促")?Brushes.Black:color==Color.FromArgb(0,238,10)?Brushes.DarkGreen:TextColor,textCell,true,start);
 }
 private static Color ControlPaintLight(Color c){return Color.FromArgb(Math.Min(255,c.R+25),Math.Min(255,c.G+25),Math.Min(255,c.B+25));}
 private void DisposeHdFonts(){hdLabel.Dispose();hdHeaderEnglish.Dispose();small.Dispose();}
}
}
#endif
