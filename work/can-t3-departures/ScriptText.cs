using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace PkxDepartures
{
    internal sealed partial class BoardView
    {
        private sealed class ScriptRun
        {
            internal float X, Width;
            internal bool Rtl;
            internal string Family;
            internal RectangleF Ink;
            internal GraphicsPath Outline;
        }
        private sealed class ScriptLayout
        {
            internal ScriptRun[] Runs;
            internal float Width;
        }
        private readonly Dictionary<Tuple<string,Font>,ScriptLayout> scripts = new Dictionary<Tuple<string,Font>,ScriptLayout>();
        private readonly Dictionary<Tuple<string,float>,Font> scriptFonts = new Dictionary<Tuple<string,float>,Font>();

        private static string ScriptFamily(string text)
        {
            foreach(char c in text)
            {
                if(c >= '\u0600' && c <= '\u08ff') return "Tahoma";
                if(c >= '\u0900' && c <= '\u0dff') return "Nirmala UI";
                if((c >= '\u0e00' && c <= '\u0eff') || (c >= '\u1780' && c <= '\u17ff')) return "Leelawadee UI";
                if(c >= '\u1000' && c <= '\u109f') return "Myanmar Text";
                if(c >= '\u10a0' && c <= '\u10ff') return "Segoe UI";
                if(c >= '\u0530' && c <= '\u058f') return "Segoe UI";
                if(c >= '\u1200' && c <= '\u137f') return "Ebrima";
                if((c >= '\uac00' && c <= '\ud7af') || (c >= '\u1100' && c <= '\u11ff')) return "Malgun Gothic";
                if(c >= '\u0400' && c <= '\u052f') return "Segoe UI";
                if(IsChineseGlyph(c))return "SourceHanCNMedium";
            }
            return null;
        }

        private static bool IsChineseGlyph(char c)
        {
            return (c >= '\u2e80' && c <= '\u9fff') || (c >= '\uf900' && c <= '\ufaff') ||
                (c >= '\uff00' && c <= '\uffef');
        }
        private static List<string> FontSegments(string text)
        {
            var result=new List<string>();
            var segments=text.Split(new[]{" / "},StringSplitOptions.None);
            for(int n=0;n<segments.Length*2-1;n++)
            {
                string part=n%2==0?segments[n/2]:" / ";if(part.Length==0)continue;
                string native=ScriptFamily(part);
                if(native!=null && native!="SourceHanCNMedium") { result.Add(part);continue; }
                int start=0;bool chinese=IsChineseGlyph(part[0]);
                for(int i=1;i<part.Length;i++)
                    if(IsChineseGlyph(part[i])!=chinese)
                    { result.Add(part.Substring(start,i-start));start=i;chinese=!chinese; }
                result.Add(part.Substring(start));
            }
            return result;
        }
        private ScriptLayout GetScriptLayout(Graphics g,string text,Font font)
        {
            var key=Tuple.Create(text,font);ScriptLayout layout;
            if(scripts.TryGetValue(key,out layout)) return layout;
            var runs=new List<ScriptRun>();float offset=0;
            foreach(string part in FontSegments(text))
            {
                string family=ScriptFamily(part)??"HelveticaNeue";Font selected;
                var fk=Tuple.Create(family,font.Size);
                if(!scriptFonts.TryGetValue(fk,out selected))scriptFonts[fk]=selected=EmbeddedFont(family,font.Size);
                bool rtl=family=="Tahoma";
                float width;
                using(var path=TrackedOutline(part,selected,rtl,out width))
                {
                    runs.Add(new ScriptRun{X=offset,Width=width,Rtl=rtl,Family=family,Ink=path.GetBounds(),Outline=(GraphicsPath)path.Clone()});
                    offset+=width-CharacterTracking;
                }
            }
            if(runs.Count>0)offset+=CharacterTracking;
            return scripts[key]=new ScriptLayout{Runs=runs.ToArray(),Width=offset};
        }

        private bool DrawScript(Graphics g,string text,Font font,Brush brush,RectangleF cell,float x)
        {
            if(ScriptFamily(text)==null)return false;
            foreach(var run in GetScriptLayout(g,text,font).Runs)
            {
                var state=g.Save();
                g.TranslateTransform(x+run.X,cell.Y+(cell.Height-run.Ink.Height)/2-run.Ink.Y);
                g.SmoothingMode=SmoothingMode.AntiAlias;g.FillPath(brush,run.Outline);g.Restore(state);
            }
            return true;
        }

        private void ClearScripts()
        {
            foreach(var layout in scripts.Values)foreach(var run in layout.Runs)run.Outline.Dispose();
            scripts.Clear();
        }
        private void DisposeScripts()
        {
            ClearScripts();foreach(var font in scriptFonts.Values)font.Dispose();scriptFonts.Clear();
        }
    }
}
