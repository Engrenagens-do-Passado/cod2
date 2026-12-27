using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using helengine;
using helengine.character.runtime;

namespace Cod2;

// CoD2 PC IBSP 4. The bake accepts only the source revisions checked locally.
// The output contains geometry for the Helengine character solver, in BSP units.
internal sealed class Contatos
{
    // CoD2MP_s.exe sub_4f7f50 and sub_4f9880, pm_type < 6.
    const int PlayerMask=0x02810011;
    const uint Magic=0x31433248; // H2C1
    static readonly Dictionary<string,string> Sources=new(StringComparer.Ordinal)
    {
        ["moscow"]="5c2fb41e139f7a5ffcffb7659be7f9c7b305c338f46609380f38cf3839029758",
        ["demolition"]="e415df825467e98dac182473545f43ffdbef2164fe5f8ee2e492bda243b02d0b",
        ["tankhunt"]="71ef865c7a4a87122317f1cf4f77692e6442eae6ffc146180680430805426c31",
        ["trainyard"]="6561dc09eafe4d29671882a3edd672c15ceb554bb49ac5742467486df65ce7c7"
    };

    readonly record struct Face(Vector3 Normal,float Distance)
    {
        public double Offset(Vector3 vertex)=>
            (double)Normal.X*vertex.X+(double)Normal.Y*vertex.Y+(double)Normal.Z*vertex.Z-Distance;
    }

    readonly record struct Tri(Vector3 A,Vector3 B,Vector3 C);
    readonly List<Tri> mesh=[];
    readonly byte[] bytes;
    readonly string map;
    int brushes,patches,recovered,orphanPartitions;

