using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using AirportBoards;
using PkxDepartures;

namespace ChnDepartures
{
    internal static class AirlineLogoCatalog
    {
        internal const string ItamiPrefix = "Itami.Plate.";

        internal static Bitmap ItamiPlate(ItamiBoard board, string code)
        {
            var image = new Bitmap(176, 38);
            using (var drawing = Graphics.FromImage(image))
            {
                drawing.InterpolationMode = InterpolationMode.HighQualityBicubic;
                drawing.TranslateTransform(-113, -15);
                board.PaintAirline(drawing, code, 0);
            }
            return image;
        }

        internal static void Write(string output, ItamiBoard board, string[] codes, string[] plates)
        {
            using (var file = new StreamWriter(Path.Combine(output, "airline-logo-catalog.html"), false, new UTF8Encoding(false)))
            using (var labelStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Chn.LogoCatalog.Labels"))
            using (var reader = new StreamReader(labelStream))
            using (var pvgReader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Chn.LogoCatalog.Pvg")))
            using (var allianceReader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Chn.LogoCatalog.Alliances")))
            {
                var labels = reader.ReadToEnd().Split('\n').Select(line => line.TrimEnd('\r').Split('\t'))
                    .Where(parts => parts.Length >= 2 && !parts[0].StartsWith("#"))
                    .ToDictionary(parts => parts[0], parts => string.Join(" / ", parts.Skip(1)));
                var pvg = pvgReader.ReadToEnd().Split('\n').Select(line => line.TrimEnd('\r').Split('\t'))
                    .Where(parts => parts.Length == 4 && !parts[0].StartsWith("#"))
                    .ToDictionary(parts => parts[0]);
                var alliances = allianceReader.ReadToEnd().Split('\n').Select(line => line.TrimEnd('\r').Split('\t'))
                    .Where(parts => parts.Length == 4 && !parts[0].StartsWith("#"))
                    .ToDictionary(parts => parts[0]);
                var missing = pvg.Keys.Union(alliances.Keys).Except(codes).ToArray();
                if (missing.Length != 0) throw new InvalidDataException("Missing airlines from the coverage tables: " + string.Join(", ", missing));
                file.WriteLine(Header);
                file.WriteLine("<p>{0} 家航司 · {1} 个伊丹专用标牌 · 浦东官网客运名录 {2} 家 · 计划开航 {3} 家</p>",
                    codes.Length, plates.Length, pvg.Values.Count(row => row[3] == "directory"),
                    pvg.Values.Count(row => row[3] == "scheduled"));
                file.WriteLine("<p>联盟正式成员 · 星空 {0} · 天合 {1} · 寰宇一家 {2}</p>",
                    alliances.Values.Count(row => row[1] == "star" && row[2] == "member"),
                    alliances.Values.Count(row => row[1] == "skyteam" && row[2] == "member"),
                    alliances.Values.Count(row => row[1] == "oneworld" && row[2] == "member"));
                file.WriteLine(@"<div class=""controls""><label>搜索 <input id=""query"" type=""search"" placeholder=""航司代码或名称""></label>
<label>浦东客运 <select id=""filter""><option value="""">全部</option><option value=""directory"">官网名录</option><option value=""reported"">另有航线记录</option><option value=""scheduled"">计划开航</option></select></label>
<label>联盟 <select id=""alliance""><option value="""">全部</option><option value=""star"">星空联盟</option><option value=""skyteam"">天合联盟</option><option value=""oneworld"">寰宇一家</option></select></label></div>
<div class=""scroll""><table><thead><tr><th scope=""col"">航司</th><th scope=""col"">共享圆徽章</th><th scope=""col"">共享方标</th><th scope=""col"">伊丹矩形标牌</th><th scope=""col"">浦东客运</th><th scope=""col"">联盟</th></tr></thead><tbody>");
                foreach (string code in codes)
                {
                    bool dedicated = plates.Contains(code);
                    string label;
                    labels.TryGetValue(code, out label);
                    string[] coverage;
                    pvg.TryGetValue(code, out coverage);
                    string[] alliance;
                    alliances.TryGetValue(code, out alliance);
                    if (coverage != null)
                        label = string.IsNullOrEmpty(label) ? coverage[1] : label + " / " + coverage[1];
                    file.Write("<tr data-source=\"{0}\" data-pvg=\"{1}\" data-alliance=\"{2}\"><th scope=\"row\">{3}<small>{4}</small></th>",
                        dedicated ? "fids" : "shared", coverage == null ? "" : coverage[3], alliance == null ? "" : alliance[1],
                        code, WebUtility.HtmlEncode(label));
                    using (var badge = Thumbnail(AirlineLogos.Badge(code), 56))
                    using (var mark = Thumbnail(AirlineLogos.Mark(code), 48))
                    using (var plate = ItamiPlate(board, code))
                    {
                        WriteCell(file, badge, code + " 共享圆徽章");
                        WriteCell(file, mark, code + " 共享方标");
                        WriteCell(file, plate, code + " 伊丹矩形标牌");
                    }
                    file.WriteLine("<td>{0}</td><td>{1}</td></tr>", coverage == null ? "—" :
                        coverage[3] == "directory" ? WebUtility.HtmlEncode(coverage[2]) :
                        coverage[3] == "scheduled" ? "计划开航" : "另有记录", AllianceLabel(alliance));
                }
                file.WriteLine(Footer);
            }
        }

        private static string AllianceLabel(string[] entry)
        {
            if (entry == null) return "—";
            string alliance = entry[1] == "star" ? "星空" : entry[1] == "skyteam" ? "天合" : "寰宇一家";
            if (entry[2] == "member") return alliance;
            return alliance + (entry[2] == "suspended" ? "（暂停）" : entry[2] == "future" ? "（待加入）" : "（合作伙伴）");
        }

        private static Bitmap Thumbnail(Image logo, int size)
        {
            var image = new Bitmap(size, size);
            using (var drawing = Graphics.FromImage(image))
            {
                drawing.InterpolationMode = InterpolationMode.HighQualityBicubic;
                AirlineLogos.Draw(drawing, logo, new Rectangle(0, 0, size, size));
            }
            return image;
        }

        private static void WriteCell(TextWriter file, Bitmap image, string alt)
        {
            using (var png = new MemoryStream())
            {
                image.Save(png, ImageFormat.Png);
                file.Write("<td><img loading=\"lazy\" width=\"{0}\" height=\"{1}\" alt=\"{2}\" src=\"data:image/png;base64,{3}\"></td>",
                    image.Width, image.Height, alt, Convert.ToBase64String(png.ToArray()));
            }
        }

        private const string Header = @"<!doctype html>
<html lang=""zh-CN""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>航司 Logo 图鉴 · Airport-Departures</title>
<style>
:root{color-scheme:dark;background:#171a20;color:#f0f1f3;font:16px system-ui,sans-serif}
body{max-width:55rem;margin:0 auto;padding:1.25rem}
p,small{color:#c1c7d0}
.controls{display:flex;flex-wrap:wrap;gap:.75rem;margin:1.25rem 0}
input,select{font:inherit;padding:.35rem .45rem}
.scroll{overflow-x:auto}
table{border-collapse:collapse;width:100%;min-width:34rem}
th,td{padding:.45rem .65rem;border-bottom:1px solid #3e4652;text-align:center}
th:first-child{text-align:left}
th[scope=row]{font-variant-numeric:tabular-nums}
small{display:block;font-weight:normal}
img{display:block;margin:auto}
a{color:#a9cfff}
</style></head><body><main>
<h1>航司 Logo 图鉴</h1>
<p>厦门版式直接使用图中的共享圆徽章。首都 T3、大兴及广州仍可按各自版式使用专用图标。伊丹矩形标牌取自实际绘制结果。</p>
<p>名录核对日期为 2026-11-30。<a href=""pvg-airline-coverage.tsv"">浦东客运核对表</a> · <a href=""alliance-airline-coverage.tsv"">联盟核对表</a></p>
<p><a href=""../README.md#航司-logo-图鉴"">素材路径与更新方法</a></p>";

        private const string Footer = @"</tbody></table></div><p id=""empty"" hidden>没有符合筛选条件的航司。</p>
<script>
const query = document.querySelector('#query');
const filter = document.querySelector('#filter');
const alliance = document.querySelector('#alliance');
const rows = [...document.querySelectorAll('tbody tr')];
function applyFilter() {
    const term = query.value.trim().toLowerCase();
    let visible = 0;
    for (const row of rows) {
        row.hidden = !row.cells[0].textContent.toLowerCase().includes(term) ||
            (filter.value !== '' && row.dataset.pvg !== filter.value) ||
            (alliance.value !== '' && row.dataset.alliance !== alliance.value);
        if (!row.hidden) visible++;
    }
    document.querySelector('#empty').hidden = visible !== 0;
}
query.addEventListener('input', applyFilter);
filter.addEventListener('change', applyFilter);
alliance.addEventListener('change', applyFilter);
</script></main></body></html>";
    }
}
