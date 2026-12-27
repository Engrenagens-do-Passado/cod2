using System.Numerics;
using helengine.character.runtime;
using helengine.demake.play;
using helengine.events.runtime;
using static Cod2.Partida;

namespace Cod2;

// The measurements are constraints for estimating input. Playback sees only
// a sequential CommandTape. The physics solver is the only writer of poses.
internal sealed class Estimate
{
    readonly record struct Sample(int Tick,Vector2 XY,Vector2 Look);
    readonly Sample[] anchors;
    readonly Vector2[] look;
    readonly ControlSample[] observations;
    readonly int frequency;
    readonly bool legacy;
    public int Ticks=>observations.Length;
    int interval,brakeUntil;

    public Estimate(string reference,string path,int frequency,bool legacy)
    {
        this.frequency=frequency;
        this.legacy=legacy;
        var measurements=new Controls(reference);
        if(measurements.FramesPerSecond!=Fps)throw new InvalidDataException("Expected a 30 Hz recording");
        var lines=File.ReadAllLines(path);
        if(lines[0]!="frame,x,y,z,yaw,pitch")throw new InvalidDataException("Measurement columns");
        anchors=lines.Skip(1).Select(line=>{
            var r=line.Split(',').Select(v=>float.Parse(v)).ToArray();
            if(r.Length!=6 || r.Any(v=>!float.IsFinite(v)) || r[0]!=MathF.Floor(r[0]))
                throw new InvalidDataException("Invalid measured frame "+line);
            return new Sample(checked((int)r[0]*(frequency/Fps)),new(r[1],r[2]),new(r[4],r[5]));
        }).ToArray();
        if(anchors.Length<2 || anchors[0].Tick!=0 || anchors[^1].Tick>frequency*measurements.Duration)
            throw new InvalidDataException("Measurements must begin on frame zero");
        observations=new ControlSample[anchors[^1].Tick];
        look=new Vector2[Ticks+1];
        for(int k=1;k<anchors.Length;k++)
        {
            var a=anchors[k-1];var b=anchors[k];
            if(b.Tick<=a.Tick)throw new InvalidDataException("Unordered measurement frames");
            look[a.Tick]=a.Look;
            for(int i=a.Tick;i<b.Tick;i++)
            {
                var c=observations[i]=measurements.Sample(i,frequency);
                look[i+1]=look[i]+new Vector2(c.YawLeftDeg,c.PitchUpDeg);
            }
            var drift=b.Look-look[b.Tick];
            drift.X=MathF.IEEERemainder(drift.X,360);
            for(int i=a.Tick+1;i<=b.Tick;i++)
                look[i]+=drift*((float)(i-a.Tick)/(b.Tick-a.Tick));
        }
    }

    Vector2 At(int tick)
    {
        int k=interval;
        while(k+1<anchors.Length-1 && tick>=anchors[k+1].Tick)k++;
        var a=anchors[k];var b=anchors[k+1];
        return Vector2.Lerp(a.XY,b.XY,Math.Clamp((float)(tick-a.Tick)/(b.Tick-a.Tick),0,1));
    }

    public PlayerCommand Resolve(int tick,CharacterSimulation sim,MotionTargets speed)
    {
        while(tick>=anchors[interval+1].Tick)interval++;
        var observation=observations[tick];
        float yaw=look[tick+1].X*Degree,pitch=Math.Clamp(look[tick+1].Y,-85,85)*Degree;
        float forward=0,right=0;
        bool moving=Vector2.Distance(anchors[interval].XY,anchors[interval+1].XY)>1f;
        // During a measured stop there may still be braking input. Limit
        // this estimate to the first six video frames after displacement.
        if(moving && !legacy)brakeUntil=tick+1+6*frequency/Fps;
        if((moving || tick<brakeUntil) && observation.Mode!="menu")
        {
            var center=Source(sim.WorldCenter);
            int horizon=(int)Math.Round(frequency*.095);
            Vector2 v=(At(tick+horizon)-new Vector2(center.X,center.Y))*(Unit*frequency/horizon);
            if(!legacy)
            {
                // The estimated command leads a change of heading. When the
                // measurements become stationary, release early or countersteer
                // so the residual velocity can decay during the last stride.
                var actor=sim.Actor;
                Vector2 velocity=new((float)actor.Velocity.X,-(float)actor.Velocity.Z);
                var target=moving ? At(tick+horizon) : anchors[interval].XY;
                if(!moving)v=(target-new Vector2(center.X,center.Y))*(Unit*frequency/horizon);
                bool stopping=Vector2.Distance(target,At(tick+2*horizon))<1;
                v+=(v-velocity)*(stopping?1.15f:.45f);
            }
            var(s,c)=MathF.SinCos(yaw);
            float f=c*v.X+s*v.Y,r=s*v.X-c*v.Y;
            float ahead=f<0?speed.Backward:speed.Forward;
            // Invert MotionTargets.PeakAxis. The command has the requested
            // direction and reaches the largest feasible speed along it.
            float length=v.Length(),peak=MathF.Max(Math.Abs(f),Math.Abs(r));
            if(length>.04f)
            {
                float magnitude=Math.Min(1,length/MathF.Max(ahead*Math.Abs(f),speed.Lateral*Math.Abs(r)));
                magnitude=Math.Min(1/peak,magnitude);
                forward=Math.Clamp(f*magnitude,-1,1);
                right=Math.Clamp(r*magnitude,-1,1);
            }
        }
        ulong pressed=0;
        foreach(var action in observation.Actions)
            pressed|=action.Action switch {
                "pegar fuzil"=>1UL,"saltar"=>2UL,"atirar"=>4UL,"mirar"=>8UL,
                "recarregar"=>16UL,"trocar para fuzil"=>32UL,"golpear"=>64UL,
                "fechar menu"=>128UL,_=>0UL
            };
        return new PlayerCommand(forward,right,yaw,pitch,pressed);
    }
}
