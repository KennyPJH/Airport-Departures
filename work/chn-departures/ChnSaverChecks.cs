using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
namespace ChnDepartures
{
    internal static class ChnSaverChecks
    {
        static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        internal static void Run(string output)
        {
            Check(ChnScreenSaver.Order.SequenceEqual(new[]{"PEK-T3-D","PEK-T3-I","PEK-T2-D","PEK-T2-I","PKX-D","PKX-I","CAN-T2-D","CAN-T2-I","CAN-T3-D","CAN-T3-I","XMN-T3-D","XMN-T3-I","XMN-T4-D","HKG-T1-I"}),"Saver order");
            foreach(int pages in new[]{1,2,3})foreach(int languages in new[]{2,3})
            {
                var tracker=new RoundTracker();Check(!tracker.Observe(null),"Loading counted as round");
                for(int p=0;p<pages;p++)for(int lang=0;lang<languages;lang++)Check(!tracker.Observe(p+"|"+lang),"Premature cycle completion");
                Check(tracker.Observe("0|0"),"Round did not complete");
            }
            foreach(var size in new[]{new Size(1920,1080),new Size(2560,1440),new Size(1080,1920),new Size(1366,768)})
            {var r=SaverSurface.Fit(size,new Size(1920,1080));Check(r.X>=0&&r.Y>=0&&r.Right<=size.Width&&r.Bottom<=size.Height,"Screen cropping");Check(Math.Abs(r.Width/(float)r.Height-16f/9)<0.01,"Screen stretch");}
            using(var host=new Form{Opacity=0,ClientSize=new Size(640,360),ShowInTaskbar=false})
            {
                host.Show();
                File.WriteAllText(Path.Combine(output,"saver-progress.txt"),"Creating session\r\n");
                var session=new SaverSession(host.Handle,true);
                Application.DoEvents();
                File.AppendAllText(Path.Combine(output,"saver-progress.txt"),"Created session\r\n");
                try
                {
                    for(int i=0;i<14;i++)
                    {
                        File.AppendAllText(Path.Combine(output,"saver-progress.txt"),"Selection "+i+"\r\n");
                        session.Tick();
                        File.AppendAllText(Path.Combine(output,"saver-progress.txt"),"Painted "+i+"\r\n");
                        var window=(MainWindow)AirportModule.Get(session,"source");
                        Check(window.Selection.Id==ChnScreenSaver.Order[i],"Actual saver order mismatch");
                        if(i>=10&&i<=12)Check(!(bool)AirportModule.Get(window.Module.Board,"Portrait"),"XMN is not landscape");
                        if(i==0)((Bitmap)AirportModule.Get(session,"frame")).Save(Path.Combine(output,"saver-preview.png"));
                        session.Advance();
                        File.AppendAllText(Path.Combine(output,"saver-progress.txt"),"Advanced "+i+"\r\n");
                        Application.DoEvents();
                    }
                }
                finally{session.ExitThread();session.Dispose();}
                host.Close();
            }
            using(var old=new Bitmap(320,180))using(var current=new Bitmap(320,180))using(var image=new Bitmap(320,180))
            using(var a=Graphics.FromImage(old))using(var b=Graphics.FromImage(current))
            using(var surface=new SaverSurface(IntPtr.Zero){ClientSize=new Size(320,180),Frame=current,Outgoing=old,Progress=0.5f})
            {a.Clear(Color.Red);b.Clear(Color.Blue);surface.DrawToBitmap(image,new Rectangle(0,0,320,180));Check(image.GetPixel(160,20).R>200&&image.GetPixel(160,160).B>200,"Upward airport animation");image.Save(Path.Combine(output,"saver-airport-transition.png"));}
            File.WriteAllText(Path.Combine(output,"saver-result.txt"),"PASS: 14-item exact order; complete 2/3-language page rounds; preview-host 14 switches and wrap; XMN landscape; 4 screen aspect ratios; upward airport transition.\r\n");
        }
    }
}
