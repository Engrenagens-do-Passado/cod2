using System;
using System.Collections.Generic;
using helengine.events.runtime;

namespace Cod2;

// Mission events are delivered by the world, the inventory and the scripted dialogue.
// An instance lives on the current map's simulation clock and owns only its pending events.
internal sealed class RussianCampaign : IDisposable
{
    public enum Stage
    {
        Idle, Briefing, Table, Rifle, Return, Look, RangeIntro, Bottles, Aiming, HelmetIntro,
        Helmets, Mannequin, ThrowIntro, Potatoes, Follow, Trench, Armory, Basement, Ladder,
        Smoke, SmokeFilling, Launcher, Fuse, MoscowDone, Explosives, Retreat, Cable, Radio,
        Transmission, StickySupply, Door, Tanks, Regroup, Pipe, Ambush, Clear
    }

    readonly ActionScope events;
    readonly int frequency;
    readonly HashSet<int> completed=[];
    int quota;
    public Stage Current { get; private set; }
    public int Score { get; private set; }
    public int Remaining { get; private set; }
    public bool BasementOpen { get; private set; }
    public bool PipeDanger { get; private set; }
    public bool StickySupplyTaken { get; private set; }
    public event Action<Stage>? Changed;
    public event Action<bool>? PipeTrigger;

    public RussianCampaign(EventTimeline<Action> clock,int frequency)
    {
        if(frequency<=0)throw new ArgumentOutOfRangeException(nameof(frequency));
        this.frequency=frequency;
        events=new ActionScope(clock);
    }

    void Delay(double seconds,Action action)=>
        events.After(checked((long)Math.Ceiling(seconds*frequency-1e-9)),action);

    void Enter(Stage stage,int count=0)
    {
        Current=stage;
        Remaining=count;
        completed.Clear();
        Changed?.Invoke(stage);
    }

    public void Reset()
    {
        events.Clear();
        if(PipeDanger)SetPipe(false);
        BasementOpen=false;
        StickySupplyTaken=false;
        Score=quota=0;
        Enter(Stage.Idle);
    }

    // Moscow, normal start. The spoken instructions are milestones, not estimated delays.
    public void StartTraining()
    {
        Reset();
        Enter(Stage.Briefing);
        Delay(4,()=>Enter(Stage.Table));
    }

    public void Signal(string name)
    {
        switch(Current,name)
        {
            case (Stage.Table,"player_given_grab_gun_obj"): Enter(Stage.Rifle); break;
            case (Stage.Rifle,"player_grabbed_rifle"): Enter(Stage.Return); break;
            case (Stage.Return,"player_given_aim_obj"): Enter(Stage.Look); break;
            case (Stage.Look,"now_do_shoot_training"):
                quota=8;
                Enter(Stage.RangeIntro,quota);
                break;
            case (Stage.RangeIntro,"range_instruction_finished"):
                quota=3;
                // objective_breaks checks the flag on damage, not when the limit changes.
                Enter(Stage.Bottles,Math.Max(1,quota-Score));
                break;
            case (Stage.HelmetIntro,"begin_helmet_timer"):
                Score=0;
                Enter(Stage.Helmets);
                Delay(15,()=>Enter(Stage.Mannequin));
                break;
            case (Stage.Mannequin,"mannequin_melee"):
                Enter(Stage.ThrowIntro);
                Delay(.5,()=>Enter(Stage.Potatoes,3));
                break;
            case (Stage.Follow,"comewithme"): Enter(Stage.Trench); break;
            case (Stage.Trench,"trench_run"): Enter(Stage.Armory); break;
            case (Stage.Armory,"in_basement"): Enter(Stage.Basement,3); break;
            case (Stage.Ladder,"smoke_nade_obj"): Enter(Stage.Smoke); break;
            case (Stage.SmokeFilling,"smoke_obj_done"): Enter(Stage.Launcher); break;
        }
    }

    // Input is one break event per target. ads is the last sampled sight fraction.
    public void BottleBroken(float ads,bool byPlayer)
    {
        if(!byPlayer || !float.IsFinite(ads))return;
        if(Current==Stage.Aiming)
        {
            if(ads<.85f)return;
            if(--Remaining==0)Enter(Stage.HelmetIntro);
            return;
        }
        if(Current is not (Stage.RangeIntro or Stage.Bottles))return;
        Score++;
        if(Current==Stage.RangeIntro && Score==4)
        {
            quota=6;
            Enter(Stage.Bottles,quota-Score);
            return;
        }
        Remaining=Math.Max(0,quota-Score);
        if(Score>=quota)Enter(Stage.Aiming,5);
    }

