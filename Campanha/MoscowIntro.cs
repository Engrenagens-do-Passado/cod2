using System.Numerics;
using helengine.demake.play;

namespace Cod2;

// Normal PC branch of iw_07.iwd/maps/_introscreen.gsc, main -> introscreen_delay.
// This is the script clock. Frame zero of the user's clip falls just after
// controls_active. Advance the scene before recording, without adding clip time.
internal sealed class MoscowIntro
{
    public const double Spawn=.05+.1;
    public const double Controls=.05+2+2+3;
    public const double Fade=1.5;
    public const double Complete=Controls+Fade;
    // Observed fade intercept -0.70 .. -0.79 video frames. Three ticks at 120 Hz.
    public const double Recording=Controls+.75/Partida.Fps;
    public const double FirstHint=1+8,Repeat=7.8,LookHint=FirstHint+5+Repeat;
    double table=double.PositiveInfinity;
    public void ReachedTable(double time)=>table=Math.Min(table,time);
    public static float Black(double time)=>(float)Math.Clamp((Complete-time)/Fade,0,1);
    public static float Title(int line,double time)
    {
        double start=line switch {0=>.05,1 or 2=>2.05,3=>4.05,_=>throw new ArgumentOutOfRangeException(nameof(line))};
        return Math.Min(Black(time),(float)Math.Clamp((time-start)/1.2,0,1));
    }

    internal enum Prompt { None,Objectives,Look }
    internal record struct Message(Prompt Kind,float Scale,Vector4 Color);

    // moscow.gsc look_training_move_hint, standing with no damage interruption.
    // _utility.gsc add_hudelem_pulse, hudelem_scaleovertime and
    // remove_hudelm_hint_internal. The later compass cue needs the NPC animation.
    public Message Hint(double time)
    {
        double start=time>=LookHint?LookHint:FirstHint;
        double age=time-start;
        if(age<0 || table<=start)return default;
        double end=Math.Min(table,start+Repeat);
        if(time>=end+.3)return default;
        double pulseAge=Math.Min(time,end)-start;
        double cycle=pulseAge%(3*.55+3.5);
        float fraction=cycle>=3*.55?1:(float)Math.Clamp((cycle%.55)/.45,0,1);
        float opacity=(float)Math.Clamp((end+.3-time)/.3,0,1);
        int step=Math.Min(9,1+(int)Math.Floor((age+1e-8)/.05));
        float scale=1.6f*(1+.1f*(9-step)/9);
        var color=Vector4.Lerp(new Vector4(.96f,.96f,.5f,opacity),new Vector4(1,1,1,opacity),fraction);
        return new(start==LookHint?Prompt.Look:Prompt.Objectives,scale,color);
    }
}

// Text is transcribed from the supplied recording. The shared Helengine
// diagnostic alphabet and a flat background stand in for the missing UI artwork.
internal sealed class MoscowOverlay : IDisposable
{
    static readonly string[] Lines=["\"Red Army Training\"","U.S.S.R.","Dec 17, 1941","20 miles west of Moscow"];
    readonly DiagnosticFace face=new(640,360);
    readonly PlayOverlay overlay;
    public MoscowOverlay(PlayWorld world)=>overlay=new PlayOverlay(world.Core,640,360);

    public void Update(MoscowIntro intro,double seconds)
    {
        float alpha=MoscowIntro.Black(seconds);
        var hint=intro.Hint(seconds);
        overlay.Visible=alpha>0 || hint.Kind!=MoscowIntro.Prompt.None;
        if(!overlay.Visible)return;
        var canvas=face.Canvas;
        Array.Clear(canvas.Pixels);
        if(alpha>0)
        {
            canvas.Fill(new(0,0,640,480),new(0,0,0,alpha));
            for(int line=0;line<Lines.Length;line++)
            {
                const float scale=1.75f;
                face.Text(Lines[line],0,180+line*22.5f-13*scale*.375f,scale,
                    new(1,1,1,MoscowIntro.Title(line,seconds)),640,1);
            }
        }
        if(hint.Kind!=MoscowIntro.Prompt.None)
        {
            string label=hint.Kind==MoscowIntro.Prompt.Objectives
                ?"Hold [Tab] to check your objectives.":"Use the [MOUSE] to turn and look around.";
            canvas.Fill(new(-5,179,650,42),new(0,0,0,.5f*hint.Color.W));
            face.Text(label,0,150-13*hint.Scale*.75f,hint.Scale,hint.Color,640,1);
        }
        canvas.Flush();
        overlay.Upload(canvas.Pixels);
    }

    public void Dispose()=>overlay.Dispose();
}
