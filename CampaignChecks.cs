using System;
using helengine.events.runtime;
using Stage=Cod2.RussianCampaign.Stage;

namespace Cod2;

internal static class CampaignChecks
{
#if COD2_RULE_CHECK
    public static int Main()
    {
        try
        {
            Run();
            Console.WriteLine("COD2_CAMPAIGN_RULES_OK moscow demolition tankhunt trainyard");
            return 0;
        }
        catch(Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
#endif

    public static void Run()
    {
        const int rate=120;
        using var clock=new EventTimeline<Action>();
        clock.Fired+=(_,deliver)=>deliver();
        using var campaign=new RussianCampaign(clock,rate);

        void Check(Stage stage,int remaining=0)
        {
            if(campaign.Current!=stage || campaign.Remaining!=remaining)
                throw new InvalidOperationException($"Tick {clock.Now}: expected {stage}/{remaining}, got {campaign.Current}/{campaign.Remaining}");
        }
        void Range()
        {
            campaign.StartTraining();
            clock.AdvanceTo(clock.Now+4*rate-1);
            Check(Stage.Briefing);
            clock.AdvanceTo(clock.Now+1);
            Check(Stage.Table);
            campaign.Signal("player_given_grab_gun_obj");
            campaign.Signal("player_grabbed_rifle");
            campaign.Signal("player_given_aim_obj");
            campaign.Signal("now_do_shoot_training");
            Check(Stage.RangeIntro,8);
        }
        void FinishTraining(bool easy)
        {
            Range();
            campaign.Signal("range_instruction_finished");
            campaign.BottleBroken(1,false);
            Check(Stage.Bottles,3);
            for(int i=0;i<3;i++)campaign.BottleBroken(0,true);
            campaign.BottleBroken(.849f,true);
            Check(Stage.Aiming,5);
            for(int i=0;i<5;i++)campaign.BottleBroken(.85f,true);
            Check(Stage.HelmetIntro);
            campaign.Signal("begin_helmet_timer");
            for(int i=0;i<5;i++)campaign.BreakHelmet(i,true);
            campaign.BreakHelmet(4,true);
            campaign.BreakHelmet(5,false);
            clock.AdvanceTo(clock.Now+15*rate-1);
            Check(Stage.Helmets);
            if(campaign.Score!=5)throw new InvalidOperationException("Helmet duplication");
            clock.AdvanceTo(clock.Now+1);
            Check(Stage.Mannequin);
            campaign.Signal("mannequin_melee");
            campaign.PotatoContact("door",true);
            clock.AdvanceTo(clock.Now+rate/2);
            campaign.PotatoContact("tub",false);
            campaign.PotatoContact("win",true);
            campaign.PotatoContact("win",true);
            Check(Stage.Potatoes,2);
            campaign.PotatoContact("door",true);
            campaign.PotatoContact("tub",true);
            Check(Stage.Follow);
            campaign.Signal("comewithme");
            campaign.Signal("trench_run");
            campaign.Signal("in_basement");
            campaign.BasementPickup("ppsh");
            campaign.BasementPickup("ppsh");
            campaign.BasementPickup("smoke_grenade_american");
            Check(Stage.Basement,1);
            campaign.BasementPickup("Stielhandgranate");
            Check(Stage.Ladder);
            campaign.Signal("smoke_nade_obj");
            bool inside=true;
            campaign.SmokeContact(()=>inside);
            inside=false;
            clock.AdvanceTo(clock.Now+rate);
            Check(Stage.Smoke);
            campaign.SmokeContact(()=>true);
            clock.AdvanceTo(clock.Now+rate-1);
            Check(Stage.Smoke);
            clock.AdvanceTo(clock.Now+1);
            Check(Stage.SmokeFilling);
            campaign.Signal("smoke_obj_done");
            campaign.PlantLauncherCharge(easy);
            clock.AdvanceTo(clock.Now+rate*(easy?10:5)-1);
            Check(Stage.Fuse);
            clock.AdvanceTo(clock.Now+1);
            Check(Stage.MoscowDone);
        }
        FinishTraining(false);
        FinishTraining(true);

        Range();
        for(int i=0;i<3;i++)campaign.BottleBroken(0,true);
        campaign.Signal("range_instruction_finished");
        Check(Stage.Bottles,1);
        campaign.BottleBroken(0,true);
        Check(Stage.Aiming,5);

        Range();
        for(int i=0;i<4;i++)campaign.BottleBroken(0,true);
        campaign.Signal("range_instruction_finished");
        Check(Stage.Bottles,2);
        for(int i=0;i<2;i++)campaign.BottleBroken(0,true);
        Check(Stage.Aiming,5);

        campaign.StartPlanting();
        campaign.Planted(0);
        campaign.Planted(0);
        campaign.Planted(3);
        campaign.Planted(2);
        Check(Stage.Explosives,1);
        campaign.Planted(1);
        Check(Stage.Retreat);
        campaign.StartRepairs();
        campaign.Repaired(1);
        campaign.Repaired(1);
        campaign.Bypassed(3);
        campaign.Repaired(2);
        Check(Stage.Cable,3);
        campaign.Repaired(4);
        campaign.Repaired(5);
        if(!campaign.BasementOpen)throw new InvalidOperationException("Basement remained shut");
        campaign.Repaired(6);
        Check(Stage.Radio);
        campaign.UseRadio();
        clock.AdvanceTo(clock.Now+16*rate-1);
        Check(Stage.Transmission);
        clock.AdvanceTo(clock.Now+1);
        Check(Stage.StickySupply);
        campaign.TakeStickySupply();
        clock.AdvanceTo(clock.Now+3*rate-1);
        Check(Stage.Door);
        clock.AdvanceTo(clock.Now+1);
        Check(Stage.Tanks,3);
        campaign.TankDestroyed(2);
        campaign.TankDestroyed(2);
        campaign.TankDestroyed(0);
        Check(Stage.Tanks,1);
        campaign.TankDestroyed(1);
        Check(Stage.Regroup);

        campaign.StartRepairs();
        for(int i=1;i<=6;i++)campaign.Repaired(i);
        campaign.UseRadio();
        campaign.TakeStickySupply();
        clock.AdvanceTo(clock.Now+17*rate-1);
        Check(Stage.Door);
        clock.AdvanceTo(clock.Now+1);
        Check(Stage.Tanks,3);

        campaign.EnterPipe();
        campaign.PipeSoldierReady(0);
        campaign.PipeSoldierReady(0);
        Check(Stage.Pipe);
        campaign.PipeSoldierReady(1);
        Check(Stage.Ambush);
        var start=clock.Now;
        clock.AdvanceTo(start+161);
        if(campaign.PipeDanger)throw new InvalidOperationException("Early pipe damage");
        clock.AdvanceTo(start+162);
        if(!campaign.PipeDanger)throw new InvalidOperationException("Late pipe damage");
        clock.AdvanceTo(start+294);
        if(campaign.PipeDanger)throw new InvalidOperationException("Persistent pipe damage");
        Check(Stage.Clear);
        campaign.EnterPipe();
        campaign.PipeSoldierReady(0);
        campaign.PipeSoldierReady(1);
        campaign.StartPlanting();
        clock.AdvanceTo(clock.Now+5*rate);
        Check(Stage.Explosives,3);
    }
}