    public void BreakHelmet(int id,bool byPlayer)
    {
        if(Current==Stage.Helmets && byPlayer && completed.Add(id))Score++;
    }

    public void PotatoContact(string target,bool byPlayer)
    {
        if(!byPlayer || Current!=Stage.Potatoes)return;
        int index=target switch { "win"=>0,"door"=>1,"tub"=>2,_=>-1 };
        if(index>=0 && completed.Add(index) && --Remaining==0)Enter(Stage.Follow);
    }

    public void BasementPickup(string weapon)
    {
        if(Current!=Stage.Basement)return;
        int index=weapon switch { "ppsh"=>0,"smoke_grenade_american"=>1,"Stielhandgranate"=>2,_=>-1 };
        if(index>=0 && completed.Add(index) && --Remaining==0)Enter(Stage.Ladder);
    }

    // The caller supplies a live overlap query for this particular grenade.
    public void SmokeContact(Func<bool> stillInside)
    {
        if(Current!=Stage.Smoke)return;
        Delay(1,()=>
        {
            if(Current==Stage.Smoke && stillInside())Enter(Stage.SmokeFilling);
        });
    }

    public void PlantLauncherCharge(bool easy)
    {
        if(Current!=Stage.Launcher)return;
        Enter(Stage.Fuse);
        Delay(easy?10:5,()=>Enter(Stage.MoscowDone));
    }

    // Demolition, objective 6. A signal represents a completed use of one of the three charges.
    public void StartPlanting(){Reset();Enter(Stage.Explosives,3);}
    public void Planted(int index)
    {
        if(Current==Stage.Explosives && index is >=0 and <3 && completed.Add(index) && --Remaining==0)
            Enter(Stage.Retreat);
    }

    // Tankhunt. Cable ids are the authored script_noteworthy numbers, not entity indices.
    public void StartRepairs(){Reset();Enter(Stage.Cable,6);}
    public void Repaired(int id)
    {
        if(Current!=Stage.Cable || id is <1 or >6 || !completed.Add(id))return;
        SetBreaks(Remaining-1);
    }
    public void Bypassed(int remaining)
    {
        if(Current!=Stage.Cable || remaining>=Remaining || remaining is not (0 or 1 or 3 or 4 or 5))return;
        for(int id=1;id<=6-remaining;id++)completed.Add(id);
        SetBreaks(remaining);
    }
    void SetBreaks(int count)
    {
        Remaining=count;
        if(count==1)BasementOpen=true;
        if(count==0)Enter(Stage.Radio);
    }

    public void UseRadio()
    {
        if(Current!=Stage.Radio)return;
        Enter(Stage.Transmission);
        Delay(16,()=>
        {
            if(StickySupplyTaken)OpenDoorAfter(1);
            else Enter(Stage.StickySupply);
        });
    }

    public void TakeStickySupply()
    {
        if(StickySupplyTaken || Current is not (Stage.Cable or Stage.Radio or Stage.Transmission or Stage.StickySupply))return;
        StickySupplyTaken=true;
        if(Current==Stage.StickySupply)OpenDoorAfter(2+1);
    }

    void OpenDoorAfter(int seconds)
    {
        Enter(Stage.Door);
        Delay(seconds,()=>Enter(Stage.Tanks,3));
    }

    public void TankDestroyed(int id)
    {
        if(Current==Stage.Tanks && id is >=0 and <3 && completed.Add(id) && --Remaining==0)
            Enter(Stage.Regroup);
    }

    // Trainyard. Both leading soldiers must reach their nodes before the burst can begin.
    public void EnterPipe(){Reset();Enter(Stage.Pipe);}
    public void PipeSoldierReady(int index)
    {
        if(Current!=Stage.Pipe || index is <0 or >1 || !completed.Add(index) || completed.Count<2)return;
        Enter(Stage.Ambush);
        const int holes=44;
        Delay(.25+.1*(holes/4),()=>SetPipe(true));
        Delay(.25+.1*(holes/2),()=>{SetPipe(false);Enter(Stage.Clear);});
    }
    void SetPipe(bool enabled)
    {
        PipeDanger=enabled;
        PipeTrigger?.Invoke(enabled);
    }
    public void Dispose()=>events.Dispose();
}
