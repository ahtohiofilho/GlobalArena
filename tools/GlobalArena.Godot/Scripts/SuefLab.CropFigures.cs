using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private sealed partial class PlayerRelief
    {
        // One batched textured mesh for all cultivated plots. No plant
        // nodes, collision, animation or change to the canonical terrain.
        private MeshInstance3D? _cropMesh;
        private IReadOnlyList<ResidentTile>? _cropResidents;
        private SuefPlayerMap? _cropSource;
        private ulong _cropTurn;
        private bool _cropNear;
        private readonly HashSet<PhysicalTacticalTileId> _cropTiles=new();
        internal int CropTileCount=>_cropTiles.Count;
        internal int CropCardCount{get;private set;}
        internal int CropPatchCount{get;private set;}
        internal long CropUpdates{get;private set;}

        private static float CropArea(Face f)
            =>Mathf.Abs((f.B.X-f.A.X)*(f.C.Z-f.A.Z)-(f.B.Z-f.A.Z)*(f.C.X-f.A.X));
        private static bool CropSurface(Face f)=>!f.Water&&!f.Wall&&!f.ShoreBed&&CropArea(f)>1e-6f;

        private void ClearCropFigures()
        {
            if(_cropMesh is not null)ReplaceOwnedMesh(_cropMesh,null);
            _cropResidents=null;_cropSource=null;_cropTiles.Clear();CropPatchCount=CropCardCount=0;
        }

        internal void SyncCropFigures(SuefPlayerSnapshot snapshot,float zoom)
        {
            bool near=zoom>=.65f;
            if(ReferenceEquals(_cropSource,_source)&&ReferenceEquals(_cropResidents,_residentTiles)&&
                _cropTurn==snapshot.Turn&&_cropNear==near)return;
            ClearCropFigures();
            _cropSource=_source;_cropResidents=_residentTiles;_cropTurn=snapshot.Turn;_cropNear=near;
            CropUpdates++;
            if(_source is null||_source.GeographyReview||_source.FaultReview is not null||_residentTiles is null)return;
            // Agriculture capital is not a crop. Only accepted producing
            // workers disclose cultivated plots in this first own-player slice.
            var eligible=snapshot.Workers.Where(w=>CivilianRole(w)==1).Select(w=>w.Tile).ToHashSet();
            eligible.IntersectWith(_residentTiles.Where(t=>!Water(t.Tile.State.Terrain)).Select(t=>t.Tile.State.Tile));
            if(eligible.Count==0)return;
            // A fixed plot footprint per activity, not per unit of capital.
            // Use one common XZ rectangle and clip it against each actual
            // dry terrain face so the texture is continuous across sectors.
            var plots=new Dictionary<PhysicalTacticalTileId,(Vector3 Center,float Half)>();
            foreach(var tile in _residentTiles)
            {
                if(!eligible.Contains(tile.Tile.State.Tile))continue;
                float radius=tile.Polygon.Min(v=>new Vector2(v.X-tile.Center.X,v.Z-tile.Center.Z).Length());
                if(radius>.001f)plots[tile.Tile.State.Tile]=(tile.Center,radius*.70f);
            }
            var patches=new Dictionary<PhysicalTacticalTileId,List<Face>>();
            foreach(var f in _faces)
            {
                if(!plots.ContainsKey(f.Tile)||!CropSurface(f))continue;
                if(!patches.TryGetValue(f.Tile,out var list))patches[f.Tile]=list=new();
                list.Add(f);
            }
            if(patches.Count==0)return;
            if(_cropMesh is null)
            {
                var atlas=GD.Load<Texture2D>("res://Assets/Units/ga-crop-study.svg");
                if(atlas is null||atlas.GetWidth()!=256||atlas.GetHeight()!=128)
                    throw new InvalidOperationException("Missing agricultural sprite atlas.");
                _cropMesh=new MeshInstance3D{
                    CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                    MaterialOverride=new StandardMaterial3D{
                        AlbedoTexture=atlas,
                        Transparency=BaseMaterial3D.TransparencyEnum.AlphaScissor,
                        AlphaScissorThreshold=.5f,
                        CullMode=BaseMaterial3D.CullModeEnum.Disabled,
                        ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
                        TextureFilter=BaseMaterial3D.TextureFilterEnum.Linear}};
                _viewport.AddChild(_cropMesh);
            }
            using var tool=new SurfaceTool();tool.Begin(Mesh.PrimitiveType.Triangles);
            void Vertex(Vector3 p,Vector2 uv){tool.SetUV(uv);tool.AddVertex(p);}
            void Card(Vector3 p,Vector3 axis,float width,float height)
            {
                var a=p-axis*width*.5f;var b=p+axis*width*.5f;
                var c=b+Vector3.Up*height;var d=a+Vector3.Up*height;
                var u=new Vector2(.008f,.98f);var v=new Vector2(.49f,.98f);
                var w=new Vector2(.49f,.02f);var x=new Vector2(.008f,.02f);
                Vertex(a,u);Vertex(b,v);Vertex(c,w);Vertex(a,u);Vertex(c,w);Vertex(d,x);
                CropCardCount++;
            }
            static List<Vector3> Clip(List<Vector3> input,bool x,float bound,bool greater)
            {
                var output=new List<Vector3>();
                if(input.Count==0)return output;
                float Axis(Vector3 p)=>x?p.X:p.Z;
                bool Inside(Vector3 p)=>greater?Axis(p)>=bound:Axis(p)<=bound;
                var previous=input[^1];
                foreach(var current in input)
                {
                    if(Inside(current)!=Inside(previous))
                        output.Add(previous.Lerp(current,(bound-Axis(previous))/(Axis(current)-Axis(previous))));
                    if(Inside(current))output.Add(current);
                    previous=current;
                }
                return output;
            }
            static float? Ground(Face f,float x,float z)
            {
                float dx=f.B.X-f.A.X,dz=f.B.Z-f.A.Z;
                float ex=f.C.X-f.A.X,ez=f.C.Z-f.A.Z;
                float det=dx*ez-dz*ex;
                if(Mathf.Abs(det)<1e-6f)return null;
                float u=((x-f.A.X)*ez-(z-f.A.Z)*ex)/det;
                float v=(dx*(z-f.A.Z)-dz*(x-f.A.X))/det;
                if(u<-.0001f||v<-.0001f||u+v>1.0001f)return null;
                return f.A.Y+u*(f.B.Y-f.A.Y)+v*(f.C.Y-f.A.Y);
            }
            foreach(var pair in patches)
            {
                var (center,half)=plots[pair.Key];
                float left=center.X-half,right=center.X+half,top=center.Z-half,bottom=center.Z+half;
                var lift=Vector3.Up*.014f;
                int prior=CropPatchCount;
                Vector2 UV(Vector3 p)=>new(.512f+.476f*(p.X-left)/(2f*half),
                    .016f+.968f*(p.Z-top)/(2f*half));
                foreach(var f in pair.Value)
                {
                    var polygon=Clip(Clip(Clip(Clip(new List<Vector3>{f.A,f.B,f.C},
                        true,left,true),true,right,false),false,top,true),false,bottom,false);
                    for(int i=1;i+1<polygon.Count;i++)
                    {
                        var a=polygon[0];var b=polygon[i];var c=polygon[i+1];
                        if(Mathf.Abs((b.X-a.X)*(c.Z-a.Z)-(b.Z-a.Z)*(c.X-a.X))<1e-7f)continue;
                        Vertex(a+lift,UV(a));Vertex(b+lift,UV(b));Vertex(c+lift,UV(c));
                        CropPatchCount++;
                    }
                }
                if(CropPatchCount==prior)continue;
                _cropTiles.Add(pair.Key);
                if(!near)continue;
                // A bounded 4x4 field pattern, with the central worker
                // standing space left open. Crossed cards share one batch.
                float height=Mathf.Clamp(half*.29f,.05f,.16f);
                for(int row=0;row<4;row++)
                    for(int col=0;col<4;col++)
                    {
                        if((row is 1 or 2)&&(col is 1 or 2))continue;
                        float x=left+(col+.5f)*half*.5f,z=top+(row+.5f)*half*.5f;
                        float? ground=null;
                        foreach(var f in pair.Value)
                            if(Ground(f,x,z) is { } y&&(ground is null||y>ground.Value))ground=y;
                        if(ground is null)continue;
                        var p=new Vector3(x,ground.Value,z)+lift;
                        Card(p,Vector3.Right,half*.47f,height);
                        Card(p,Vector3.Back,half*.47f,height);
                    }
            }
            ReplaceOwnedMesh(_cropMesh,CropPatchCount==0?null:tool.Commit());
        }

        internal void VerifyCropFigures(SuefPlayerSnapshot snapshot)
        {
            var allowed=snapshot.Workers.Where(w=>CivilianRole(w)==1).Select(w=>w.Tile).ToHashSet();
            if(_residentTiles is null||_source is null||!_cropTiles.IsSubsetOf(allowed)||
                !_cropTiles.IsSubsetOf(_residentTiles.Select(t=>t.Tile.State.Tile))||
                (_source.GeographyReview&&_cropTiles.Count!=0)||
                CropPatchCount<_cropTiles.Count||CropCardCount%2!=0||
                CropCardCount>(_cropNear?24*_cropTiles.Count:0)||
                ((_cropMesh?.Mesh is null)!=(CropPatchCount==0)))
                throw new InvalidOperationException("Agricultural visual scope or triangle budget failed.");
            if(_cropMesh?.Mesh is { } mesh)
            {
                using var arrays=mesh.SurfaceGetArrays(0);
                if(arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length!=3*CropPatchCount+6*CropCardCount)
                    throw new InvalidOperationException("Agricultural mesh budget mismatch.");
            }
        }
    }
}
