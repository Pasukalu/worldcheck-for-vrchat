using System;
using System.IO;
using System.Net;
using System.Text;

namespace WorldCheck.Editor
{
    public static class Output
    {
        public static string Html(Report report)
        {
            Func<string,string> h=x=>WebUtility.HtmlEncode(x??"");
            var b=new StringBuilder("<!doctype html><html lang='en'><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><meta http-equiv='Content-Security-Policy' content=\"default-src 'none';style-src 'unsafe-inline'\"><title>WorldCheck · Local report</title><style>body{font:16px/1.55 system-ui,sans-serif;margin:3em auto;padding:0 1.5em;max-width:64em;color:#17283b}h1{color:#124953}li{margin:.8em 0;overflow-wrap:anywhere}small{color:#47616a}code{color:#193e54}pre{white-space:pre-wrap}</style><main><p>WORLD QA / LOCAL REPORT</p><h1>");
            b.Append(h(report.scene)).Append("</h1><p>Profile: ").Append(h(report.platform)).Append(" · ")
                .Append(report.findings.Count).Append(" findings · Blocking findings: ").Append(report.HasBlockers?"present":"none")
                .Append("</p><p>Static preflight of the loaded scene, not an SDK upload approval, FPS measurement or multiplayer test.</p><ol>");
            foreach(var f in report.findings)b.Append("<li><strong>").Append(h(f.severity)).Append(" · ").Append(h(f.id))
                .Append("</strong><br>").Append(h(f.message)).Append("<br><small>").Append(h(f.path)).Append("</small></li>");
            if(report.findings.Count==0)b.Append("<li>No enabled rule reported an issue.</li>");
            b.Append("</ol><h2>Inventory</h2><pre>").Append(h(ReportJson.Encode(report.metrics)))
                .Append("</pre><h2>Settings used</h2><pre>").Append(h(ReportJson.Encode(report.settings)))
                .Append("</pre><p>Before release: check spawn and station exits in ClientSim, Udon sync with two clients and frame time on the target headset.</p></main></html>");
            return b.ToString();
        }
        // A brand-new subdirectory prevents overwriting reports or source files even on a repeat run.
        public static string Save(Report r,string parent)
        {
            if(string.IsNullOrWhiteSpace(parent))throw new ArgumentException("Choose a report folder.");
            string dir=Path.Combine(Path.GetFullPath(parent),"WorldCheck-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
            string json=ReportJson.Encode(r), html=Html(r);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,"report.json"),json,new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir,"report.html"),html,new UTF8Encoding(false));
            return dir;
        }
    }
}

