#if COD2_ROUTE_CHECK
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using helengine;
using helengine.files;
using helengine.character.runtime;

namespace Cod2;

// Independent replay entry point. It never starts the historical desktop game host.
internal static class MoscowReplay
{
    static int Main(string[] args)
    {
        try
        {
            CampaignChecks.Run();
            string root=Path.GetFullPath(args[0]);
            var options=new JsonSerializerOptions { Converters={ new JsonStringEnumConverter() } };
            using var config=JsonDocument.Parse(File.ReadAllBytes(args[1]));
            var data=config.RootElement;
            float scale=data.GetProperty("Scale").GetSingle();
            var shape=data.GetProperty("Physics").Deserialize<CapsuleSettings>(options)!;
            var targets=data.GetProperty("Motion").Deserialize<MotionTargets>(options)!;
            var filter=new Regex(data.GetProperty("NonSolid").GetString()!,RegexOptions.CultureInvariant);
            using var core=new Core(new CoreInitializationOptions {
                ContentStreamSource=new HostFileSystemContentStreamSource(root),
                PhysicsFixedStepSeconds=1d/shape.Frequency
            });
            var renderer=new helengine.editor.EditorBuildRenderManager3D(ShaderCompileTarget.DirectX11);
            core.Initialize(renderer,renderer.Render2D,null,new PlatformInfo("test","1"));
            var world=new StaticTriangleScene();
            using var level=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"level.json")));
            if(level.RootElement.GetProperty("summary").GetProperty("game").GetString()!="cod2-moscow")
                throw new InvalidDataException("Expected cod2-moscow");
            foreach(var surface in level.RootElement.GetProperty("surfaces").EnumerateArray())
            {
                string name=surface.GetProperty("name").GetString()!;
                if(name.StartsWith("sky_",StringComparison.Ordinal) || filter.IsMatch(name))continue;
                string id=surface.GetProperty("model").GetString()!;
                if(!Regex.IsMatch(id,@"\Ahmodel/[A-F0-9]{24}\.hmodel\z"))throw new InvalidDataException(id);
                using var input=File.OpenRead(Path.Combine(root,id));
                using var model=(ModelAsset)PackagedAssetBinarySerializer.Deserialize(input,new NumericPrecisionPolicy(64,64));
                if(model.Id!=id || model.Indices32.Length!=surface.GetProperty("triangles").GetInt32()*3)
                    throw new InvalidDataException("Unexpected geometry "+id);
                for(int i=0;i<model.Positions.Length;i++)
                {
                    var v=model.Positions[i];
                    model.Positions[i]=new float3(v.X,v.Z,-v.Y)*scale;
                }
                world.Add(model.Positions,model.Indices32);
            }
            var spawn=new float3(-2220,98,546)*scale;
            if(!world.TryFindFloor(spawn,90*scale,out var floor))throw new InvalidDataException("Spawn floor");
            using var body=new CapsuleMotor(core,world,shape,floor+float3.UnitY*(shape.Height/2+.005f));
            using var sim=new CharacterSimulation(body,targets,data.GetProperty("JumpInterval").GetDouble());
            sim.Yaw=290*MathF.PI/180;
            using var view=new FirstPersonView(core,sim,60*scale-shape.Height/2,80*MathF.PI/180);
            using var training=new MoscowTraining(sim,scale);
            Console.WriteLine($"Moscow {world.Count} triangles {sim.Frequency} Hz");
            var tape=new List<object>();
            var log=new List<string>();
            double[] Source(float3 p)=>[(double)p.X/scale,-(double)p.Z/scale,(double)p.Y/scale];
            void Note(string label)
            {
                var pos=Source(view.Position);
                string line=FormattableString.Invariant($"{sim.Events.Now} {label} {pos[0]:F2} {pos[1]:F2} {pos[2]:F2} grounded={body.Grounded}");
                log.Add(line);
                Console.WriteLine(line);
            }
            training.Rules.Changed+=s=>Note(s.ToString());
            int supported=0;
            void Frame()
            {
                view.Update();
                tape.Add(new { position=Source(view.Position),target=Source(view.Position+view.Forward*4),seconds=.04 });
            }
            void Input(float forward,float yaw,float pitch)
            {
                float maxTurn=1.7f/sim.Frequency;
                sim.Yaw+=Math.Clamp(MathF.IEEERemainder(yaw-sim.Yaw,MathF.Tau),-maxTurn,maxTurn);
                sim.Pitch+=Math.Clamp(pitch-sim.Pitch,-maxTurn,maxTurn);
                sim.Step(forward);
                if(body.Grounded)supported++;
                if(sim.Events.Now>=Math.Round(tape.Count*sim.Frequency/25d))Frame();
            }
            void Pause(double duration,float yawDegrees,float pitchDegrees)
            {
                for(int i=0;i<sim.Ticks(duration);i++)Input(0,yawDegrees*MathF.PI/180,pitchDegrees*MathF.PI/180);
            }
            void Walk(int x,int y)
            {
                for(int i=0;i<sim.Ticks(3);i++)
                {
                    var p=Source(sim.WorldCenter);
                    double dx=x-p[0],dy=y-p[1];
                    double dist=Math.Sqrt(dx*dx+dy*dy);
                    if(dist<14){Note($"near {x},{y}");return;}
                    float heading=(float)Math.Atan2(dy,dx);
                    float turn=MathF.Abs(MathF.IEEERemainder(heading-sim.Yaw,MathF.Tau));
                    Input(turn>.35f?0:Math.Min(.83f,(float)dist/70),heading,-.06f);
                }
                Note($"blocked {x},{y}");
                throw new InvalidOperationException("Could not reach waypoint");
            }
            Frame();
            Note("spawn");
            Pause(2,290,-4);
            Walk(-2155,-705);
            Walk(-2055,-839);
            Walk(-1988,-936);
            Pause(1.3,283,-8);
            Pause(1.3,229,-4);
            Pause(1.3,301,-6);
            Pause(1.3,285,-8);
            Note("table");
            if(!training.TableReached)throw new InvalidOperationException("Missing gotcha_trig");
            Walk(-2020,-804);
            Walk(-1996,-648);
            Walk(-1982,-501);
            Walk(-1873,-432);
            Walk(-1702,-468);
            Walk(-1481,-450);
            Walk(-1486,-344);
            Walk(-1535,-258);
            Walk(-1532,-185);
            Pause(1,115,-22);
            if(!training.TryPickup(view))throw new InvalidOperationException("Weapon contact");
            Note("rifle");
            Walk(-1485,-344);
            Walk(-1489,-467);
            Walk(-1702,-468);
            Walk(-1873,-432);
            Walk(-1982,-501);
            Walk(-1996,-648);
            Walk(-2020,-804);
            Pause(1,219,0);
            if(!training.Returned)throw new InvalidOperationException("Missing goback_trig");
            Note("return");
            var receipt=new { source="cod2-moscow",physicsHz=sim.Frequency, ticks=sim.Events.Now,
                supported,triangles=world.Count, frames=tape.Count,events=log };
            File.WriteAllText(args[2],JsonSerializer.Serialize(new {space="source",points=tape}));
            File.WriteAllText(args[3],JsonSerializer.Serialize(receipt,new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("COD2_ROUTE_OK "+JsonSerializer.Serialize(receipt));
            return 0;
        }
        catch(Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
#endif
