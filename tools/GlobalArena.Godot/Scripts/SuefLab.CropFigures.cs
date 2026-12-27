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
            // One pass over already resident faces; retain at most two
            // sufficiently large actual dry triangles per occupied tile.
            var patches=new Dictionary<PhysicalTacticalTileId,List<Face>>();
            foreach(var f in _faces)
            {
                if(!eligible.Contains(f.Tile)||!CropSurface(f))continue;
                if(!patches.TryGetValue(f.Tile,out var list))patches[f.Tile]=list=new();
                if(list.Count<2)list.Add(f);
                else
                {
                    int smallest=CropArea(list[0])<=CropArea(list[1])?0:1;
                    if(CropArea(f)>CropArea(list[smallest]))list[smallest]=f;
                }
            }
            if(patches.Count==0)return;
            if(_cropMesh is null)
            {
                var atlas=GD.Load<Texture2D>("res://Assets/Units/ga-crop-study.svg");
                if(atlas is null||atlas.GetWidth()!=128||atlas.GetHeight()!=64)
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
            foreach(var pair in patches)
            {
                foreach(var f in pair.Value)
                {
                    var center=(f.A+f.B+f.C)/3f;
                    var lift=Vector3.Up*.014f;
                    // Patch lies strictly inside its real terrain triangle.
                    var a=center.Lerp(f.A,.78f)+lift;
                    var b=center.Lerp(f.B,.78f)+lift;
                    var c=center.Lerp(f.C,.78f)+lift;
                    Vertex(a,new(.53f,.04f));Vertex(b,new(.97f,.04f));Vertex(c,new(.75f,.96f));
                    CropPatchCount++;
                    if(near)
                    {
                        float size=Mathf.Clamp(Mathf.Sqrt(CropArea(f))*.38f,.045f,.18f);
                        var p=center+lift;
                        Card(p,Vector3.Right,size*.85f,size);
                        Card(p,Vector3.Back,size*.85f,size);
                    }
                }
                _cropTiles.Add(pair.Key);
            }
            ReplaceOwnedMesh(_cropMesh,tool.Commit());
        }

        internal void VerifyCropFigures(SuefPlayerSnapshot snapshot)
        {
            var allowed=snapshot.Workers.Where(w=>CivilianRole(w)==1).Select(w=>w.Tile).ToHashSet();
            if(_residentTiles is null||_source is null||!_cropTiles.IsSubsetOf(allowed)||
                !_cropTiles.IsSubsetOf(_residentTiles.Select(t=>t.Tile.State.Tile))||
                (_source.GeographyReview&&_cropTiles.Count!=0)||
                CropPatchCount<_cropTiles.Count||CropPatchCount>2*_cropTiles.Count||
                CropCardCount!=(_cropNear?2*CropPatchCount:0)||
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
