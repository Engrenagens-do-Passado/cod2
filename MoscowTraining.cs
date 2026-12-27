using System;
using helengine;
using helengine.character.runtime;

namespace Cod2;

// Local campaign bindings. The player owns movement, collision and the clock.
internal sealed class MoscowTraining : IDisposable
{
    readonly CharacterSimulation player;
    readonly float scale;
    readonly long tableReady;
    public RussianCampaign Rules { get; }
    public bool TableReached { get; private set; }
    public bool RifleHintReached { get; private set; }
    public bool HasRifle { get; private set; }
    public bool Returned { get; private set; }

    public MoscowTraining(CharacterSimulation player,float scale,bool legacy001=false)
    {
        this.player=player;
        this.scale=scale;
        Rules=new RussianCampaign(player.Events,player.Frequency);
        Rules.Changed+=OnObjective;
        Rules.StartTraining();
        // maps/moscow.gsc look_training waits 1, 8 and 2 seconds before
        // listening to gotcha_trig. Preserve the old diagnostic on request.
        tableReady=player.Events.Now+player.Ticks(legacy001?10:11);
        player.AfterMove+=Touch;
    }

    // Authored trigger_radius dimensions in maps/moscow.d3dbsp, lump 37.
    void OnObjective(RussianCampaign.Stage stage)
    {
        if(stage==RussianCampaign.Stage.Return)HasRifle=true;
    }

    bool Inside(float x,float y,float radius,float bottom=42)
    {
        var center=player.WorldCenter/scale;
        double dx=(double)center.X-x,dy=-(double)center.Z-y;
        return center.Y>=bottom && center.Y<=bottom+128 && dx*dx+dy*dy<=radius*radius;
    }

    void Touch()
    {
        if(!TableReached && player.Events.Now>=tableReady && Inside(-1979,-995,97.679237f))
            TableReached=true;
        if(!HasRifle && player.Events.Now>=tableReady && Inside(-1570,-131,42.693565f,55))
            RifleHintReached=true;
        if(TableReached && !HasRifle && Rules.Current==RussianCampaign.Stage.Table &&
            Inside(-1520,-249,169.601166f))
            Rules.Signal("player_given_grab_gun_obj");
        if(HasRifle && Inside(-2029,-895,164.563828f))Returned=true;
    }

#if COD2_ROUTE_CHECK
    // The historical route probe used a hypothetical use cone. Never build
    // this shortcut into either the campaign or its command-tape player.
    public bool TryPickup(FirstPersonView view)
    {
        if(view.Free || HasRifle || Rules.Current!=RussianCampaign.Stage.Rifle)return false;
        var rifle=new float3(-1567,80,133)*scale;
        // The original SP use distance has not yet been recovered.
        var delta=rifle-view.Position;
        var length=delta.Length();
        if(length>96*scale || float3.Dot(delta,view.Forward)<.9*length)return false;
        Rules.Signal("player_grabbed_rifle");
        return true;
    }
#endif

    public void Dispose()
    {
        player.AfterMove-=Touch;
        Rules.Changed-=OnObjective;
        Rules.Dispose();
    }
}
