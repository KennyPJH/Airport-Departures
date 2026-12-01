using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
namespace PkxDepartures
{
    internal sealed class StableOptionsButton : ToolStripDropDownButton
    {
        internal Size ReservedSize;
        internal StableOptionsButton(string text):base(text) { }
        public override Size GetPreferredSize(Size constraintSize)
        {
            Size size=base.GetPreferredSize(constraintSize);
            return ReservedSize.Width>0 ? ReservedSize : size;
        }
    }

    // Respect both requested typefaces in bilingual menu and status captions.
    internal sealed class BoardMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Font chinese,latin;
        internal BoardMenuRenderer(Font chinese,Font latin){this.chinese=chinese;this.latin=latin;}
        private static bool Chinese(char c){return (c>='\u2e80'&&c<='\u9fff')||(c>='\uf900'&&c<='\ufaff')||(c>='\uff00'&&c<='\uffef');}
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            string text=e.Text;if(string.IsNullOrEmpty(text))return;
            const TextFormatFlags flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
            var parts=new List<string>();var chars=StringInfo.GetTextElementEnumerator(text);
            while(chars.MoveNext())parts.Add((string)chars.Current);
            var widths=new List<int>();float total=0;
            float tracking=BoardView.CharacterTracking*e.Graphics.DpiX/96f;
            foreach(string part in parts){Font f=Chinese(part[0])?chinese:latin;int w=TextRenderer.MeasureText(e.Graphics,part,f,Size.Empty,flags).Width;widths.Add(w);total+=w;}
            total-=Math.Max(0,parts.Count-1)*tracking;
            float x=e.TextRectangle.Left;
            if((e.TextFormat&TextFormatFlags.Right)!=0)x=e.TextRectangle.Right-total;
            else if((e.TextFormat&TextFormatFlags.HorizontalCenter)!=0)x+=(e.TextRectangle.Width-total)/2;
            var saved=e.Graphics.Save();e.Graphics.SetClip(e.TextRectangle,System.Drawing.Drawing2D.CombineMode.Intersect);
            for(int i=0;i<parts.Count;i++)
            {
                Font f=Chinese(parts[i][0])?chinese:latin;
                TextRenderer.DrawText(e.Graphics,parts[i],f,new Rectangle((int)Math.Round(x),e.TextRectangle.Top,widths[i],e.TextRectangle.Height),e.TextColor,flags|TextFormatFlags.VerticalCenter|TextFormatFlags.PreserveGraphicsClipping);
                x+=widths[i]-tracking;
            }
            e.Graphics.Restore(saved);
        }
    }
}
