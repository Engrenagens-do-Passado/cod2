using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using helengine;
using helengine.character.runtime;
using helengine.demake.play;
using helengine.files;
using helengine.skinning.runtime;
using static Cod2.Partida;

namespace Cod2;

// Authored IBSP transforms plus the existing local HELE rig and color-map
// libraries. The content stays in its original package. Nothing is re-exported.
internal sealed class XModels
{
    internal record Instance(int Index,string Kind,string Model,string Name,string Target,
        float[] Origin,float[] Angles,float Scale)
    {
        internal Matrix4x4 Pose=>Matrix4x4.CreateScale(Scale)*
            Matrix4x4.CreateRotationX(Angles[2]*Degree)*Matrix4x4.CreateRotationY(Angles[0]*Degree)*
            Matrix4x4.CreateRotationZ(Angles[1]*Degree)*
            Matrix4x4.CreateTranslation(Origin[0],Origin[1],Origin[2]);
    }

    internal record Package(string Map,string SourceSha256,Instance[] Entries);
    sealed record FileRef(string Id,string Sha256);
    static readonly Matrix4x4 Basis=new(Unit,0,0,0,0,0,-Unit,0,0,Unit,0,0,0,0,0,1);
    readonly string rigs;
    readonly Instance[] items;
    readonly Dictionary<string,FileRef> models=[],skins=[];
    readonly Dictionary<string,(string Directory,FileRef File)> textures=[];
    readonly Dictionary<string,string> colors=[];
    Entity? doorClosed,doorOpen;
    public int TruckTriangles {get;private set;}
    public int Placed {get;private set;}
    public int Untextured {get;private set;}
    public int DoorChanges {get;private set;}

    static JsonDocument Index(string root,string name,string hash)
    {
        byte[] bytes=File.ReadAllBytes(Path.Combine(root,name));
        if(Convert.ToHexStringLower(SHA256.HashData(bytes))!=hash)
            throw new InvalidDataException("Wrong local library revision "+name);
        return JsonDocument.Parse(bytes);
    }

    internal XModels(string root,string file)
    {
        Package data=JsonSerializer.Deserialize<Package>(File.ReadAllBytes(file))!;
        Contatos.Validate(data,"moscow");
        items=data.Entries;
        var closed=items.Single(e=>e.Name=="intro_door");
        var open=items.Single(e=>e.Name==closed.Target);
        if(open.Name!="auto8498" || open.Target!="auto8493" || closed.Model!=open.Model ||
           items.Single(e=>e.Name=="intro_truck").Model!="vehicle_opel_blitz_snow")
            throw new InvalidDataException("Unexpected Moscow script references");
        rigs=Path.Combine(root,"rigs");
        using var meshes=Index(rigs,"library.json","0de65f1189f1d5aa41770072db1be467e95d706e3bdc95114dca5a96a438ccb2");
        using var materials=Index(root,"materials.json","4a403ac6123e40ad3ab56585e17a684513d009770e99caf67042d1d2553e34f5");
        static FileRef Entry(JsonElement row)
        {
            var detail=row.GetProperty("detail");
            return new(detail.GetProperty("Id").GetString()!,detail.GetProperty("sha256").GetString()!);
        }
        foreach(var row in meshes.RootElement.GetProperty("records").EnumerateArray())
        {
            var parts=row.GetProperty("source").GetString()!.Split('/');
            if(parts.Length!=4 || parts[2]!="lod0")continue;
            if(row.GetProperty("state").GetString()=="model")models.Add(parts[1],Entry(row));
            if(row.GetProperty("state").GetString()=="skin")skins.Add(parts[1],Entry(row));
        }
        void TextureIndex(string folder,string sha)
        {
            string directory=Path.Combine(root,folder);
            using var assets=Index(directory,"library.json",sha);
            foreach(var row in assets.RootElement.GetProperty("records").EnumerateArray())
            {
                if(row.GetProperty("state").GetString()!="texture")continue;
                var entry=Entry(row);
                textures.Add(folder+"/"+entry.Id,(directory,entry));
            }
        }
        TextureIndex("hele","1d0d0f721eb19abbb1eb75d7a7f35b907b7cac56409346ce326dbfa293fc00d2");
        TextureIndex("english","3a0c60213b584ee4af37a0cb48d6c8a633f4389a93e3ce6a191458ee128c87e9");
        foreach(var material in materials.RootElement.GetProperty("results").EnumerateObject())
        foreach(var map in material.Value.GetProperty("maps").EnumerateArray())
        {
            if(map.GetProperty("channel").GetString()!="colorMap" || map.GetProperty("path").GetString() is not {} path)continue;
            colors.TryAdd(material.Name,path);
        }
        foreach(var item in items)if(!models.ContainsKey(item.Model))throw new InvalidDataException(item.Model);
    }

