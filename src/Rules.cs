using System;
using System.Threading;
namespace BlackTemplars;

internal static class Eligibility
{
    internal static bool Offline(int modes,int supported,bool network,bool save,bool replay,bool lastStand)
    {
        const int local=1,skirmish=8,implicitMode=int.MinValue;
        if(network||save||replay||lastStand||(modes&~(local|skirmish|implicitMode))!=0)return false;
        return (modes&skirmish)!=0 && ((supported&skirmish)!=0 || (supported&~implicitMode)==0);
    }
    internal static bool Commander(string id)=>id is "" or "unit_bt_helbrecht";
}
internal sealed class Vows
{
    internal const int Cooldown=35;
    private int request,active,seconds;
    private long until;
    internal int Active=>Volatile.Read(ref active);
    internal int Seconds=>Volatile.Read(ref seconds);
    internal bool Request(int choice)=>choice is >=1 and <=3 && Seconds==0 && choice!=Active &&
        Interlocked.CompareExchange(ref request,choice,0)==0;
    // Requests cross from the HUD to the simulation. No clock time elapses while paused.
    internal bool Step(int tick,int hz)
    {
        if(hz<1||tick<0)return false;
        int choice=Interlocked.Exchange(ref request,0);
        bool accept=choice is >=1 and <=3 && choice!=active && tick>=until;
        if(accept){
            until=tick+(long)Cooldown*hz;
            Volatile.Write(ref active,choice);
        }
        Volatile.Write(ref seconds,(int)Math.Max(0,(until-tick+hz-1)/hz));
        return accept;
    }
}
