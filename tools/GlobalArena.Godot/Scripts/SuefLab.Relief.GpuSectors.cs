using Godot;
using GlobalArena.Simulation.Foundation;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private sealed partial class PlayerRelief
    {
        // Exact flat-normal subset only. Sloping faces continue through
        // the existing shared-normal mesh; no approximation of lighting.
        private const int FlatGpuVertexBudget=600_000;
        private readonly record struct FlatGpuVertex(Vector3 Anchor,float Height,Color Tint,float Selector);
        private sealed record FlatGpuSector(MeshInstance3D Node,FlatGpuVertex[] Vertices)
        {
            internal long LastUse;
        }
        private readonly Dictionary<(int,int,int),FlatGpuSector> _flatGpuSectors=new();
        // Keep transient grouping buffers only for the previous active
        // window. Reuse their backing arrays instead of repeatedly growing
        // a list for every sector on every reanchor.
        private readonly Dictionary<(int,int,int),List<FlatGpuVertex>> _flatGpuScratch=new();
        private long _flatGpuScratchHits;
        private int _flatGpuScratchCapacity;
        internal long FlatGpuScratchHits=>_flatGpuScratchHits;
        internal bool FlatGpuScratchBounded=>_flatGpuScratchCapacity<=2*FlatGpuVertexBudget;
        private void TrimFlatGpuScratch()
        {
            foreach(var pair in _flatGpuScratch.Where(p=>p.Value.Count==0).ToArray())
                _flatGpuScratch.Remove(pair.Key);
            _flatGpuScratchCapacity=_flatGpuScratch.Values.Sum(v=>v.Capacity);
            if(_flatGpuScratchCapacity>2*FlatGpuVertexBudget)
            {
                _flatGpuScratch.Clear();_flatGpuScratchCapacity=0;
            }
        }
        private readonly ShaderMaterial _flatGpuMaterial;
        private bool[] _flatGpuMask=Array.Empty<bool>();
        private long _flatGpuWindow,_flatGpuHits,_flatGpuUploads,_flatGpuEvictions;
        private long _flatGpuReusedVertices,_flatGpuUploadedVertices;
        private int _flatGpuRetained,_flatGpuActive;
        private long _terrainUploadedVertices;
        internal bool FlatGpuSectorsEnabled{get;set;}=true;
        internal long TerrainUploadedVertices=>_terrainUploadedVertices;
        internal long FlatGpuHits=>_flatGpuHits;
        internal int FlatGpuActive=>_flatGpuActive;
        internal string FlatGpuTelemetry=>$"hits={_flatGpuHits} uploads={_flatGpuUploads} reused_vertices={_flatGpuReusedVertices} uploaded_vertices={_flatGpuUploadedVertices} evictions={_flatGpuEvictions} active_vertices={_flatGpuActive} retained_vertices={_flatGpuRetained} budget={FlatGpuVertexBudget} total_terrain_uploaded_vertices={_terrainUploadedVertices} scratch_hits={_flatGpuScratchHits} scratch_capacity={_flatGpuScratchCapacity}";

        private void RemoveFlatGpuSector((int,int,int) key)
        {
            var sector=_flatGpuSectors[key];
            sector.Node.Visible=false;
            ReplaceOwnedMesh(sector.Node,null);
            sector.Node.QueueFree();
            _flatGpuRetained-=sector.Vertices.Length;
            _flatGpuSectors.Remove(key);
        }

        private void ClearFlatGpuSectors()
        {
            foreach(var key in _flatGpuSectors.Keys.ToArray())RemoveFlatGpuSector(key);
            _flatGpuActive=0;_flatGpuScratch.Clear();_flatGpuScratchCapacity=0;
        }

        private static ArrayMesh BuildFlatGpuSector(FlatGpuVertex[] rows)
        {
            int count=rows.Length;
            var vertices=new Vector3[count];var normals=new Vector3[count];
            var colors=new Color[count];var uv=new Vector2[count];var uv2=new Vector2[count];
            for(int i=0;i<count;i++)
            {
                var r=rows[i];
                // The shader reads the canonical anchor from the existing
                // UV contract. Y is already the calibrated local height.
                vertices[i]=new(r.Anchor.X,r.Height,r.Anchor.Z);
                normals[i]=Vector3.Up;colors[i]=r.Tint;
                uv[i]=new(r.Selector,r.Anchor.X);uv2[i]=new(r.Anchor.Y,r.Anchor.Z);
            }
            using var arrays=new global::Godot.Collections.Array();arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex]=vertices;arrays[(int)Mesh.ArrayType.Normal]=normals;
            arrays[(int)Mesh.ArrayType.Color]=colors;arrays[(int)Mesh.ArrayType.TexUV]=uv;
            arrays[(int)Mesh.ArrayType.TexUV2]=uv2;
            var mesh=new ArrayMesh();mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
            return mesh;
        }

        private void SubmitTerrain(SuefPlayerMap source,Dictionary<Vector3,Vector3> normals)
        {
            // Qualify the actual manual G96 relief profiles first, not
            // gameplay or the legacy material/mesh diagnostic profiles.
            if(!FlatGpuSectorsEnabled||!source.GeographyReview||!source.CalibratedRelief||_scopedRelief is null||
                System.Environment.GetEnvironmentVariable("GA_SUEF_RELIEF_PROFILE") is null||
                System.Environment.GetEnvironmentVariable("GA_SUEF_FLAT_GPU_SECTORS")=="0")
            {
                ClearFlatGpuSectors();ReplaceOwnedMesh(_mesh,BuildReliefMesh(normals));_terrainUploadedVertices+=(long)_faces.Count*3;return;
            }

            _flatGpuWindow++;
            if(_flatGpuMask.Length<_faces.Count)Array.Resize(ref _flatGpuMask,_faces.Count);
            Array.Clear(_flatGpuMask,0,_faces.Count);
            var groups=_flatGpuScratch;
            foreach(var rows in groups.Values)rows.Clear();
            bool Up(Vector3 p)=>normals.TryGetValue(p,out var n)&&n.X==0f&&n.Z==0f&&n.Y>0f;
            int eligible=0;
            for(int i=0;i<_faces.Count;i++)
            {
                var f=_faces[i];
                if(f.Wall||f.A.Y!=f.B.Y||f.A.Y!=f.C.Y||!Up(f.A)||!Up(f.B)||!Up(f.C))continue;
                var tile=_scopedRelief.Tiles[f.Tile.FineStrategicCellId];
                var key=BankSectorKey(V(tile.Center));
                if(!groups.TryGetValue(key,out var rows))groups.Add(key,rows=new());
                else if(rows.Count==0)_flatGpuScratchHits++;
                float selector=f.ShoreBed?-1f:f.LandRock?-3f:f.Water?1f:0f;
                rows.Add(new(f.TA,f.A.Y,f.CA,selector));rows.Add(new(f.TB,f.B.Y,f.CB,selector));
                rows.Add(new(f.TC,f.C.Y,f.CC,selector));_flatGpuMask[i]=true;eligible+=3;
                if(eligible>FlatGpuVertexBudget)break;
            }
            if(eligible==0||eligible>FlatGpuVertexBudget)
            {
                ClearFlatGpuSectors();ReplaceOwnedMesh(_mesh,BuildReliefMesh(normals));_terrainUploadedVertices+=(long)_faces.Count*3;return;
            }
            TrimFlatGpuScratch();
            // In the rare over-capacity case trimming may release all
            // lists. Use the conventional complete submission instead.
            if(groups.Count==0)
            {
                ClearFlatGpuSectors();ReplaceOwnedMesh(_mesh,BuildReliefMesh(normals));_terrainUploadedVertices+=(long)_faces.Count*3;return;
            }
            float tilePixels=Math.Max(2f,_meshScale*1.1f/source.Physical.M);
            float factor=_meshScale/tilePixels/(source.Physical.M/1.1f);
            _flatGpuMaterial.SetShaderParameter("canonical_east",_meshNorth.Cross(_meshCenter).Normalized());
            _flatGpuMaterial.SetShaderParameter("canonical_north",_meshNorth);
            _flatGpuMaterial.SetShaderParameter("canonical_factor",factor);
            // CPU culling must enclose shader-projected vertices. This
            // conservative bound applies only to already selected sectors.
            float bound=Math.Max(512f,2f*ReliefHeightPixels(source,_meshScale,true)/tilePixels+512f);
            var aabb=new Aabb(Vector3.One*-bound,Vector3.One*(2f*bound));
            foreach(var entry in _flatGpuSectors.Values)entry.Node.Visible=false;
            foreach(var pair in groups)
            {
                if(_flatGpuSectors.TryGetValue(pair.Key,out var cached)&&System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pair.Value).SequenceEqual(cached.Vertices.AsSpan()))
                {
                    _flatGpuHits++;_flatGpuReusedVertices+=cached.Vertices.Length;
                }
                else
                {
                    if(cached is not null)RemoveFlatGpuSector(pair.Key);
                    var payload=pair.Value.ToArray();
                    var node=new MeshInstance3D{MaterialOverride=_flatGpuMaterial,CustomAabb=aabb};
                    node.Mesh=BuildFlatGpuSector(payload);
                    _viewport.AddChild(node);
                    cached=new(node,payload);
                    _flatGpuSectors.Add(pair.Key,cached);_flatGpuRetained+=payload.Length;_flatGpuUploads++;_flatGpuUploadedVertices+=payload.Length;_terrainUploadedVertices+=payload.Length;
                }
                cached.LastUse=_flatGpuWindow;cached.Node.CustomAabb=aabb;cached.Node.Visible=true;
            }
            foreach(var pair in _flatGpuSectors.Where(p=>p.Value.LastUse!=_flatGpuWindow)
                .OrderBy(p=>p.Value.LastUse).ThenBy(p=>p.Key).ToArray())
            {
                if(_flatGpuRetained<=FlatGpuVertexBudget)break;
                RemoveFlatGpuSector(pair.Key);_flatGpuEvictions++;
            }
            _flatGpuActive=eligible;
            ReplaceOwnedMesh(_mesh,BuildReliefMesh(normals,_flatGpuMask,eligible/3));
            _terrainUploadedVertices+=(long)_faces.Count*3-eligible;
            if(_flatGpuRetained>FlatGpuVertexBudget)
                throw new InvalidOperationException("Flat GPU sector budget exceeded.");
        }

        internal void VerifyFlatGpuSubmission()
        {
            if(_flatGpuActive<=0)throw new InvalidOperationException("No qualifying flat GPU sectors.");
            int active=0;
            foreach(var sector in _flatGpuSectors.Values.Where(s=>s.Node.Visible))
            {
                var mesh=sector.Node.Mesh??throw new InvalidOperationException("Missing resident GPU sector.");
                using var arrays=mesh.SurfaceGetArrays(0);
                var positions=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var uv=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                var uv2=arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
                if(positions.Length!=sector.Vertices.Length)throw new InvalidOperationException("Sector vertex count differs.");
                for(int i=0;i<positions.Length;i++)
                {
                    var r=sector.Vertices[i];
                    if(positions[i].Y!=r.Height||uv[i]!=new Vector2(r.Selector,r.Anchor.X)||
                        uv2[i]!=new Vector2(r.Anchor.Y,r.Anchor.Z))
                        throw new InvalidOperationException("Canonical GPU vertex payload changed.");
                }
                active+=positions.Length;
            }
            if(active!=_flatGpuActive||active+(_mesh.Mesh is ArrayMesh fallback?fallback.SurfaceGetArrayLen(0):0)!=_faces.Count*3||
                _flatGpuRetained>FlatGpuVertexBudget)
                throw new InvalidOperationException("Flat GPU sectors lost or duplicated terrain.");
        }
    }
}
