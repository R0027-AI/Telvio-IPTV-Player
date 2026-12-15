namespace TelvioIPTV;
internal sealed class LinkPolicy
{
    public int Target {get;private set;}=12;
    public int Attempts {get;private set;}
    int stable,low,cooldown,frozen,healthy;
    double last=double.NaN;
    public void Sample(bool buffering,double seconds,double position)
    {
        bool advanced=double.IsFinite(position) && position!=last;
        last=position;
        frozen=advanced?0:frozen+1;
        healthy=advanced && !buffering?healthy+1:0;
        if(healthy>=5)Attempts=0;
        if(cooldown>0)cooldown--;
        bool weak=buffering || seconds is >=0 and <1.5;
        low=weak?low+1:0;
        stable=advanced && seconds>=3 && !buffering?stable+1:0;
        if(low%4==2)Target=Math.Min(30,Target+6);
        if(stable>=30 && stable%30==0)Target=Math.Max(6,Target-3);
    }
    public int Choose(long[] rates,int current,double bps)
    {
        if(current<0 || current>=rates.Length || cooldown>0)return current;
        if(low>=2 && current>0)return current-1;
        if(stable>=18 && current+1<rates.Length && bps>rates[current+1]*1.25)return current+1;
        return current;
    }
    public void Switched(){cooldown=10;stable=low=0;}
    public bool Retry(bool ended)
    {
        if(frozen<(ended?3:24)+Math.Min(30,Attempts*5))return false;
        Attempts++; frozen=healthy=0;last=double.NaN;Switched();return true;
    }
    public void Pause(){frozen=stable=low=0;}
}
