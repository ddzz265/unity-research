using System;

// Causal hysteresis detector for GDX-RB force in N. Not a clinical phase estimator.
public sealed class BreathInhaleDetector
{
    public const double CalibrationSeconds=10;
    double first=-1,last=-1,filtered,low,high,extreme,extremeAt,lastOnset=-100;
    double threshold;
    bool rising=true,ready;
    public string Status {get;private set;}="calibrating";

    public void Reset()
    {
        first=last=-1;ready=false;rising=true;lastOnset=-100;Status="calibrating";
    }

    public bool Add(double time,double force,out double onset)
    {
        onset=0;
        if(double.IsNaN(force)||double.IsInfinity(force)||double.IsNaN(time)||double.IsInfinity(time))return false;
        if(last>=0 && time<=last)return false;
        if(last>=0 && time-last>1.5)Reset();
        if(first<0) {
            first=last=time;filtered=low=high=extreme=force;extremeAt=time;return false;
        }
        double dt=time-last;last=time;
        filtered+=(1-Math.Exp(-dt/.12))*(force-filtered);
        if(!ready) {
            low=Math.Min(low,filtered);high=Math.Max(high,filtered);
            if(time-first<CalibrationSeconds)return false;
            if(high-low<.15) {Status="flat_signal";return false;}
            threshold=Math.Max(.08,(high-low)*.1);
            extreme=filtered;extremeAt=time;ready=true;Status="ready";
            return false;
        }
        if(rising) {
            if(filtered>extreme) {extreme=filtered;extremeAt=time;}
            else if(extreme-filtered>=threshold) {rising=false;extreme=filtered;extremeAt=time;}
        } else {
            if(filtered<extreme) {extreme=filtered;extremeAt=time;}
            else if(filtered-extreme>=threshold) {
                onset=extremeAt;rising=true;extreme=filtered;extremeAt=time;
                if(onset-lastOnset>=1) {lastOnset=onset;return true;}
            }
        }
        return false;
    }
}
