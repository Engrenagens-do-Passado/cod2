using helengine.character.runtime;
using helengine.events.runtime;

namespace Cod2;

// The SP inventory owns item selection, weapon definitions and ammo limits.
// A request from the script is never treated as a confirmed pickup.
internal interface IMoscowInventory
{
    void Activate(FirstPersonView eye,StaticTriangleScene world);
    bool HasWeapon(string weapon);
    void GiveWeapon(string weapon);
    void SwitchWeapon(string weapon);
    void SetSlotClipAmmo(string slot,int requested);
    void SetSlotAmmo(string slot,int requested);
    string CurrentWeapon { get; }
    int CurrentClipAmmo { get; }
    float FractionMaxAmmo(string weapon);
    void GiveMaxAmmo(string weapon);
}

internal interface IMoscowSpeaker
{
    bool IsSpeaking { get; }
    void Play(string cue);
    event Action<string> Finished;
}

// maps/moscow.gsc look_training, look_fire_hint and look_waittilldamage.
// These waits consume inventory, animation and damage events. In particular
// there is no duration guessed for an animation that has not been loaded.
internal sealed class MoscowLesson : IDisposable
{
    enum Phase
    {
        BeforeTable, Inventory, Return, WaitForSpeaker, Compass, Targets,
        MenuDelay, Menu, WaitForRetry, Done
    }

    readonly ActionScope events;
    readonly RussianCampaign objectives;
    readonly IMoscowInventory? inventory;
    readonly IMoscowSpeaker? speaker;
    readonly int frequency;
    Phase phase;
    int hits;
    long refillTicket;
    bool retry;
    public string Weapon=>inventory?.CurrentWeapon??"none";
    public int Ammo=>inventory?.CurrentClipAmmo??0;
    public string? Menu=>phase==Phase.Menu?(retry?"invert_axis2":"invert_axis1"):null;
    public bool ControlsFrozen=>phase==Phase.Menu;

    public MoscowLesson(EventTimeline<Action> timeline,int frequency,RussianCampaign objectives,
        IMoscowInventory? inventory,IMoscowSpeaker? speaker)
    {
        if(frequency<=0)throw new ArgumentOutOfRangeException(nameof(frequency));
        events=new(timeline);
        this.frequency=frequency;
        this.objectives=objectives;
        this.inventory=inventory;
        this.speaker=speaker;
        if(speaker!=null)speaker.Finished+=SpeechEnded;
    }

    public void Activate(FirstPersonView eye,StaticTriangleScene world)
    {
        if(ControlsFrozen)return;
        if(inventory==null)throw new InvalidOperationException(
            $"Native SP item activation missing at tick {events.Now}");
        inventory.Activate(eye,world);
    }

    public void Gotcha()
    {
        if(phase!=Phase.BeforeTable)return;
        phase=Phase.Inventory;
        PollInventory();
    }

    void PollInventory()
    {
        if(inventory==null)return;
        if(!inventory.HasWeapon("mosin_nagant"))
        {
            events.After((frequency+9L)/10,PollInventory);
            return;
        }
        phase=Phase.Return;
        objectives.Signal("player_grabbed_rifle");
        inventory.GiveWeapon("tt30");
        inventory.SwitchWeapon("tt30");
        foreach(var slot in new[]{"primary","primaryb"})
        {
            inventory.SetSlotClipAmmo(slot,10);
            inventory.SetSlotAmmo(slot,1000);
        }
        MaintainAmmo();
    }

    // maintain_ammo ends on grenade_training_done. Use the current weapon
    // at each poll, including when the player has switched since the last one.
    void MaintainAmmo()
    {
        string current=inventory!.CurrentWeapon;
        if(inventory.FractionMaxAmmo(current)<.2f)inventory.GiveMaxAmmo(current);
        refillTicket=events.After(frequency,MaintainAmmo);
    }

    public void GrenadeTrainingDone()
    {
        if(refillTicket!=0)events.Cancel(refillTicket);
        refillTicket=0;
    }

    public void Returned()
    {
        if(phase!=Phase.Return)return;
        phase=Phase.WaitForSpeaker;
        StartWhenIdle();
    }

    void StartWhenIdle()
    {
        if(speaker==null || speaker.IsSpeaking)return;
        if(phase==Phase.WaitForSpeaker)
        {
            phase=Phase.Compass;
            speaker.Play("moscow_rs1_goodcompass");
        }
        else if(phase==Phase.WaitForRetry)
        {
            speaker.Play("moscow_rs1_mannequin");
            phase=Phase.Targets;
        }
    }

    void SpeechEnded(string cue)
    {
        if(phase==Phase.Inventory && cue=="moscow_rs1_movefaster")
            objectives.Signal("player_given_grab_gun_obj");
        if(phase==Phase.Compass && cue=="moscow_rs1_goodcompass")
        {
            objectives.Signal("player_given_aim_obj");
            phase=Phase.Targets;
            speaker!.Play("moscow_rs1_howgoodaim");
        }
        else StartWhenIdle();
    }

    // Each bear runs a single waittill("damage") per trial. Repeated hits
    // on the first target cannot satisfy the second wait.
    public void Damaged(string target)
    {
        if(phase!=Phase.Targets)return;
        hits|=target switch { "hightarget_bear"=>1,"lowtarget_bear"=>2,_=>0 };
        if(hits!=3)return;
        phase=Phase.MenuDelay;
        events.After((frequency+3L)/4,()=>phase=Phase.Menu);
    }

    public void MenuResponse(string response)
    {
        if(phase!=Phase.Menu)return;
        if(!retry && response=="try_invert")
        {
            retry=true;
            hits=0;
            phase=Phase.WaitForRetry;
            StartWhenIdle();
            return;
        }
        phase=Phase.Done;
        objectives.Signal("now_do_shoot_training");
    }

    public void Dispose()
    {
        if(speaker!=null)speaker.Finished-=SpeechEnded;
        events.Dispose();
    }
}
