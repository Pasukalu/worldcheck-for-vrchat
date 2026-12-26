using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
namespace WorldCheck.Editor
{
    // Small write-only JSON encoder for the public fields of our bounded, acyclic report DTOs.
    // No package dependency or platform-specific serializer; ephemeral Editor instance IDs never leave memory.
    internal static class ReportJson
    {
        internal static string Encode(object data){var b=new StringBuilder();Write(b,data,0);return b.ToString();}
        static void Quote(StringBuilder b,string s){
            b.Append('"');foreach(char c in s){switch(c){
                case '"': b.Append("\\\"");break;case '\\':b.Append("\\\\");break;
                case '\n':b.Append("\\n");break;case '\r':b.Append("\\r");break;case '\t':b.Append("\\t");break;
                default:if(c<' ' || char.IsSurrogate(c))b.Append("\\u").Append(((int)c).ToString("x4"));else b.Append(c);break;
            }}b.Append('"');
        }
        static void Write(StringBuilder b,object x,int depth)
        {
            if(depth>12)throw new InvalidOperationException("Unexpected report object graph.");
            if(x==null){b.Append("null");return;}if(x is string s){Quote(b,s);return;}
            if(x is bool flag){b.Append(flag?"true":"false");return;}
            if(x is int || x is long){b.Append(Convert.ToString(x,CultureInfo.InvariantCulture));return;}
            if(x is float number){
                // Never emit invalid JSON constants or round away an actual probe setting
                // on older .NET/Mono runtimes. Output.Save encodes before writing files.
                if(float.IsNaN(number)||float.IsInfinity(number))
                    throw new InvalidOperationException("Report contains a non-finite number.");
                b.Append(number.ToString("R",CultureInfo.InvariantCulture));return;
            }
            if(x is IEnumerable seq){b.Append('[');bool first=true;foreach(object item in seq){if(!first)b.Append(',');first=false;Write(b,item,depth+1);}b.Append(']');return;}
            b.Append('{');bool initial=true;foreach(var f in x.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public).OrderBy(f=>f.Name,StringComparer.Ordinal))
            {
                if(Attribute.IsDefined(f,typeof(NonSerializedAttribute)))continue;
                if(!initial)b.Append(',');initial=false;Quote(b,f.Name);b.Append(':');Write(b,f.GetValue(x),depth+1);
            }b.Append('}');
        }
    }
}

