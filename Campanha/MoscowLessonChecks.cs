using helengine.character.runtime;
using helengine.events.runtime;
using Stage=Cod2.RussianCampaign.Stage;

namespace Cod2;

// Event fixtures are confined to the "checks" command. They do not produce
// playable inputs, trajectory files, or a demonstration video.
internal static class MoscowLessonChecks
{
    sealed class Inventory : IMoscowInventory
    {
        public bool Rifle;
        public float Fraction=.2f;
        public string CurrentWeapon {get;private set;}="none";
        public int CurrentClipAmmo=>0;
        public readonly List<string> Requests=[];
        public void Activate(FirstPersonView eye,StaticTriangleScene world)=>throw new NotSupportedException();
        public bool HasWeapon(string weapon)=>weapon=="mosin_nagant" && Rifle;
        public void GiveWeapon(string weapon)=>Requests.Add("give "+weapon);
        public void SwitchWeapon(string weapon)=>CurrentWeapon=weapon;
        public void SetSlotClipAmmo(string slot,int requested)=>Requests.Add($"clip {slot} {requested}");
        public void SetSlotAmmo(string slot,int requested)=>Requests.Add($"ammo {slot} {requested}");
        public float FractionMaxAmmo(string weapon)=>Fraction;
        public void GiveMaxAmmo(string weapon)=>Requests.Add("max "+weapon);
    }

    sealed class Speaker : IMoscowSpeaker
    {
        public string? Cue;
        public bool IsSpeaking=>Cue!=null;
        public event Action<string>? Finished;
        public void Play(string cue)
        {
            if(IsSpeaking)throw new InvalidOperationException("Overlapping test dialogue");
            Cue=cue;
        }
        public void End()
        {
            string cue=Cue??throw new InvalidOperationException("No test dialogue");
            Cue=null;
            Finished?.Invoke(cue);
        }
    }

    static void Require(bool ok,string label)
    {
        if(!ok)throw new InvalidOperationException("Moscow lesson check: "+label);
    }

    public static void Run()
    {
        foreach(bool retry in new[]{false,true})
        {
            const int hz=120;
            using var clock=new EventTimeline<Action>();
            clock.Fired+=(_,call)=>call();
            using var objectives=new RussianCampaign(clock,hz);
            var bag=new Inventory();
            var speaker=new Speaker();
            using var lesson=new MoscowLesson(clock,hz,objectives,bag,speaker);
            objectives.StartTraining();
            clock.AdvanceTo(11*hz);
            lesson.Gotcha();
            if(retry)
            {
                speaker.Play("moscow_rs1_movefaster");
                speaker.End();
            }
            else objectives.Signal("player_given_grab_gun_obj");
            lesson.Returned();
            clock.AdvanceTo(clock.Now+hz);
            Require(objectives.Current==Stage.Rifle && bag.Requests.Count==0,"no weapon before HasWeapon");
            bag.Rifle=true;
            clock.AdvanceTo(clock.Now+11);
            Require(objectives.Current==Stage.Rifle,"wait 0.1 s to poll");
            clock.AdvanceTo(clock.Now+1);
            Require(objectives.Current==Stage.Return && bag.CurrentWeapon=="tt30" &&
                bag.Requests.SequenceEqual(["give tt30","clip primary 10","ammo primary 1000",
                    "clip primaryb 10","ammo primaryb 1000"]),"weapon requests without invented limits");
            bag.Fraction=.19f;
            bag.SwitchWeapon("mosin_nagant");
            clock.AdvanceTo(clock.Now+hz-1);
            Require(bag.Requests.Count==5,"no early refill");
            clock.AdvanceTo(clock.Now+1);
            Require(bag.Requests.Count==6 && bag.Requests[^1]=="max mosin_nagant","refill active weapon");
            bag.Fraction=.2f;
            speaker.Play("moscow_rs1_storeroom");
            lesson.Returned();
            Require(speaker.Cue=="moscow_rs1_storeroom","wait for prior animation");
            speaker.End();
            Require(speaker.Cue=="moscow_rs1_goodcompass" && objectives.Current==Stage.Return,
                "wait for compass animation");
            lesson.Damaged("lowtarget_bear");
            speaker.End();
            Require(objectives.Current==Stage.Look,"aim objective");
            void HitBoth(string expectedMenu)
            {
                lesson.Damaged("hightarget_bear");
                lesson.Damaged("hightarget_bear");
                lesson.Damaged("unrelated");
                clock.AdvanceTo(clock.Now+hz);
                Require(!lesson.ControlsFrozen,"duplicate ignored");
                lesson.Damaged("lowtarget_bear");
                clock.AdvanceTo(clock.Now+hz/4-1);
                Require(!lesson.ControlsFrozen,"wait 0.25 before menu");
                clock.AdvanceTo(clock.Now+1);
                Require(lesson.ControlsFrozen && lesson.Menu==expectedMenu,"freeze and menu");
            }
            HitBoth("invert_axis1");
            if(retry)
            {
                lesson.MenuResponse("try_invert");
                Require(!lesson.ControlsFrozen && objectives.Current==Stage.Look,"second trial");
                speaker.End();
                Require(speaker.Cue=="moscow_rs1_mannequin","retry animation");
                HitBoth("invert_axis2");
            }
            lesson.MenuResponse("no");
            Require(!lesson.ControlsFrozen && objectives.Current==Stage.RangeIntro,"shoot training");
            lesson.GrenadeTrainingDone();
            bag.Fraction=0;
            clock.AdvanceTo(clock.Now+hz*3);
            Require(bag.Requests.Count==6 && clock.Count==0,"cancel refill");
        }
    }
}
