using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
namespace PkxDepartures {
 internal sealed partial class BoardView {
  // Word's condensed 0.5 pt, in this board's 96-DPI logical pixel coordinates.
  internal const float CharacterTracking = 0.5f * 96f / 72f;
  private sealed class GlyphShape { internal GraphicsPath Path; internal float Advance; }
  private readonly Dictionary<Tuple<string,Font>,GlyphShape> glyphShapes = new Dictionary<Tuple<string,Font>,GlyphShape>();
  private GlyphShape Glyph(string value,Font font) {
   var key=Tuple.Create(value,font);GlyphShape shape;
   if(glyphShapes.TryGetValue(key,out shape))return shape;
   var path=new GraphicsPath();
   using(var aligned=(StringFormat)format.Clone())
   using(var advance=new GraphicsPath())
   using(var marker=new GraphicsPath()) {
    aligned.LineAlignment=StringAlignment.Near;
    path.AddString(value,font.FontFamily,(int)font.Style,font.Size,PointF.Empty,aligned);
    advance.AddString(value+"|",font.FontFamily,(int)font.Style,font.Size,PointF.Empty,aligned);
    marker.AddString("|",font.FontFamily,(int)font.Style,font.Size,PointF.Empty,aligned);
    shape=new GlyphShape {Path=path,Advance=advance.GetBounds().Right-marker.GetBounds().Right};
   }
   glyphShapes[key]=shape;return shape;
  }
  private static bool NeedsJoinedShaping(string value) {
   foreach(char c in value)if((c>='\u0590'&&c<='\u0eff')||(c>='\u1000'&&c<='\u109f')||(c>='\u1780'&&c<='\u17ff'))return true;
   return false;
  }
  private GraphicsPath TrackedOutline(string value,Font font,bool rtl,out float advance) {
   var result=new GraphicsPath();int[] elements=StringInfo.ParseCombiningCharacters(value);
   if(NeedsJoinedShaping(value)) {
    using(var aligned=(StringFormat)format.Clone()) {
     aligned.LineAlignment=StringAlignment.Near;
     if(rtl)aligned.FormatFlags|=StringFormatFlags.DirectionRightToLeft;
     result.AddString(value,font.FontFamily,(int)font.Style,font.Size,PointF.Empty,aligned);
    }
    RectangleF ink=result.GetBounds();float width=Math.Max(0,ink.Width-CharacterTracking*Math.Max(0,elements.Length-1));
    if(ink.Width>0)using(var matrix=new Matrix(width/ink.Width,0,0,1,-ink.X*width/ink.Width,0))result.Transform(matrix);
    advance=width;return result;
   }
   float x=0;
   for(int i=0;i<elements.Length;i++) {
    string part=value.Substring(elements[i],(i+1<elements.Length?elements[i+1]:value.Length)-elements[i]);
    GlyphShape glyph=Glyph(part,font);
    if(glyph.Path.PointCount>0)using(var path=(GraphicsPath)glyph.Path.Clone())using(var move=new Matrix()) {
     move.Translate(x,0);path.Transform(move);result.AddPath(path,false);
    }
    x+=glyph.Advance;if(i+1<elements.Length)x-=CharacterTracking;
   }
   advance=Math.Max(0,x);return result;
  }
  private void ClearGlyphs() {foreach(var glyph in glyphShapes.Values)glyph.Path.Dispose();glyphShapes.Clear();}
 }
}
