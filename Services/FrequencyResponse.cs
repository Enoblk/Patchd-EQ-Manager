using System.Numerics;
using PatchdEQManager.Models;
namespace PatchdEQManager.Services;
public static class FrequencyResponse
{
    public static double At(IEnumerable<EqFilter> filters, double hz, double sampleRate=48000)
    {
        double total=0;
        var z=Complex.FromPolarCoordinates(1,-2*Math.PI*hz/sampleRate);
        foreach(var f in filters.Where(f=>f.Enabled))
        {
            if(!double.IsFinite(f.FrequencyHz)||!double.IsFinite(f.GainDb)||!double.IsFinite(f.Q)||f.Q<=0||f.FrequencyHz<=0||f.FrequencyHz>=sampleRate/2) continue;
            double a=Math.Pow(10,f.GainDb/40), w=2*Math.PI*f.FrequencyHz/sampleRate, c=Math.Cos(w), alpha=Math.Sin(w)/(2*f.Q), t=2*Math.Sqrt(a)*alpha;
            double b0,b1,b2,a0,a1,a2;
            switch(f.Type)
            {
                case "PK": b0=1+alpha*a;b1=-2*c;b2=1-alpha*a;a0=1+alpha/a;a1=-2*c;a2=1-alpha/a;break;
                case "LS": b0=a*((a+1)-(a-1)*c+t);b1=2*a*((a-1)-(a+1)*c);b2=a*((a+1)-(a-1)*c-t);a0=(a+1)+(a-1)*c+t;a1=-2*((a-1)+(a+1)*c);a2=(a+1)+(a-1)*c-t;break;
                case "HS": b0=a*((a+1)+(a-1)*c+t);b1=-2*a*((a-1)+(a+1)*c);b2=a*((a+1)+(a-1)*c-t);a0=(a+1)-(a-1)*c+t;a1=2*((a-1)-(a+1)*c);a2=(a+1)-(a-1)*c-t;break;
                case "LP": b0=(1-c)/2;b1=1-c;b2=b0;a0=1+alpha;a1=-2*c;a2=1-alpha;break;
                case "HP": b0=(1+c)/2;b1=-(1+c);b2=b0;a0=1+alpha;a1=-2*c;a2=1-alpha;break;
                case "NO": b0=1;b1=-2*c;b2=1;a0=1+alpha;a1=-2*c;a2=1-alpha;break;
                default: continue;
            }
            var h=(b0+b1*z+b2*z*z)/(a0+a1*z+a2*z*z);
            total+=20*Math.Log10(Math.Max(h.Magnitude,1e-12));
        }
        return total;
    }
}
