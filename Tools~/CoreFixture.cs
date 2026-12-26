using System;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Reflection;
using WorldCheck.Editor;
class CoreFixture {
    static int n=0;
    static void Ok(bool x,string s){if(!x)throw new Exception(s);n++;}
    static Report R(ScanSettings s){return new Report{scene="fixture",platform=s.platform,settings=s};}
    static void RejectNonFiniteReports(string output){
        foreach(float value in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity}){
            var invalid=R(new ScanSettings{supportDepth=value});
            bool htmlRejected=false;try{Output.Html(invalid);}catch(InvalidOperationException){htmlRejected=true;}
            Ok(htmlRejected,"HTML must not embed non-finite JSON");
            if(output==null)continue;
            string rejected=Path.Combine(output,"invalid");
            bool saveRejected=false;try{Output.Save(invalid,rejected);}catch(InvalidOperationException){saveRejected=true;}
            Ok(saveRejected && !Directory.Exists(rejected),"invalid report must not write partial output");
        }
    }
    static void Main(string[] args){
        foreach(var s in new[]{new ScanSettings(),ScanSettings.Android()}) {
            s.Validate();var z=R(s);z.Finish();Ok(!z.HasBlockers && z.findings.Count==0,s.platform+" zero");
            string[] fields={"triangles","materials","maxTextureEdge","realtimeLights","shadowLights","activeMirrors",
                "skinnedRenderers","particleCapacity","audioSources","udonBehaviours","syncedObjects","realtimeProbes"};
            for(int k=0;k<fields.Length;k++){
                var r=R(s);var f=typeof(Metrics).GetField(fields[k]);int limit=(int)typeof(ScanSettings).GetField(fields[k]).GetValue(s);
                var id="WC"+(k+14).ToString("000");f.SetValue(r.metrics,Convert.ChangeType(limit,f.FieldType));r.Finish();
                Ok(r.findings.Count==0,id+" equality");
                f.SetValue(r.metrics,Convert.ChangeType(limit+1,f.FieldType));r.Finish();
                Ok(r.findings.Count==1 && r.findings[0].id==id && !r.HasBlockers,id+" > budget");
                r.Finish();Ok(r.findings.Count==1,id+" repeated finish");
                f.SetValue(r.metrics,Convert.ChangeType(limit,f.FieldType));r.Finish();
                Ok(r.findings.Count==0,id+" back within budget");
            }
        }
        foreach(var id in Rules.Labels.Keys){
            var s=new ScanSettings();var r=R(s);r.Add(id,"Box",112,"example");
            Ok(r.findings[0].id==id && r.findings[0].path=="Box" && r.findings[0].instanceId==112,id+" binding");
            Ok(r.HasBlockers==(id=="WC001" || id=="WC002"),id+" gate");
            s.disabledWarnings=new[]{id};bool threw=false;try{s.Validate();}catch(ArgumentException){threw=true;}
            Ok(threw==Rules.IsBlocker(id),id+" validation");
            r=R(s);r.Add(id);Ok((r.findings.Count==1)==Rules.IsBlocker(id),id+" disable");
        }
        // Finish is also used to re-evaluate a report after changing a metric or budget.
        var repeated=R(ScanSettings.Android());
        repeated.Add("WC001","World");repeated.Add("WC005","Spawn");
        repeated.metrics.activeMirrors=1;repeated.metrics.triangles=long.MaxValue;
        repeated.Finish();repeated.Finish();
        Ok(repeated.findings.Select(f=>f.id).SequenceEqual(new[]{"WC001","WC005","WC014","WC019"}),
            "repeated Finish must not duplicate budget warnings");
        repeated.settings.disabledWarnings=new[]{"WC014"};repeated.metrics.activeMirrors=0;repeated.Finish();
        Ok(repeated.findings.Select(f=>f.id).SequenceEqual(new[]{"WC001","WC005"}) && repeated.HasBlockers,
            "remove stale budget warnings, preserve scan findings");
        repeated.settings.disabledWarnings=new string[0];repeated.Finish();
        Ok(repeated.findings.Count(f=>f.id=="WC014")==1 && repeated.findings.All(f=>f.id!="WC019"),
            "re-enabled over-budget rule returns exactly once");
        var a=R(new ScanSettings());a.Add("WC005","B");a.Add("WC004","X");a.Add("WC005","A");a.Finish();
        Ok(a.findings.Select(x=>x.path).SequenceEqual(new[]{"X","A","B"}),"order");
        foreach(var s in new[]{new ScanSettings{supportDepth=float.NaN},new ScanSettings{triangles=-1},
            new ScanSettings{disabledWarnings=new[]{"WC000"}},new ScanSettings{platform="bogus"}}){
            bool threw=false;try{s.Validate();}catch(ArgumentException){threw=true;}Ok(threw,"invalid");
        }
        // Use a culture whose decimal separator is not a period and values which
        // require eight digits to round-trip to Unity's single-precision settings.
        var originalCulture=CultureInfo.CurrentCulture;
        try{
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
            foreach(float value in new[]{1.2345678f,1.0000001f,99.99999f,float.Epsilon,100f}){
                var settings=new ScanSettings{supportDepth=value};settings.Validate();
                string number=ReportJson.Encode(value);
                Ok(float.Parse(number,CultureInfo.InvariantCulture)==value && number.IndexOf(',')<0,
                    "finite supportDepth must round-trip as an invariant JSON number");
            }
        }finally{CultureInfo.CurrentCulture=originalCulture;}
        RejectNonFiniteReports(args.Length>0?args[0]:null);
        if(args.Length>0){
            var sample=R(new ScanSettings{supportDepth=1.2345678f,disabledWarnings=new[]{"WC021"}});sample.scene="Gift <World> & \"光🌙\"";
            sample.Add("WC007","Hall\\入口\n灯",42);sample.Add("WC001");sample.Finish();
            sample.metrics.triangles=long.MaxValue;sample.Finish();
            sample.metrics.triangles=sample.settings.triangles;
            sample.metrics.particleCapacity=long.MaxValue;
            sample.Finish();
            var one=Output.Save(sample,args[0]);var two=Output.Save(sample,args[0]);Ok(one!=two,"distinct exports");
        }
        Console.WriteLine(n+" core assertions passed (no Unity runtime).");
    }
}

