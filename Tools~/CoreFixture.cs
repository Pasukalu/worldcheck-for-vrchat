using System;
using System.Linq;
using System.Reflection;
using WorldCheck.Editor;
class CoreFixture {
    static int n=0;
    static void Ok(bool x,string s){if(!x)throw new Exception(s);n++;}
    static Report R(ScanSettings s){return new Report{scene="fixture",platform=s.platform,settings=s};}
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
        var a=R(new ScanSettings());a.Add("WC005","B");a.Add("WC004","X");a.Add("WC005","A");a.Finish();
        Ok(a.findings.Select(x=>x.path).SequenceEqual(new[]{"X","A","B"}),"order");
        foreach(var s in new[]{new ScanSettings{supportDepth=float.NaN},new ScanSettings{triangles=-1},
            new ScanSettings{disabledWarnings=new[]{"WC000"}},new ScanSettings{platform="bogus"}}){
            bool threw=false;try{s.Validate();}catch(ArgumentException){threw=true;}Ok(threw,"invalid");
        }
        if(args.Length>0){
            var sample=R(new ScanSettings());sample.scene="Gift <World> & \"光🌙\"";
            sample.Add("WC007","Hall\\入口\n灯",42);sample.Add("WC001");sample.Finish();
            var one=Output.Save(sample,args[0]);var two=Output.Save(sample,args[0]);Ok(one!=two,"distinct exports");
        }
        Console.WriteLine(n+" core assertions passed (no Unity runtime).");
    }
}

