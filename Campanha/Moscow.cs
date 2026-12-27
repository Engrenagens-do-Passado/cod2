using helengine;
using helengine.character.runtime;
using helengine.events.runtime;
using static Cod2.Partida;

namespace Cod2;

internal sealed class Moscow : IDisposable
{
    public const float Fov=1.1234f;
    readonly CharacterSimulation player;
    readonly FirstPersonView eye;
    readonly MoscowTraining training;
    readonly StaticTriangleScene world;
    readonly TriangleInstance? door;
    readonly XModels? xmodels;
    public MoscowIntro? Intro { get; }
    public long RecordingStart { get; }
    public readonly List<string> SetupEvents=[];
    public MoscowLesson Lesson { get; }
    public readonly List<string> Events=[];
    public string Stage=>training.Rules.Current.ToString();
    public string Weapon=>Lesson.Weapon;
    public int Ammo=>Lesson.Ammo;
    public float FieldOfView=>Fov;

    // intro_truck is stationary. The temporary deck extents approximate its bed
    // while only the IBSP terrain and the script_vehicle transform are available.
    public static float3 Start(StaticTriangleScene geometry)
    {
        const float yaw=108.723f*Degree;
        var truck=new PlatformPose(Map(-2220,-546,61),yaw);
        float3 Deck(float x,float y)=>truck.Transform(Map(x,y,45));
        geometry.Add([Deck(-114,-42),Deck(-114,42),Deck(25,42),Deck(25,-42)],[0,2,1,0,3,2]);
        return Deck(-8,0);
    }

    // maps/moscow.d3dbsp intro_door -> auto8498 -> auto8493, *196.
    // Brush 12886 ends at Y -487 and -436, with the two side planes
    // 0.99227786 X + 0.12403473 Y in [-1705.2295,-1699.2759].
    static TriangleInstance ClosedDoor(StaticTriangleScene world)
    {
        var clip=new StaticTriangleScene();
        clip.Add([
            Map(-1657.625f,-487,33),Map(-1651.625f,-487,33),Map(-1658,-436,33),Map(-1664,-436,33),
            Map(-1657.625f,-487,125),Map(-1651.625f,-487,125),Map(-1658,-436,125),Map(-1664,-436,125)
        ],[
            0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,1,2,6,1,6,5,2,3,7,2,7,6,3,0,4,3,4,7
        ]);
        return world.AddInstance(clip);
    }

    void CheckDoor(bool closed)
    {
        bool blocked=world.Raycast(Map(-1680,-463,80),float3.UnitX,44*Unit,out var hit);
        if(blocked!=closed || (blocked && Math.Abs(Source(hit.Point).X+1660.625f)>.01f))
            throw new InvalidDataException("Unexpected intro_door contact");
    }

    public Moscow(CharacterSimulation player,FirstPersonView eye,StaticTriangleScene world,bool legacy,XModels? xmodels=null,
        IMoscowInventory? inventory=null,IMoscowSpeaker? speaker=null,bool synchronizeIntro=false)
    {
        this.player=player;
        this.eye=eye;
        this.world=world;
        this.xmodels=xmodels;
        if(!legacy)
        {
            door=ClosedDoor(world);
            CheckDoor(true);
        }
        training=new MoscowTraining(player,Unit,legacy);
        Lesson=new MoscowLesson(player.Events,player.Frequency,training.Rules,inventory,speaker);
        training.Rules.Changed+=stage=>
        {
            if(stage==RussianCampaign.Stage.Follow)Lesson.GrenadeTrainingDone();
            Note(stage.ToString());
        };
        player.Landed+=speed=>{if(speed>2)Note($"land {speed:F2}");};
        if(synchronizeIntro)
        {
            Intro=new();
            RecordingStart=player.Ticks(MoscowIntro.Recording);
            player.After(MoscowIntro.Controls,()=>Note("controls_active"));
            player.After(MoscowIntro.Complete,()=>Note("introscreen_complete"));
            // misc starts the player on the truck after the two waits. There
            // is no player movement to simulate before applying tag_player.
            player.Events.AdvanceTo(player.Ticks(MoscowIntro.Spawn));
        }
        Note("intro_truck");
        if(Intro!=null)
        {
            while(player.Events.Now<RecordingStart)
            {
                player.Step();
                eye.Update();
            }
            Note("clip_start");
        }
    }

    void Note(string action)
    {
        var p=Source(eye.PhysicalEye);
        bool before=player.Events.Now<RecordingStart;
        long tick=before?player.Events.Now:player.Events.Now-RecordingStart;
        (before?SetupEvents:Events).Add($"{tick} {action} ({p.X:F1},{p.Y:F1},{p.Z:F1})");
    }

    public void Step(PlayerCommand cmd)
    {
        if(cmd.Held!=0 || (cmd.Pressed&~3UL)!=0)
            throw new InvalidOperationException($"Unimplemented action at tick {player.Events.Now-RecordingStart}");
        bool table=training.TableReached,returned=training.Returned,hint=training.RifleHintReached;
        if(Lesson.ControlsFrozen)player.Step();
        else
        {
            player.Yaw=cmd.Yaw;
            player.Pitch=cmd.Pitch;
            if((cmd.Pressed&1)!=0)Lesson.Activate(eye,world);
            player.Step(cmd.Forward,cmd.Right,(cmd.Pressed&2)!=0);
        }
        eye.Update();
        if(!table && training.TableReached)
        {
            Intro?.ReachedTable(player.Time);
            Note("gotcha_trig");
            // maps/moscow.gsc grab_gun_door waits on gotcha, then makes
            // the physical clip non-solid and deletes it in the same tick.
            if(door!=null)
            {
                door.Enabled=false;
                CheckDoor(false);
                xmodels?.OpenDoor();
                Note("grab_gun_door *196");
            }
            Lesson.Gotcha();
        }
        if(!hint && training.RifleHintReached)Note("got_rifle_hint");
        if(!returned && training.Returned)
        {
            Note("goback_trig");
            Lesson.Returned();
        }
    }

    public void Dispose()
    {
        Lesson.Dispose();
        training.Dispose();
    }
}