    int I(int at)=>BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at));
    int U(int at)=>BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at));
    float F(int at)=>BitConverter.Int32BitsToSingle(I(at));
    Vector3 V(int at)=>new(F(at),F(at+4),F(at+8));
    int At(int lump)=>I(12+8*lump);
    int Count(int lump,int stride)
    {
        int length=I(8+8*lump);
        if(length<0 || length%stride!=0 || At(lump)<320 || At(lump)>bytes.Length-length)
            throw new InvalidDataException("IBSP block "+lump);
        return length/stride;
    }

    bool IsSolid(int material)=>(I(At(0)+72*material+68)&PlayerMask)!=0;

    Contatos(string map,string source)
    {
        this.map=map;
        bytes=File.ReadAllBytes(source);
        if(!Sources.TryGetValue(map,out string? expected) ||
           Convert.ToHexStringLower(SHA256.HashData(bytes))!=expected ||
           !bytes.AsSpan(0,4).SequenceEqual("IBSP"u8) || I(4)!=4)
            throw new InvalidDataException("Unrecognized CoD2 IBSP map revision");
    }

    // Brush side records 0..5 store axial extents directly. Additional sides
    // reference the shared planes. Clip each face to all remaining half-spaces.
    void Brush(int side,int count)
    {
        Vector3 min=new(F(side),F(side+16),F(side+32));
        Vector3 max=new(F(side+8),F(side+24),F(side+40));
        var planes=new Face[count];
        for(int j=0;j<3;j++)
        {
            var axis=j==0?Vector3.UnitX:j==1?Vector3.UnitY:Vector3.UnitZ;
            planes[2*j]=new(-axis,-min[j]);
            planes[2*j+1]=new(axis,max[j]);
        }
        for(int j=6;j<count;j++)
        {
            int p=At(4)+16*I(side+8*j);
            planes[j]=new(V(p),F(p+12));
        }
        Vector3 center=(min+max)*.5f;
        float size=Vector3.Distance(min,max)+1;
        var poly=new List<Vector3>(16);
        var next=new List<Vector3>(16);
        foreach(var face in planes)
        {
            Vector3 n=face.Normal;
            Vector3 h=center-(float)face.Offset(center)*n/n.LengthSquared();
            Vector3 x=Vector3.Normalize(Vector3.Cross(n,Math.Abs(n.Z)<.9?Vector3.UnitZ:Vector3.UnitX))*size;
            Vector3 y=Vector3.Cross(n,x);
            poly.Clear();
            poly.Add(h-x-y);poly.Add(h+x-y);poly.Add(h+x+y);poly.Add(h-x+y);
            foreach(var other in planes)
            {
                if(poly.Count<3)break;
                if(face==other)continue;
                next.Clear();
                var prev=poly[^1];double a=other.Offset(prev);
                foreach(var point in poly)
                {
                    double b=other.Offset(point);
                    if((a>0)!=(b>0))next.Add(prev+(point-prev)*(float)(a/(a-b)));
                    if(b<=0)next.Add(point);
                    prev=point;a=b;
                }
                (poly,next)=(next,poly);
            }
            for(int j=2;j<poly.Count;j++)
            {
                var a=poly[0];var b=poly[j-1];var c=poly[j];
                if(Vector3.Cross(b-a,c-a).LengthSquared()>1e-9f)mesh.Add(new(a,b,c));
            }
        }
    }

    void WorldBrushes()
    {
        int model=At(35);
        int start=I(model+40),count=I(model+44);
        if(start!=0 || count>Count(6,4))throw new InvalidDataException("worldspawn brush range");
        int side=At(5);
        for(int j=0;j<count;j++)
        {
            int p=At(6)+4*j;
            int size=U(p);
            if(IsSolid(U(p+2)))
            {
                Brush(side,size);
                brushes++;
            }
            side+=size*8;
        }
    }

    // Some individual collision vertex tests have a sentinel of -1. The three
    // stored plane equations still specify the exact boundary at (u,v) of
    // (0,0), (1,0), (0,1), respectively. Recover that intersection only.
    Vector3 Vertex(int tri,int index)
    {
        int id=I(tri+48+4*index);
        if(id>=0)return V(At(29)+id*16+4);
        if(id!=-1)throw new InvalidDataException("collision vertex index");
        var a=V(tri);var b=V(tri+16);var c=V(tri+32);
        var bc=Vector3.Cross(b,c);
        float det=Vector3.Dot(a,bc);
        if(MathF.Abs(det)<1e-12f)throw new InvalidDataException("degenerate collision coordinates");
        recovered++;
        return (bc*F(tri+12)+Vector3.Cross(c,a)*(F(tri+28)+(index==1?1:0))+
            Vector3.Cross(a,b)*(F(tri+44)+(index==2?1:0)))/det;
    }

    void Terrain()
    {
        int[] material=Enumerable.Repeat(-1,Count(33,12)).ToArray();
        int bounds=Count(34,32);
        for(int j=0;j<bounds;j++)
        {
            int node=At(34)+j*32;
            if(U(node+26)!=0)continue;
            int part=I(node+28),m=U(node+24);
            if(material[part]!=-1 && material[part]!=m)throw new InvalidDataException("partition material");
            material[part]=m;
        }
        int covered=0;
        for(int i=0;i<material.Length;i++)
        {
            int p=At(33)+12*i;
            int first=I(p+4),count=bytes[p+2];
            if(first!=covered)throw new InvalidDataException("terrain coverage");
            covered+=count;
            // Trainyard partitions 33, 4262 and 5245 have no leaf references.
            // There is no contents mask for them. Leave them out explicitly.
            if(material[i]<0)
            {
                if(map!="trainyard" || i is not (33 or 4262 or 5245))
                    throw new InvalidDataException("missing AABB material "+i);
                orphanPartitions++;
                continue;
            }
            if(!IsSolid(material[i]))continue;
            for(int j=first;j<covered;j++)
            {
                int tri=At(31)+j*72;
                var a=Vertex(tri,0);var b=Vertex(tri,1);var c=Vertex(tri,2);
                var normal=new Face(V(tri),F(tri+12));
                if(Math.Abs(normal.Offset(a))>.05 || Math.Abs(normal.Offset(b))>.05 || Math.Abs(normal.Offset(c))>.05)
                    throw new InvalidDataException("collision plane mismatch at "+j);
                if(Vector3.Dot(normal.Normal,Vector3.Cross(b-a,c-a))<0)(b,c)=(c,b);
                mesh.Add(new(a,b,c));patches++;
            }
        }
        if(covered!=Count(31,72))throw new InvalidDataException("terrain triangle count");
    }

    public static void Bake(string map,string input,string output)
    {
        var cook=new Contatos(map,input);
        cook.WorldBrushes();
        cook.Terrain();
        using var writer=new BinaryWriter(new FileStream(output,FileMode.CreateNew,FileAccess.Write));
        writer.Write(Magic);
        writer.Write(Convert.FromHexString(Sources[cook.map]));
        writer.Write(PlayerMask);writer.Write(cook.mesh.Count);
        void Write(Vector3 p){writer.Write(p.X);writer.Write(p.Y);writer.Write(p.Z);}
        foreach(var tri in cook.mesh){Write(tri.A);Write(tri.B);Write(tri.C);}
        Console.WriteLine($"COD2_CONTACTS {map} {cook.brushes} world brushes, {cook.patches} terrain faces, {cook.recovered} implicit vertices, {cook.mesh.Count} triangles, {cook.orphanPartitions} unreferenced partitions");
    }

    // Preserve only authored transforms. Dynamic objects need script bindings
    // in the game before they can take part in the scene.
    public static void Instances(string map,string input,string output)
    {
        var cook=new Contatos(map,input);
        string text=Encoding.Latin1.GetString(cook.bytes,cook.At(37),cook.Count(37,1));
        var instances=new List<XModels.Instance>();
        int index=0;
        foreach(Match entity in Regex.Matches(text,@"\{([^}]+)\}"))
        {
            int id=index++;
            var values=new Dictionary<string,string>();
            foreach(Match pair in Regex.Matches(entity.Groups[1].Value,"\"([^\"]+)\"\\s+\"([^\"]*)\""))
                values[pair.Groups[1].Value]=pair.Groups[2].Value;
            string Value(string key,string fallback="")=>values.GetValueOrDefault(key,fallback);
            string kind=Value("classname"),name=Value("targetname"),model=Value("model");
            if(kind!="misc_model" && (map!="moscow" || kind!="weapon_mosin_nagant" &&
                name is not ("intro_truck" or "intro_door" or "auto8498" or "handgun" or "hightarget_bear" or "lowtarget_bear")))continue;
            if(!Regex.IsMatch(model,@"\Axmodel/[a-zA-Z0-9_-]+\z"))throw new InvalidDataException(model);
            float[] V(string key)=>Value(key,"0 0 0").Split(' ',StringSplitOptions.RemoveEmptyEntries)
                .Select(n=>float.Parse(n)).ToArray();
            instances.Add(new(id,kind,model[7..],name,Value("target"),V("origin"),V("angles"),float.Parse(Value("modelscale","1"))));
        }
        var data=new XModels.Package(map,Sources[map],instances.ToArray());
        Validate(data,map);
        using var stream=new FileStream(output,FileMode.CreateNew,FileAccess.Write);
        JsonSerializer.Serialize(stream,data);
        Console.WriteLine($"COD2_INSTANCES {map} {instances.Count} instances, {instances.Select(e=>e.Model).Distinct().Count()} meshes");
    }

    internal static void Validate(XModels.Package package,string map)
    {
        int count=map switch {"moscow"=>768,"demolition"=>1674,"tankhunt"=>845,"trainyard"=>1499,_=>0};
        if(package.Map!=map || package.SourceSha256!=Sources[map] ||
            package.Entries.Count(e=>e.Kind=="misc_model")!=count ||
            package.Entries.Any(e=>e.Origin.Length!=3 || e.Angles.Length!=3 || e.Scale<=0 ||
                !float.IsFinite(e.Scale) || e.Origin.Any(n=>!float.IsFinite(n)) || e.Angles.Any(n=>!float.IsFinite(n))))
            throw new InvalidDataException("Unrecognized instance list");
    }

    public static StaticTriangleScene Load(string map,string input)
    {
        using var reader=new BinaryReader(File.OpenRead(input));
        if(reader.ReadUInt32()!=Magic || !reader.ReadBytes(32).SequenceEqual(Convert.FromHexString(Sources[map]))
            || reader.ReadInt32()!=PlayerMask)throw new InvalidDataException("collision map revision");
        int count=reader.ReadInt32();
        if(count<=0 || count*36L+44!=reader.BaseStream.Length)throw new InvalidDataException("collision length");
        var world=new StaticTriangleScene();
        float3 Read()=>Partida.Map(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
        for(int i=0;i<count;i++)world.Add([Read(),Read(),Read()],[0,1,2]);
        return world;
    }
}