    static FileStream Open(string root,FileRef entry)
    {
        if(!Regex.IsMatch(entry.Id,@"\A(?:hmodel/[A-F0-9]{24}\.(?:hmodel|hskin)|htex/[A-F0-9]{24}\.htex)\z"))
            throw new InvalidDataException(entry.Id);
        var stream=File.OpenRead(Path.Combine(root,entry.Id));
        try
        {
            if(Convert.ToHexString(SHA256.HashData(stream))!=entry.Sha256)throw new InvalidDataException(entry.Id);
            stream.Position=0;
            return stream;
        }
        catch{stream.Dispose();throw;}
    }

    static T Load<T>(string root,FileRef entry) where T:Asset,IDisposable
    {
        using var file=Open(root,entry);
        var raw=PackagedAssetBinarySerializer.Deserialize(file,new NumericPrecisionPolicy(64,64));
        if(raw is T result && result.Id==entry.Id && file.Position==file.Length)return result;
        (raw as IDisposable)?.Dispose();
        throw new InvalidDataException(entry.Id);
    }

    // moscow.gsc misc uses getTagOrigin("tag_player"). CoD2MP_s.exe
    // 48e3a0 -> 48e330 -> 48dc70 -> 48d910 / 48d9a0 resolves the bind pose.
    // Original collision records (48e0d0) are absent in this library. Use the
    // entire original rendered mesh for a separately identified diagnostic.
    internal float3 Start(StaticTriangleScene scene)
    {
        var truck=items.Single(e=>e.Name=="intro_truck");
        using var raw=Load<ModelAsset>(rigs,models[truck.Model]);
        using var file=Open(rigs,skins[truck.Model]);
        using var binding=SkinBinding.Read(file,raw);
        var tag=binding.Joints.Single(j=>j.Path.EndsWith("/tag_player",StringComparison.Ordinal));
        var pose=truck.Pose;
        float3 Transform(float3 vertex)
        {
            var source=Vector3.Transform(new Vector3((float)vertex.X,(float)vertex.Y,(float)vertex.Z),pose);
            return Map(source.X,source.Y,source.Z);
        }
        int before=scene.Count;
        scene.Add(Array.ConvertAll(raw.Positions,Transform),raw.Indices32);
        TruckTriangles=scene.Count-before;
        var spawn=Transform(tag.Bind.Translation);
        if(TruckTriangles<=0 || !scene.Raycast(spawn,-float3.UnitY,8*Unit,out _))
            throw new InvalidDataException("Truck tag has no deck below it");
        return spawn;
    }

    internal void Draw(PlayWorld world)
    {
        var palette=new Dictionary<string,RuntimeMaterial>();
        RuntimeMaterial Color(string slot)
        {
            if(palette.TryGetValue(slot,out var found))return found;
            var source=textures[colors[slot]];
            using var image=Load<TextureAsset>(source.Directory,source.File);
            bool masked=slot.Contains("_masked",StringComparison.Ordinal);
            bool glass=slot.Contains("_glass",StringComparison.Ordinal);
            return palette[slot]=world.Material(image,masked,glass);
        }
        foreach(var group in items.GroupBy(e=>e.Model))
        {
            using var model=Load<ModelAsset>(rigs,models[group.Key]);
            var slots=model.Submeshes.Select(m=>m.MaterialSlotName).ToArray();
            if(slots.Any(s=>!colors.ContainsKey(s)))
            {
                if(slots.Any(s=>s!="mtl_egypt_well1" && !colors.ContainsKey(s)))
                    throw new InvalidDataException("Missing texture on "+group.Key);
                Untextured+=group.Count();
                continue;
            }
            var materials=slots.Select(Color).ToArray();
            var mesh=world.Mesh(model);
            foreach(var item in group)
            {
                var entity=world.Place("cod2/"+item.Model+"/"+item.Index,mesh,materials,item.Pose*Basis);
                Placed++;
                if(item.Name=="intro_door")doorClosed=entity;
                if(item.Name=="auto8498"){doorOpen=entity;entity.LayerMask=0;}
            }
        }
        if(doorClosed==null || doorOpen==null)throw new InvalidDataException("Missing intro door");
    }

    // moscow.gsc grab_gun_door: two distinct meshes change visibility in
    // the same tick as the collision is removed. There is no interpolation.
    internal void OpenDoor()
    {
        if(++DoorChanges!=1)throw new InvalidOperationException("Duplicate intro door event");
        if(doorClosed!=null)doorClosed.LayerMask=0;
        if(doorOpen!=null)doorOpen.LayerMask=1;
    }
}
