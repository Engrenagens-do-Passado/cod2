using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using helengine;
using helengine.character.runtime;
using helengine.demake.play;
using helengine.events.runtime;
using helengine.files;

namespace Cod2;

internal static class Partida
{
    internal const int Fps=30;
    internal const float Unit=.0254f, Degree=MathF.PI/180;
    internal static float3 Map(float x,float y,float z)=>new float3(x,z,-y)*Unit;
    internal static Vector3 Source(float3 p)=>new((float)p.X/Unit,-(float)p.Z/Unit,(float)p.Y/Unit);
    static Vector3 V(float3 p)=>new((float)p.X,(float)p.Y,(float)p.Z);

    static string Hash(string path)
    {
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    static int Main(string[] args)
    {
        try
        {
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            if(args is ["checks"])
            {
                CampaignChecks.Run();
                MoscowLessonChecks.Run();
                Console.WriteLine("COD2_SCRIPT_CHECKS_OK");
                return 0;
            }
            if(args.Length==4 && args[0] is "contacts" or "instances")
            {
                if(args[0]=="contacts")Contatos.Bake(args[1],args[2],args[3]);
                else Contatos.Instances(args[1],args[2],args[3]);
                return 0;
            }
            if(args.Length is <5 or >6 || args[0] is not ("estimate" or "replay" or "estimate-001" or "replay-001" or "estimate-003" or "replay-003" or "estimate-004" or "replay-004") ||
                (args.Length==6 && (args[5]!="video" || !args[0].StartsWith("replay",StringComparison.Ordinal))))
                throw new ArgumentException("estimate|replay[-001|-003|-004] <cod2> <reference> <measurements.csv|commands.hctp> <new-output> [video], or contacts|instances <map> <d3dbsp> <output>");
            bool legacy=args[0].EndsWith("-001",StringComparison.Ordinal);
            bool intro=args[0].EndsWith("-004",StringComparison.Ordinal);
            bool withModels=intro || args[0].EndsWith("-003",StringComparison.Ordinal);
            string game=Path.GetFullPath(args[1]),reference=Path.GetFullPath(args[2]);
            string input=Path.GetFullPath(args[3]),output=Path.GetFullPath(args[4]);
            if(Path.Exists(output))throw new IOException("Expected a fresh output directory");
            string map=Path.Combine(game,"private","moscow");
            string level=Path.Combine(map,"level.json");
            string profile=Path.Combine(game,"scene.json");
            using var cfg=JsonDocument.Parse(File.ReadAllBytes(profile));
            var data=cfg.RootElement;
            var json=new JsonSerializerOptions { Converters={new JsonStringEnumConverter()},WriteIndented=true };
            var body=data.GetProperty("Physics").Deserialize<CapsuleSettings>(json)!;
            var speeds=data.GetProperty("Motion").Deserialize<MotionTargets>(json)!;
            if(data.GetProperty("Scale").GetSingle()!=Unit || body.Frequency%Fps!=0)
                throw new InvalidDataException("Unexpected campaign units or step");
            using var meta=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(reference,"movimento.json")));
            string source=meta.RootElement.GetProperty("sourceSha256").GetString()!;
            string contacts=Path.Combine(map,"contacts.h2c");
            string contactHash=legacy?"":Hash(contacts);
            string instances=Path.Combine(map,"instances.json");
            string instanceHash=withModels?Hash(instances):"";
            var xmodels=withModels?new XModels(Path.GetFullPath(Path.Combine(game,
                "..","demake-harness","output","private","windows-20261226","cod2")),instances):null;
            string version=legacy?"1":withModels?(intro?"4-diagnostic-":"3-diagnostic-")+contactHash+"-"+instanceHash:"2-diagnostic-"+contactHash;
            string identity=$"cod2-moscow-{version}/{source}/{Hash(level)}/{Hash(profile)}";
            var tape=new CommandTape(identity,body.Frequency,0);
            Estimate? fit=null;
            if(args[0].StartsWith("estimate",StringComparison.Ordinal))fit=new Estimate(reference,input,body.Frequency,legacy);
            else
            {
                using var stream=File.OpenRead(input);
                tape=CommandTape.Read(stream);
                tape.RequireMatch(identity,body.Frequency,0);
                if(tape.FirstTick!=0 || tape.Count==0 || tape.Count%(body.Frequency/Fps)!=0)
                    throw new InvalidDataException("Invalid command interval");
            }

            StaticTriangleScene world;
            if(legacy)
            {
                var nonsolid=new Regex(data.GetProperty("NonSolid").GetString()!,RegexOptions.CultureInvariant);
                var collision=new WorldCollision(t=>!nonsolid.IsMatch(t.Material));
                PlayWorld.ReadGeometry(map,Unit,collision.Add);
                world=collision.Complete();
            }
            else
            {
                // sub_50fdc0 runs step-slide without gravity for ordinary
                // supported walking. sub_52a740 uses a standing step of 18.
                body=body with { Integration=GravityStep.GroundedMidpoint,StepHeight=18*Unit,AllowSlopedSteps=true };
                world=Contatos.Load("moscow",contacts);
            }
            int levelTriangles=world.Count;
            using var core=new Core(new CoreInitializationOptions {
                ContentStreamSource=new HostFileSystemContentStreamSource(map),
                PhysicsFixedStepSeconds=1d/body.Frequency
            });
            var renderer=new helengine.editor.EditorBuildRenderManager3D(ShaderCompileTarget.DirectX11);
            core.Initialize(renderer,renderer.Render2D,null,new PlatformInfo("test","1"));
            var spawn=xmodels?.Start(world)??Moscow.Start(world);
            using var motor=new CapsuleMotor(core,world,body,spawn+float3.UnitY*(body.Height/2+.001f));
            using var sim=new CharacterSimulation(motor,speeds,data.GetProperty("JumpInterval").GetDouble());
            sim.Yaw=290*Degree;
            using var view=new FirstPersonView(core,sim,60*Unit-body.Height/2,Moscow.Fov);
            Directory.CreateDirectory(output);
            using var run=new Moscow(sim,view,world,legacy,xmodels,synchronizeIntro:intro);
            string scratch=Path.Combine(Path.GetTempPath(),"survey-"+Guid.NewGuid().ToString("N"));
            using var drawing=args.Length==6 ? PlayWorld.Load(map,scratch,Unit) : null;
            if(drawing!=null)xmodels?.Draw(drawing);
            drawing?.StartVideo(Path.Combine(output,"partida.mp4"),640,360,Fps);
            using var overlay=drawing!=null && intro ? new MoscowOverlay(drawing) : null;
            string history=Path.Combine(output,"trajectory.csv");
            using var trace=File.CreateText(history);
            trace.WriteLine("frame,tick,seconds,x,y,z,yaw,pitch,vx,vy,vz,grounded,stage,weapon,ammo");
            int supported=0,frames=0;
            void Apply(long tick,PlayerCommand command)
            {
                if(sim.Events.Now!=tick+run.RecordingStart || view.Free)throw new InvalidOperationException("Clock or camera detached");
                if(tick%(sim.Frequency/Fps)==0)
                {
                    var p=Source(view.Position);
                    var v=Source(motor.Velocity);
                    trace.WriteLine($"{frames},{tick},{tick/(double)sim.Frequency:F6},{p.X:F4},{p.Y:F4},{p.Z:F4},{sim.Yaw/Degree:F4},{sim.Pitch/Degree:F4},{v.X:F4},{v.Y:F4},{v.Z:F4},{(motor.Grounded?1:0)},{run.Stage},{run.Weapon},{run.Ammo}");
                    if(overlay!=null)overlay.Update(run.Intro!,sim.Time);
                    drawing?.Capture(V(view.Position),V(view.Forward),run.FieldOfView);
                    frames++;
                }
                run.Step(command);
                if(motor.Grounded)supported++;
                if(!float.IsFinite((float)view.Position.Y) || view.Position.Y< -15)
                    throw new InvalidOperationException("Lost the level at tick "+tick);
            }
            if(fit!=null)
            {
                for(int tick=0;tick<fit.Ticks;tick++)
                {
                    var command=fit.Resolve(tick,sim,speeds);
                    tape.Append(tick,command);
                    Apply(tick,command);
                }
            }
            else tape.Replay(tape.FirstTick,tape.NextTick,Apply);
            trace.Dispose();
            drawing?.Complete();
            string destination=Path.Combine(output,"commands.hctp");
            using(var stream=File.Create(destination))tape.Write(stream);
            var proof=new {
                game="cod2",map="moscow",sourceSha256=source,profileSha256=Hash(profile),levelSha256=Hash(level),
                kind="diagnostico",validatedSeconds=0,contactSha256=contactHash,levelTriangles,
                instanceSha256=instanceHash, truckTriangles=xmodels?.TruckTriangles,placed=xmodels?.Placed,
                missingColor=xmodels?.Untextured,doorChanges=xmodels?.DoorChanges,
                limits=new[] {withModels?"intro_truck uses tag_player and LOD0 mesh, native collision unavailable":
                    "intro_truck tag_player and vehicle support unavailable",
                    "MP movement defaults, SP native rules incomplete", "actor animation and pickup unavailable"},
                commandSha256=Hash(destination),trajectorySha256=Hash(history),physicsHz=sim.Frequency,
                scriptTicksBeforeClip=run.RecordingStart,setupEvents=run.SetupEvents,
                ticks=sim.Events.Now-run.RecordingStart,supported,triangles=world.Count,frames,fps=Fps,
                seconds=(sim.Events.Now-run.RecordingStart)/(double)sim.Frequency,
                events=run.Events,stage=run.Stage,rendered=drawing?.Frames??0,unlit=true
            };
            File.WriteAllText(Path.Combine(output,"proof.json"),JsonSerializer.Serialize(proof,json));
            Console.WriteLine("COD2_PLAY_OK "+JsonSerializer.Serialize(proof));
            return 0;
        }
        catch(Exception error){Console.Error.WriteLine(error);return 1;}
    }
}
