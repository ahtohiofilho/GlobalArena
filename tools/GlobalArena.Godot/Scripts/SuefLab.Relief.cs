using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private void ToggleRelief()
    {
        _reliefMode=!_reliefMode;
        _dragging=false;_dragMoved=false;_hoverTile=null;_moveArmed=false;
        // Initialize outside Draw when possible. No new game or map query.
        if(ReliefActive)EnsurePlayerRelief();
        RequestMapRedraw();
        _status.Text=_reliefMode?"Experimental 45° relief: H adjusts height; P compares palettes; V reverts.":"Flat tactical view restored.";
    }

    private void ToggleReliefVegetation()
    {
        if(!ReliefActive)return;
        EnsurePlayerRelief();
        _playerRelief!.ToggleVegetation();
        _status.Text=_playerRelief.Vegetation?"Tactical vegetation enabled (B).":"Tactical vegetation hidden (B).";
        RequestMapRedraw();
    }

    private void ToggleReliefPerspective()
    {
        if(!ReliefActive)return;
        EnsurePlayerRelief();
        _dragging=false;_dragMoved=false;_hoverTile=null;
        _playerRelief!.TogglePerspective();
        RequestMapRedraw();
        _status.Text=_playerRelief.Perspective?"Experimental aerial perspective (F7 compares).":"Orthographic relief restored (F7 compares).";
    }

    private void ToggleCoastalMaterial()
    {
        if(!ReliefActive||DisplayMap.FaultReview is null)return;
        EnsurePlayerRelief();
        _playerRelief!.ToggleCoastalMaterial();
        _status.Text=_playerRelief.CoastalBeach?"C: canonical sand / exposed bedrock.":"C: legacy adjacent-land comparison.";
        RequestMapRedraw();
    }

    private void EnsurePlayerRelief()
    {
        if(_playerRelief is null)_playerRelief=new PlayerRelief(_canvas);
    }

    private LocalView ReliefPresentation()
    {
        using var perf=_perf.Measure(PerfPhase.Relief);
        EnsurePlayerRelief();
        return _playerRelief!.Frame(DisplayMap,_canvas.Size,_navigation.Center(NorthAxis),ViewNorth(_navigation),
            _tacticalZoom,Project,_perf);
    }

    // A presentation adapter over the existing disclosed map, never the
    // prepared world. There is no alternate player or hidden geography.
    private sealed partial class PlayerRelief
    {
        private readonly SubViewport _viewport;
        private readonly Camera3D _camera;
        private readonly MeshInstance3D _mesh,_candidateRiverMesh;
        private readonly ShaderMaterial _riverWaterMaterial,_riverDiagnosticMaterial;
        private readonly MultiMeshInstance3D _trunks,_conifers,_broadleaf;
        private sealed record TreeSite(PhysicalTacticalTileId Tile,Vector3 Ground,float Scale,float Rotation,bool Broadleaf,Color Tint);
        private readonly List<TreeSite> _trees=new();
        private bool _vegetation=true;
        internal bool Vegetation=>_vegetation;
        internal bool Perspective{get;private set;}
        // Operator-homologated coastal material; retain C as a legacy
        // comparison in the prepared fault viewer, not a world rule.
        internal bool CoastalBeach{get;private set;}=true;
        internal int ExposedSandFaces{get;private set;}
        internal int ExposedRockFaces{get;private set;}
        internal int SlopeSuppressedTrees{get;private set;}
        internal int SlopeTreeCandidates{get;private set;}
        internal void ToggleCoastalMaterial()
        {
            CoastalBeach=!CoastalBeach;
            _frame=null;
        }
        // A/B witness: all submitted geometry, normals, water/wall
        // flags, UVs and tile identities must remain identical.
        internal string CoastalGeometryWitness(bool includeTint=false)
        {
            using var hash=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            void Add(float x)=>hash.AppendData(BitConverter.GetBytes(x));
            void V3(Vector3 p){Add(p.X);Add(p.Y);Add(p.Z);}
            foreach(var f in _faces)
            {
                hash.AppendData(BitConverter.GetBytes(f.Tile.FineStrategicCellId.Value));
                V3(f.A);V3(f.B);V3(f.C);V3(f.Normal);V3(f.TA);V3(f.TB);V3(f.TC);
                Add(f.Water?1f:0f);Add(f.Wall?1f:0f);
                if(includeTint)
                {
                    Add(f.ShoreBed?1f:0f);Add(f.LandRock?1f:0f);
                    foreach(var tint in new[]{f.CA,f.CB,f.CC}){Add(tint.R);Add(tint.G);Add(tint.B);Add(tint.A);}
                }
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        internal int SubmittedShoreBedFaces=>_faces.Count(f=>f.ShoreBed);
        internal (int Rock,int Mixed,int Soil) VerifyLandSlopeMaterial()
        {
            var mesh=_mesh.Mesh??throw new InvalidOperationException("Missing terrain mesh.");
            using var arrays=mesh.SurfaceGetArrays(0);
            var selectors=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            var weights=arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            int rock=0,mixed=0,soil=0;
            for(int i=0;i<_faces.Count;i++)
            {
                var face=_faces[i];
                if(!face.LandRock)continue;
                if(face.Water||face.Wall||face.ShoreBed)throw new InvalidOperationException("Invalid land slope material.");
                for(int j=0;j<3;j++)
                {
                    if(selectors[i*3+j].X!=-3f||!float.IsFinite(weights[i*3+j].A)||
                        weights[i*3+j].A<0f||weights[i*3+j].A>1f)
                        throw new InvalidOperationException("Missing submitted land rock weight.");
                    float w=weights[i*3+j].A;
                    if(w>=.999f)rock++;
                    else if(w<=.001f)soil++;
                    else mixed++;
                }
            }
            return (rock,mixed,soil);
        }

        internal void VerifyShoreBedMaterial()
        {
            var rows=_faces.Where(f=>f.ShoreBed).ToArray();
            if(rows.Length==0||rows.Any(f=>f.Water||f.Wall||
                new[]{f.CA.A,f.CB.A,f.CC.A}.Any(w=>!float.IsFinite(w)||w<0f||w>1f))||
                !rows.Any(f=>Mathf.Max(f.CA.A,Mathf.Max(f.CB.A,f.CC.A))>=0.5f)||
                !rows.Any(f=>Mathf.Min(f.CA.A,Mathf.Min(f.CB.A,f.CC.A))<0.5f))
                throw new InvalidOperationException("Coastal bedrock field is missing or invalid.");
        }
        internal int VerifyFrozenExposedBed(StrategicCellId id,float stage)
        {
            var faces=_faces.Where(f=>f.Tile.FineStrategicCellId==id&&!f.Wall).ToArray();
            var exposed=faces.Where(f=>Mathf.Max(f.A.Y,Mathf.Max(f.B.Y,f.C.Y))>stage).ToArray();
            var snow=EnvironmentalTint(SuefTerrainKind.FrozenPlain);
            if(exposed.Length==0||exposed.Any(f=>f.Water||f.ShoreBed||f.CA!=snow||f.CB!=snow||f.CC!=snow))
                throw new InvalidOperationException("Exposed frozen bed is not snow-covered.");
            // The actual ice sheet must still exist at the solved plane
            // and retain its own ice tint instead of the land material.
            var ice=EnvironmentalTint(SuefTerrainKind.FrozenWater);
            if(!faces.Any(f=>!f.Water&&!f.ShoreBed&&f.A.Y==stage&&f.B.Y==stage&&f.C.Y==stage&&
                f.CA==ice&&f.CB==ice&&f.CC==ice))
                throw new InvalidOperationException("Frozen shoreline lost its ice plane.");
            return exposed.Length;
        }
        internal int VerifyFaultWallMaterial()
        {
            // Inspect the submitted mesh, not only its CPU face labels.
            var mesh=_mesh.Mesh??throw new InvalidOperationException("Missing fault surface mesh.");
            using var arrays=mesh.SurfaceGetArrays(0);
            var selectors=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            if(selectors.Length!=_faces.Count*3)
                throw new InvalidOperationException("Fault material vertex count mismatch.");
            int walls=0;
            for(int i=0;i<_faces.Count;i++)
            {
                var f=_faces[i];
                float expected=f.Wall?-2f:f.ShoreBed?-1f:f.LandRock?-3f:f.Water?1f:0f;
                for(int j=0;j<3;j++)
                    if(selectors[3*i+j].X!=expected)
                        throw new InvalidOperationException("Wrong submitted surface material selector.");
                if(!f.Wall)continue;
                if(f.Water||f.ShoreBed||f.LandRock)
                    throw new InvalidOperationException("Fault wall inherited an aquatic bed material.");
                walls++;
            }
            if(walls!=FaultWallFaces||walls==0)
                throw new InvalidOperationException("Fault scarp material was not submitted.");
            return walls;
        }
        internal int VerifyLakeFringeMesh(StrategicCellId ice,StrategicCellId land,StrategicEdgeId edge)
        {
            if(_scopedRelief is null||_frame is null)throw new InvalidOperationException("Missing scoped lake relief.");
            var stages=Enumerable.Range(0,4).Select(q=>_scopedRelief.LakeFringe[new(land,edge,q)]).ToArray();
            if(stages.Any(s=>!s.Frozen||s.LevelRaw!=stages[0].LevelRaw))
                throw new InvalidOperationException("Reported margin does not share frozen lake stage.");
            var source=_scopedRelief.Tiles[ice];var iceTint=ReliefTileColor(source);
            var plane=_faces.First(f=>f.Tile.FineStrategicCellId==ice&&!f.Wall&&!f.Water&&
                f.CA==iceTint&&f.CB==iceTint&&f.CC==iceTint&&f.A.Y==f.B.Y&&f.A.Y==f.C.Y);
            var fringe=_faces.Where(f=>f.Tile.FineStrategicCellId==land&&!f.Wall&&!f.Water&&
                f.CA==iceTint&&f.CB==iceTint&&f.CC==iceTint&&f.A.Y==plane.A.Y&&f.B.Y==plane.A.Y&&f.C.Y==plane.A.Y).ToArray();
            if(fringe.Length==0)throw new InvalidOperationException("Reported land fringe has no submitted ice at the actual stage.");
            var landRow=_frame.Tiles.Single(t=>t.Tile.State.Tile.FineStrategicCellId==land);
            var bank=_scopedRelief.Bank(land,edge);
            var iceRow=_frame.Tiles.Single(t=>t.Tile.State.Tile.FineStrategicCellId==ice);
            foreach(var corner in new[]{bank.From,bank.To})
            {
                int a=Array.IndexOf(landRow.Tile.Boundary.ToArray(),corner);
                int b=Array.IndexOf(iceRow.Tile.Boundary.ToArray(),corner);
                if(landRow.Polygon[a].DistanceTo(iceRow.Polygon[b])>0.01f)
                    throw new InvalidOperationException("Visible selection outline disagrees at wet shared corner.");
            }
            return fringe.Length;
        }
        private readonly Dictionary<SuefRetainedLakeFringe.LakeFace,(int Start,int Count,float Stage)> _candidateLakeTriangles=new();
        internal int VerifyCandidateLakeFace(SuefRetainedLakeFringe.LakeFace key,SuefLakeWetFaceGeometry.Face expected)
        {
            if(!_candidateLakeTriangles.TryGetValue(key,out var range)||range.Count!=expected.Polygon.Count-2)
                throw new InvalidOperationException("Candidate wet polygon not submitted exactly once.");
            var mesh=_mesh.Mesh??throw new InvalidOperationException("Missing candidate lake mesh.");
            using var arrays=mesh.SurfaceGetArrays(0);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var selectors=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            float stage=range.Stage;
            for(int i=range.Start;i<range.Start+range.Count;i++)
            {
                var f=_faces[i];
                if(f.Tile.FineStrategicCellId!=key.Cell||f.Water==expected.Frozen||f.Wall||f.ShoreBed||f.LandRock||
                    f.A.Y!=stage||f.B.Y!=stage||f.C.Y!=stage||
                    vertices[i*3]!=f.A||vertices[i*3+1]!=f.B||vertices[i*3+2]!=f.C||
                    Enumerable.Range(0,3).Any(j=>selectors[i*3+j].X!=(expected.Frozen?0f:1f)))
                    throw new InvalidOperationException("Candidate wet face mesh or phase differs from projection.");
            }
            return range.Count;
        }
        internal int SubmittedCandidateLakeFaces=>_candidateLakeTriangles.Count;
        internal IReadOnlyList<int> SubmittedCandidateRiverLinks {get;private set;}=Array.Empty<int>();
        internal int SubmittedCandidateRiverSegments {get;private set;}
        internal bool UsesDepthTestedRivers {get;private set;}
        internal int SubmittedRiverRibbonSegments {get;private set;}
        private readonly Dictionary<int,(int Start,int Count)> _physicalRiverRanges=new();
        private readonly List<(int Start,int Count)> _simpleMouthRanges=new();
        internal int VerifyPhysicalRiverSurface(int link)
            =>_physicalRiverRanges.TryGetValue(link,out var range)?VerifyWaterRange(range):0;
        internal int VerifySimpleRiverMouths()=>_simpleMouthRanges.Sum(VerifyWaterRange);
        private int VerifyWaterRange((int Start,int Count) range)
        {
            var mesh=_candidateRiverMesh.Mesh??throw new InvalidOperationException("Missing physical river surface.");
            using var arrays=mesh.SurfaceGetArrays(0);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var uv=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            var colors=arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            if(range.Count<=0||range.Count%3!=0||range.Start+range.Count>vertices.Length||
                uv.Length!=vertices.Length||colors.Length!=vertices.Length||
                _candidateRiverMesh.MaterialOverride!=_riverWaterMaterial)
                throw new InvalidOperationException("Invalid physical river surface or shared water material.");
            for(int i=range.Start;i<range.Start+range.Count;i++)
                if(uv[i].X!=1f)throw new InvalidOperationException("River surface must use water material selector.");
            for(int i=range.Start;i<range.Start+range.Count;i+=3)
            {
                var a=vertices[i];var b=vertices[i+1];var c=vertices[i+2];
                if((b-a).Cross(c-a).Y==0f)
                    throw new InvalidOperationException("Physical river surface lost its horizontal area.");
            }
            return range.Count/3;
        }
        private readonly Dictionary<(StrategicEdgeId Edge,StrategicCellId Cell),(int Start,int Count,Vector3 Bed,Vector3 Water)> _riverChannels=new();
        internal int SubmittedRiverChannelBanks=>_riverChannels.Count;
        private readonly Dictionary<StrategicVertexId,(StrategicCellId Body,decimal Stage)> _riverShoreJoins=new();
        private readonly Dictionary<(StrategicVertexId Vertex,StrategicCellId Cell,StrategicEdgeId Edge),
            (int Start,int Count,Vector3 Bed,Vector3 Axis,Vector3 Wet)> _riverShoreFaces=new();
        private readonly List<(int Start,int Count,Vector3 Radial,Vector3 Lateral)> _physicalShoreContacts=new();
        internal int SubmittedPhysicalShoreContacts=>_physicalShoreContacts.Count;
        internal int VerifyRiverShoreJoins()
        {
            if(_riverShoreJoins.Count==0)return 0;
            var mesh=_mesh.Mesh??throw new InvalidOperationException("Missing shore channel mesh.");
            using var arrays=mesh.SurfaceGetArrays(0);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var uv=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            foreach(var join in _riverShoreJoins)
            {
                var all=_riverShoreFaces.Where(p=>p.Key.Vertex==join.Key).ToArray();
                var land=all.Where(p=>p.Key.Cell!=join.Value.Body).ToArray();
                if(all.Length!=6||land.Length!=4||land.Select(p=>p.Key.Cell).Distinct().Count()!=2||
                    all.Any(p=>p.Value.Axis!=all[0].Value.Axis||p.Value.Bed!=all[0].Value.Bed))
                    throw new InvalidOperationException("Incomplete shore corner.");
                foreach(var pair in land.GroupBy(p=>p.Key.Cell))
                    if(pair.Select(p=>p.Value.Wet).Distinct().Count()!=1)
                        throw new InvalidOperationException("Mismatched shore radial seam.");
                foreach(var p in land)
                {
                    var w=p.Value;bool axis=false,wet=false,bed=false;
                    for(int i=w.Start*3;i<(w.Start+w.Count)*3;i++)
                    {
                        axis|=vertices[i]==w.Axis&&uv[i].X==1f;
                        wet|=vertices[i]==w.Wet&&uv[i].X==1f;
                        bed|=vertices[i]==w.Bed&&uv[i].X<=0f;
                    }
                    if(!axis||!wet||!bed||w.Axis==w.Wet||w.Axis.Y<=w.Bed.Y)
                        throw new InvalidOperationException($"Shore bank lost its positive wet section: vertex={p.Key.Vertex.Value} cell={p.Key.Cell.Value} edge={p.Key.Edge.Value} faces={w.Count} axis={axis} wet={wet} bed={bed} axis_position={w.Axis} wet_position={w.Wet} bed_position={w.Bed}.");
                }
            }
            foreach(var contact in _physicalShoreContacts)
            {
                bool radial=false,lateral=false;
                for(int i=contact.Start*3;i<(contact.Start+contact.Count)*3;i++)
                {
                    radial|=vertices[i]==contact.Radial&&uv[i].X==1f;
                    lateral|=vertices[i]==contact.Lateral&&uv[i].X==1f;
                }
                if(!radial||!lateral||contact.Radial==contact.Lateral||
                    contact.Radial.Y!=contact.Lateral.Y)
                    throw new InvalidOperationException("Physical shore approach lost its positive shared water-plane contact.");
            }
            return _riverShoreJoins.Count;
        }
        private readonly Dictionary<(StrategicVertexId Vertex,StrategicCellId Cell,StrategicEdgeId Edge),
            (int Start,int Count,Vector3 Bed,Vector3 Axis,Vector3 Wet)> _riverJunctionFaces=new();
        internal int VerifyRiverJunctions()
        {
            var mesh=_mesh.Mesh??throw new InvalidOperationException("Missing river junction mesh.");
            using var arrays=mesh.SurfaceGetArrays(0);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var uv=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            int count=0;
            foreach(var group in _riverJunctionFaces.GroupBy(p=>p.Key.Vertex))
            {
                var rows=group.ToArray();
                if(rows.Length!=6||rows.Select(p=>p.Key.Cell).Distinct().Count()!=3||
                    rows.Select(p=>p.Key.Edge).Distinct().Count()!=3||
                    rows.Any(p=>p.Value.Axis!=rows[0].Value.Axis||p.Value.Bed!=rows[0].Value.Bed))
                    throw new InvalidOperationException("Incomplete or mismatched shared river corner.");
                foreach(var pair in rows.GroupBy(p=>p.Key.Cell))
                {
                    var a=pair.ToArray();
                    if(a.Length!=2||a[0].Value.Wet!=a[1].Value.Wet)
                        throw new InvalidOperationException("River corner radial seam does not match.");
                }
                foreach(var row in rows)
                {
                    var w=row.Value;bool axis=false,wet=false,bed=false;
                    for(int i=w.Start*3;i<(w.Start+w.Count)*3;i++)
                    {
                        axis|=vertices[i]==w.Axis&&uv[i].X==1f;
                        wet|=vertices[i]==w.Wet&&uv[i].X==1f;
                        bed|=vertices[i]==w.Bed&&uv[i].X<=0f;
                    }
                    if(!axis||!wet||!bed||w.Axis==w.Wet||w.Axis.Y<=w.Bed.Y)
                        throw new InvalidOperationException("Shared river corner lost its positive wet section.");
                }
                count++;
            }
            return count;
        }
        internal int VerifyRiverChannel(StrategicEdgeId edge)
        {
            var rows=_riverChannels.Where(p=>p.Key.Edge==edge).ToArray();
            if(rows.Length!=2)throw new InvalidOperationException("Require both rendered channel banks.");
            var mesh=_mesh.Mesh??throw new InvalidOperationException("Missing terrain channel mesh.");
            using var arrays=mesh.SurfaceGetArrays(0);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var uv=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            foreach(var row in rows)
            {
                var w=row.Value;
                bool bed=false,water=false;
                for(int i=w.Start*3;i<(w.Start+w.Count)*3;i++)
                {
                    bed|=vertices[i]==w.Bed&&uv[i].X<=0f;
                    water|=vertices[i]==w.Water&&uv[i].X==1f;
                }
                if(w.Bed.Y>=w.Water.Y||!bed||!water)
                    throw new InvalidOperationException("Channel must contain lowered bed and separate water surface in actual terrain mesh.");
            }
            if(rows[0].Value.Bed!=rows[1].Value.Bed||rows[0].Value.Water!=rows[1].Value.Water)
                throw new InvalidOperationException("Channel banks disagree at the shared thalweg.");
            return rows.Sum(p=>p.Value.Count);
        }
        internal int SubmittedFaces=>_faces.Count;
        internal int FaultWallFaces {get;private set;}
        internal Vector2[] FaultRiverLines {get;private set;}=Array.Empty<Vector2>();
        internal IReadOnlyList<int> SubmittedMouthLinks {get;private set;}=Array.Empty<int>();
        internal IReadOnlyList<StrategicEdgeId> SubmittedMouthEdges {get;private set;}=Array.Empty<StrategicEdgeId>();
        private Dictionary<StrategicEdgeId,SuefRiverMouthApproach.Terminal>? _faultMouths;
        private SuefPreparedFaultWorld? _faultWallSource;
        private SuefPlayerMap? _faultMaterialSource;
        private SuefPlayerMap? _scopedReliefSource;
        private SuefScopedRelief? _scopedRelief;
        private Dictionary<StrategicEdgeId,SuefFaultWallGeometry.Wall>? _faultWalls;
        private Dictionary<StrategicCellId,SuefMapTile>? _faultMaterialTiles;
        internal int SubmittedTreeInstances=>_vegetation?2*_trees.Count:0;
        internal void TogglePerspective()
        {
            Perspective=!Perspective;
            _frame=null;
        }
        internal int TreeCount=>_trees.Count;
        internal IReadOnlySet<PhysicalTacticalTileId> TreeTiles=>_trees.Select(t=>t.Tile).ToHashSet();
        private SuefPlayerMap? _source;
        private Dictionary<StrategicVertexId,Vector3>? _reviewTextureVertices;
        private Dictionary<StrategicVertexId,float>? _reviewPhysicalHeights;
        private bool _continuousAmplitudeInitialized;
        private Vector2 _size;
        private Vector3 _center,_north;
        private float _zoom;
        private LocalView? _frame;
        private sealed record Face(PhysicalTacticalTileId Tile,Vector3 A,Vector3 B,Vector3 C,Vector3 Normal,bool Water,Color CA,Color CB,Color CC,Vector3 TA,Vector3 TB,Vector3 TC,bool Wall=false,bool ShoreBed=false,bool LandRock=false);
        private readonly List<Face> _faces=new();
        internal Texture2D Texture=>_viewport.GetTexture();
        internal PlayerRelief(Control owner)
        {
            _viewport=new SubViewport{OwnWorld3D=true,RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled,Size=new Vector2I(2,2)};
            owner.AddChild(_viewport);
            var environment=new global::Godot.Environment{BackgroundMode=global::Godot.Environment.BGMode.Color,
                BackgroundColor=GaGraphiteTokens.Base,AmbientLightSource=global::Godot.Environment.AmbientSource.Color,
                AmbientLightColor=new Color("#e6edf3"),AmbientLightEnergy=0.65f};
            _viewport.AddChild(new WorldEnvironment{Environment=environment});
            _viewport.AddChild(new DirectionalLight3D{RotationDegrees=new Vector3(-48,-35,0),LightEnergy=0.95f,ShadowEnabled=false});
            _camera=new Camera3D{Projection=Camera3D.ProjectionType.Orthogonal,Current=true,Near=0.1f,Far=500f};
            _viewport.AddChild(_camera);
            var material=new ShaderMaterial{Shader=GD.Load<Shader>("res://Shaders/SuefPlayerReliefSurface.gdshader")};
            var atlas=CreateGrainAtlas();
            material.SetShaderParameter("grain_atlas",atlas);
            _mesh=new MeshInstance3D{MaterialOverride=material};
            _viewport.AddChild(_mesh);
            _riverWaterMaterial=new ShaderMaterial{Shader=material.Shader};
            _riverWaterMaterial.SetShaderParameter("grain_atlas",atlas);
            _riverWaterMaterial.SetShaderParameter("river_overlay",true);
            _riverDiagnosticMaterial=new ShaderMaterial{Shader=GD.Load<Shader>("res://Shaders/SuefRiverSurface.gdshader")};
            _candidateRiverMesh=new MeshInstance3D{MaterialOverride=_riverDiagnosticMaterial};
            _viewport.AddChild(_candidateRiverMesh);
            _infrastructureMesh=CreateInfrastructureMesh();
            _militaryLayer=new Node3D();_viewport.AddChild(_militaryLayer);
            _trunks=Batch(new CylinderMesh{TopRadius=0.023f,BottomRadius=0.03f,Height=0.13f,RadialSegments=5,Rings=0},
                new StandardMaterial3D{AlbedoColor=new Color("#74523a"),Roughness=1f},false);
            var leaves=new StandardMaterial3D{VertexColorUseAsAlbedo=true,Roughness=1f};
            _conifers=Batch(new CylinderMesh{TopRadius=0f,BottomRadius=0.12f,Height=0.32f,RadialSegments=6,Rings=0},leaves,true);
            _broadleaf=Batch(new SphereMesh{Radius=0.14f,Height=0.28f,RadialSegments=7,Rings=3},leaves,true);
        }

        private bool _suspended=true;
        internal bool ReviewRenderOnDemand=>_reviewGeography&&_viewport.RenderTargetUpdateMode!=SubViewport.UpdateMode.Always;
        internal void Suspend()
        {
            _suspended=true;
            _viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled;
        }
        // These three meshes are generated exclusively by this renderer.
        // Detach before disposing the managed reference; never dispose
        // shared materials, imported meshes or tree batch resources here.
        private static void ReplaceOwnedMesh(MeshInstance3D node,ArrayMesh? next)
        {
            var previous=node.Mesh;
            node.Mesh=next;
            previous?.Dispose();
        }
        internal void Invalidate()
        {
            _source=null;_frame=null;_reviewTextureVertices=null;_reviewPhysicalHeights=null;_faces.Clear();ReplaceOwnedMesh(_mesh,null);ReplaceOwnedMesh(_candidateRiverMesh,null);_trees.Clear();
             ReplaceOwnedMesh(_infrastructureMesh,null);_activeSites.Clear();_activeEdges.Clear();ClearAdvanced();ClearMilitary();
            foreach(var batch in new[]{_trunks,_conifers,_broadleaf})batch.Multimesh.InstanceCount=0;
        }

        internal void ToggleVegetation()
        {
            _vegetation=!_vegetation;
            _trunks.Visible=_conifers.Visible=_broadleaf.Visible=_vegetation;
            if(_reviewGeography&&!_suspended)_viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
        }

        private MultiMeshInstance3D Batch(Mesh mesh,Material material,bool colors)
        {
            var node=new MultiMeshInstance3D{MaterialOverride=material,
                Multimesh=new MultiMesh{TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,UseColors=colors,Mesh=mesh}};
            _viewport.AddChild(node);
            return node;
        }

        private static bool Forest(SuefTerrainKind terrain)=>terrain is SuefTerrainKind.ForestPlain or SuefTerrainKind.ForestHill;
        private static bool TreeSector(PhysicalTacticalTileId tile,SuefTerrainKind terrain,int sector,int sectorCount,SuefLandCoverReading? cover)
            =>cover is { } land?!Water(terrain)&&land.HasTreeSector(tile.FineStrategicCellId.Value,sector,sectorCount):
                Forest(terrain)&&(tile.FineStrategicCellId.Value*31UL+(ulong)sector*17UL)%97UL%5UL<3UL;

        // Stable variation based on physical tile identity and sector, not
        // turn, owner, camera or hidden world data. Position interpolates
        // along the exact second-ring edge of the rendered sector.
        private static TreeSite? Tree(PhysicalTacticalTileId tile,SuefTerrainKind terrain,
            bool visible,int sector,Vector3 a,Vector3 b,float footprint,SuefLandCoverReading? cover=null,int sectorCount=6)
        {
            ulong seed=(tile.FineStrategicCellId.Value*31UL+(ulong)sector*17UL)%97UL;
            if(!TreeSector(tile,terrain,sector,sectorCount,cover))return null;
            float variation=(float)seed/96f;
            var tint=new Color("#304d35").Lerp(new Color("#77945b"),variation);
            if(!visible)tint=tint.Darkened(0.45f);
            // Scale to the actual local cell, not the projection's
            // nominal diameter. Keeps the center clear for the site icon.
            return new(tile,a.Lerp(b,0.18f+0.64f*variation),
                footprint*(0.65f+0.60f*variation),Mathf.Tau*variation,seed%3UL!=0,tint);
        }

        private void UpdateTrees()
        {
            void Fill(MultiMeshInstance3D node,IReadOnlyList<TreeSite> rows,float offset,bool colors)
            {
                var mm=node.Multimesh;
                mm.InstanceCount=rows.Count;
                for(int i=0;i<rows.Count;i++)
                {
                    var t=rows[i];
                    var basis=new Basis(Vector3.Up,t.Rotation).Scaled(Vector3.One*t.Scale);
                    mm.SetInstanceTransform(i,new Transform3D(basis,t.Ground+Vector3.Up*(offset*t.Scale)));
                    if(colors)mm.SetInstanceColor(i,t.Tint);
                }
            }
            Fill(_trunks,_trees,0.065f,false);
            Fill(_conifers,_trees.Where(t=>!t.Broadleaf).ToArray(),0.25f,true);
            Fill(_broadleaf,_trees.Where(t=>t.Broadleaf).ToArray(),0.22f,true);
        }

        internal void VerifyTreeContract(LocalView view)
        {
            var rows=view.Tiles.ToDictionary(t=>t.Tile.State.Tile,t=>t.Tile);
            if(_trees.Any(t=>!rows.ContainsKey(t.Tile)))
                throw new InvalidOperationException("Vegetation exceeds disclosed land scope.");
            foreach(var row in rows.Values)
            {
                var expected=Enumerable.Range(0,row.Boundary.Count)
                    .Count(i=>TreeSector(row.State.Tile,row.State.Terrain,i,row.Boundary.Count,row.LandCover));
                if(_trees.Count(t=>t.Tile==row.State.Tile)!=expected)
                    throw new InvalidOperationException("Vegetation count differs from canonical forest sectors.");
            }
            if(_trunks.Multimesh.InstanceCount!=_trees.Count||
                _conifers.Multimesh.InstanceCount+_broadleaf.Multimesh.InstanceCount!=_trees.Count)
                throw new InvalidOperationException("Instanced vegetation count mismatch.");
            // Explicit positive and remembered-forest controls even if the
            // opening player happens to know no forests. No fake map rows
            // are added to the player or the renderer.
            var tile=rows.Keys.First();
            int sector=Enumerable.Range(0,6).First(i=>(tile.FineStrategicCellId.Value*31UL+(ulong)i*17UL)%97UL%5UL<3UL);
            var full=new SuefLandCoverReading(750_000,1_000_000,0);
            var empty=new SuefLandCoverReading(100_000,0,0);
            int productiveSector=Enumerable.Range(0,6).First(i=>full.HasTreeSector(tile.FineStrategicCellId.Value,i,6));
            var a=new Vector3(1,2,3);var b=new Vector3(2,4,5);
            var live=Tree(tile,SuefTerrainKind.ForestPlain,true,sector,a,b,1f)!;
            var remembered=Tree(tile,SuefTerrainKind.ForestPlain,false,sector,a,b,1f)!;
            if(live!=Tree(tile,SuefTerrainKind.ForestPlain,true,sector,a,b,1f)||
                live.Ground!=remembered.Ground||remembered.Tint!=live.Tint.Darkened(0.45f)||
                Tree(tile,SuefTerrainKind.GrasslandPlain,true,sector,a,b,1f) is not null||
                Tree(tile,SuefTerrainKind.VegetatedHighland,true,productiveSector,a,b,1f,full) is null||
                Tree(tile,SuefTerrainKind.RockyMountain,true,productiveSector,a,b,1f,full) is null||
                Tree(tile,SuefTerrainKind.VegetatedHighland,true,productiveSector,a,b,1f,empty) is not null||
                Tree(tile,SuefTerrainKind.OpenWater,true,productiveSector,a,b,1f,full) is not null)
                throw new InvalidOperationException("Vegetation identity or fog contract failed.");
        }

        private static float Height(SuefTerrainKind t)=>t switch
        {
            SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater=>0,
            SuefTerrainKind.Wetland=>0.06f,
            SuefTerrainKind.AridHill or SuefTerrainKind.GrasslandHill or SuefTerrainKind.ForestHill or SuefTerrainKind.FrozenHill=>0.38f,
            SuefTerrainKind.AridHighland or SuefTerrainKind.VegetatedHighland or SuefTerrainKind.FrozenHighland=>0.62f,
            SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain=>1,
            _=>0.12f
        };
        private static bool Water(SuefTerrainKind t)=>t is SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater;
        private bool _reviewGeography;
        private bool Visible(SuefPlayerTile t)=>_reviewGeography||t.UnitVisible||t.CommercialVisible;
        private Vector2 ToCanvas(Vector2 p)=>p*_size/new Vector2(_viewport.Size.X,_viewport.Size.Y);
        private Vector2 ToViewport(Vector2 p)=>p*new Vector2(_viewport.Size.X,_viewport.Size.Y)/_size;

        // Project a small HUD graphic as if laid flat on the same XZ
        // plane as the map. Its center is anchored to a canvas pixel;
        // only the camera projection determines the apparent inclination.
        // No scene node, extra terrain face or world query is required.
        internal Func<Vector2,Vector2> GroundOverlayProjection(Vector2 anchor)
        {
            var pixel=ToViewport(anchor);
            var origin=_camera.ProjectRayOrigin(pixel);
            var direction=_camera.ProjectRayNormal(pixel);
            if(Mathf.Abs(direction.Y)<1e-6f)return offset=>anchor+offset;
            var ground=origin-direction*(origin.Y/direction.Y);
            Vector2 Screen(Vector3 p)=>ToCanvas(_camera.UnprojectPosition(p));
            float pixelsPerUnit=Screen(ground+Vector3.Right).DistanceTo(Screen(ground));
            if(!float.IsFinite(pixelsPerUnit)||pixelsPerUnit<1e-5f)return offset=>anchor+offset;
            float units=1f/pixelsPerUnit;
            return offset=>Screen(ground+new Vector3(offset.X*units,0f,offset.Y*units));
        }

        internal LocalView Frame(SuefPlayerMap source,Vector2 size,Vector3 center,Vector3 north,float zoom,Func<LocalView> project,PerfProbe perf)
        {
            if(ReferenceEquals(source,_source)&&size==_size&&center==_center&&north==_north&&zoom==_zoom&&_frame is not null)
            {
                if(_suspended)_viewport.RenderTargetUpdateMode=source.GeographyReview?SubViewport.UpdateMode.Once:SubViewport.UpdateMode.Always;
                _suspended=false;
                return _frame;
            }
            using var rebuild=perf.Measure(PerfPhase.ReliefBuild);
            _reviewGeography=source.GeographyReview;
            bool continuous=source.Tiles.Count>0&&source.Tiles[0].RelativeElevationRaw.HasValue;
            if(continuous&&!_continuousAmplitudeInitialized)
            {
                _amplitudeIndex=source.CalibratedRelief?0:2; // calibrated kernel owns land height
                _continuousAmplitudeInitialized=true;
            }
            if(source.CalibratedRelief)_amplitudeIndex=0;
            var flat=project();
            _size=new Vector2(Math.Max(2,size.X),Math.Max(2,size.Y));
            _viewport.Size=new Vector2I((int)Mathf.Ceil(_size.X),(int)Mathf.Ceil(_size.Y));
            float tilePixels=Math.Max(2f,flat.Scale*1.1f/source.Physical.M);
            float verticalSpan=_size.Y/tilePixels;
            // Match the derivative of the orthographic projection at the
            // ground focus. A small vertical FOV gives depth without the
            // wide far-field footprint of a conventional aerial camera.
            const float fieldOfView=18f;
            float distance=Perspective?verticalSpan/(2f*Mathf.Tan(Mathf.DegToRad(fieldOfView*0.5f))):100f;
            _camera.Projection=Perspective?Camera3D.ProjectionType.Perspective:Camera3D.ProjectionType.Orthogonal;
            _camera.KeepAspect=Camera3D.KeepAspectEnum.Height;
            _camera.Size=verticalSpan;
            _camera.Fov=fieldOfView;
            _camera.Position=new Vector3(0,0.70710678f*distance,0.70710678f*distance);
            _camera.LookAt(Vector3.Zero,Vector3.Up);
            bool geometric=source.FaultReview is not null||source.Tiles.Any(t=>t.ReliefBanks.Count!=0);
            float heightScale=geometric?flat.Scale/tilePixels/(float)SuefGeometricTerrain.PlanetRadius:1f;
            float DrawHeight(float height)=>height*ReliefAmplitude*heightScale;
            Vector3 Position(Vector2 p,float height)=>new((p.X-flat.Origin.X)/tilePixels,DrawHeight(height),(p.Y-flat.Origin.Y)/tilePixels);
            Vector2 Screen(Vector3 p)=>ToCanvas(_camera.UnprojectPosition(p));

            // A local window with buffer for tilt and raised peaks. Shared
            // heights/colors depend ONLY on the disclosed front-side rows,
            // not an undisclosed neighbor or a second geography lookup.
            var span=new Vector2(_size.X*0.65f+4*tilePixels,_size.Y*0.85f+4*tilePixels);
            var local=flat.Tiles.Where(t=>Mathf.Abs(t.Center.X-flat.Origin.X)<=span.X &&
                Mathf.Abs(t.Center.Y-flat.Origin.Y)<=span.Y).ToArray();
            var needed=local.SelectMany(t=>t.Tile.Boundary).ToHashSet();
            var incident=new Dictionary<StrategicVertexId,List<SuefMapTile>>();
            foreach(var row in flat.Tiles)
                foreach(var id in row.Tile.Boundary)
                    if(needed.Contains(id))
                    {
                        if(!incident.TryGetValue(id,out var list))incident[id]=list=new();
                        list.Add(row.Tile);
                    }
            var positions=new Dictionary<StrategicVertexId,Vector3>();
            // Canonical unit-sphere positions are independent of camera,
            // zoom, screen, world-window origin and terrain visibility.
            float textureScale=source.Physical.M/1.1f;
            var canonicalVertices=geometric?source.PhysicalVertices.Where(v=>needed.Contains(v.Id)).ToDictionary(v=>v.Id,v=>v.Position):new Dictionary<StrategicVertexId,SphericalPoint3>();
            if(_reviewGeography&&(!ReferenceEquals(source,_source)||_reviewTextureVertices is null))
                _reviewTextureVertices=source.PhysicalVertices.ToDictionary(v=>v.Id,v=>V(v.Position)*textureScale);
            if(!_reviewGeography)_reviewTextureVertices=null;
            var textureVertices=_reviewTextureVertices is not null?
                needed.ToDictionary(id=>id,id=>_reviewTextureVertices[id]):
                source.PhysicalVertices.Where(v=>needed.Contains(v.Id)).ToDictionary(v=>v.Id,v=>V(v.Position)*textureScale);
            // Only the disclosed physical vertex rows carry height data.
            // No hidden tile query or generation work in the renderer.
            if(_reviewGeography&&continuous&&(!ReferenceEquals(source,_source)||_reviewPhysicalHeights is null))
                _reviewPhysicalHeights=source.PhysicalVertices.Where(v=>v.RelativeElevationRaw.HasValue)
                    .ToDictionary(v=>v.Id,v=>(source.UsesConnectedOcean?v.RelativeElevationRaw!.Value:Math.Max(0L,v.RelativeElevationRaw!.Value))/1_000_000f);
            if(!_reviewGeography||!continuous)_reviewPhysicalHeights=null;
            var physicalHeights=continuous?(_reviewPhysicalHeights??source.PhysicalVertices.Where(v=>needed.Contains(v.Id)&&v.RelativeElevationRaw.HasValue)
                .ToDictionary(v=>v.Id,v=>(source.UsesConnectedOcean?v.RelativeElevationRaw!.Value:Math.Max(0L,v.RelativeElevationRaw!.Value))/1_000_000f)):null;
            var colors=new Dictionary<(StrategicVertexId,bool,bool,bool),Color>();
            foreach(var id in needed)
            {
                var rows=incident[id];
                // Use only disclosed water neighbors. If differing water
                // bodies touch a corner, the lowest level is the temporary
                // common seam; each water tile retains its own center level.
                double? wetLevel=null;
                foreach(var row in rows)
                    if(Water(row.State.Terrain))wetLevel=Math.Min(wetLevel??double.PositiveInfinity,row.RelativeWaterLevelRaw??0.0);
                float height=wetLevel is double level?(float)(level/1_000_000.0):physicalHeights is not null&&physicalHeights.TryGetValue(id,out float rawHeight)?rawHeight:rows.Average(t=>Height(t.State.Terrain));
                positions[id]=Position(flat.Vertices[id],height);
                // Preserve shoreline, ice boundary and remembered/visible distinction.
                // Open and frozen water never share a tint average.
                foreach(var group in rows.GroupBy(t=>(Water(t.State.Terrain),Visible(t.State),t.State.Terrain==SuefTerrainKind.FrozenWater)))
                {
                    var tint=group.Select(ReliefTileColor).ToArray();
                    colors[(id,group.Key.Item1,group.Key.Item2,group.Key.Item3)]=new Color(tint.Average(c=>c.R),tint.Average(c=>c.G),tint.Average(c=>c.B));
                }
            }

            _faces.Clear();_trees.Clear();_candidateLakeTriangles.Clear();FaultWallFaces=0;FaultRiverLines=Array.Empty<Vector2>();
            SubmittedMouthLinks=Array.Empty<int>();SubmittedMouthEdges=Array.Empty<StrategicEdgeId>();
            SubmittedCandidateRiverLinks=Array.Empty<int>();SubmittedCandidateRiverSegments=0;
            UsesDepthTestedRivers=false;SubmittedRiverRibbonSegments=0;_physicalRiverRanges.Clear();_simpleMouthRanges.Clear();ReplaceOwnedMesh(_candidateRiverMesh,null);_riverChannels.Clear();_riverJunctionFaces.Clear();_riverShoreJoins.Clear();_riverShoreFaces.Clear();_physicalShoreContacts.Clear();
            ExposedSandFaces=ExposedRockFaces=0;
            SlopeSuppressedTrees=SlopeTreeCandidates=0;
            var fault=source.FaultReview;
            var lakeReview=source.LakeMeshReview;
            if(lakeReview is not null&&(!source.GeographyReview||fault is null||source.Tiles.Count!=fault.Topology.Cells.Count))
                throw new InvalidOperationException("Candidate lake mesh is restricted to locked full review.");
            var scopedLake=source.ScopedLakeReview;
            if(scopedLake is not null)
            {
                var disclosed=source.Tiles.Select(t=>t.State.Tile.FineStrategicCellId).ToHashSet();
                var banks=source.Tiles.SelectMany(t=>t.ReliefBanks.Select(b=>b.Edge.FineStrategicEdgeId))
                    .GroupBy(e=>e).ToDictionary(g=>g.Key,g=>g.Count());
                if(fault is not null||lakeReview is not null||
                    (!source.GeographyReview&&source.Tiles.Any(t=>!t.State.KnownByScouts&&!t.State.UnitVisible&&!t.State.CommercialVisible))||
                    scopedLake.Faces.Keys.Any(k=>!disclosed.Contains(k.Cell))||
                    scopedLake.ModeledLakeTiles.Any(c=>!disclosed.Contains(c))||
                    scopedLake.Rivers.Any(r=>!disclosed.Contains(r.Bank)||banks.GetValueOrDefault(r.Edge)!=2||
                        (r.Continuation is { } m&&!disclosed.Contains(m.Receiver))))
                    throw new InvalidOperationException("Candidate lake payload exceeds disclosed scope.");
            }
            var candidateFaces=lakeReview?.Geometry.Faces??scopedLake?.Faces;
            var candidateLakeTiles=lakeReview?.ModeledLakeTiles??scopedLake?.ModeledLakeTiles;
            var candidateRivers=lakeReview?.RiverReview.Reaches??scopedLake?.Rivers;
            if(fault is not null&&!ReferenceEquals(_faultWallSource,fault))
            {
                _faultWalls=SuefFaultWallGeometry.Build(fault.Topology,fault.Geometry,fault.Relief).ToDictionary(w=>w.Edge);
                _faultMouths=SuefRiverMouthApproach.ReadTerminals(fault).Contacts
                    .Where(m=>m.Approach.RequiresContinuation).ToDictionary(m=>m.Edge);
                _faultWallSource=fault;
            }
            if(fault is not null&&!ReferenceEquals(_faultMaterialSource,source))
            {
                _faultMaterialTiles=source.Tiles.ToDictionary(t=>t.State.Tile.FineStrategicCellId);
                _faultMaterialSource=source;
            }
            bool scoped=fault is null&&source.Tiles.Any(t=>t.ReliefBanks.Count!=0);
            if(scoped&&!ReferenceEquals(_scopedReliefSource,source))
            {
                _scopedRelief=new(source);
                _scopedReliefSource=source;
            }
            var scopedRelief=scoped?_scopedRelief:null;
            bool bankRelief=fault is not null||scopedRelief is not null;
            var materialTiles=scopedRelief?.Tiles??_faultMaterialTiles;
            var walls=scopedRelief?.Walls??_faultWalls;
            long sea=fault?.Geography.SeaLevelRaw??0L;
            StrategicCellId[] Incident(StrategicEdgeId id)=>fault is not null?
                fault.Topology.Edges[checked((int)id.Value-1)].IncidentCellIds.ToArray():scopedRelief!.Incident(id);
            (StrategicVertexId U,StrategicVertexId V) Ends(StrategicEdgeId id)
            {
                if(fault is not null)
                {
                    var edge=fault.Topology.Edges[checked((int)id.Value-1)];
                    return (edge.IncidentVertexIds[0],edge.IncidentVertexIds[1]);
                }
                var bank=scopedRelief!.Edges[id][0];return (bank.From,bank.To);
            }
            IEnumerable<StrategicEdgeId> Edges(StrategicCellId id)=>fault is not null?
                fault.Topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds:
                scopedRelief!.Tiles[id].ReliefBanks.Select(b=>b.Edge.FineStrategicEdgeId);
            SuefFaultBankRelief.Profile Bank(StrategicEdgeId id,StrategicCellId cell)=>fault is not null?
                fault.Relief.Bank(id,cell):scopedRelief!.Bank(cell,id).RelativeHeight;
            long Center(SuefMapTile tile)=>fault is not null?
                fault.Relief.Center(tile.State.Tile.FineStrategicCellId):tile.RelativeElevationRaw!.Value;
            var localIds=local.Select(t=>t.Tile.State.Tile.FineStrategicCellId).ToHashSet();
            // Reuse the scoped immutable sections. A channel is rendered
            // only when both of its ordinary banks are in this local mesh.
            var channels=scopedLake?.Rivers.Where(r=>r.Channel is { } c&&
                localIds.Contains(c.First)&&localIds.Contains(c.Second))
                .ToDictionary(r=>r.Edge,r=>r.Channel!)??new Dictionary<StrategicEdgeId,SuefRiverReliefChannel.Profile>();
            // A vertex has three radial sectors. At a disclosed intact
            // dry corner with two or three channel edges, solve one shared
            // section; the unused edge receives only a short tapered cap.
            var junctions=new Dictionary<StrategicVertexId,IReadOnlyDictionary<StrategicCellId,SuefRiverReliefChannel.BankStation>>();
            var channelEnds=channels.SelectMany(p=>{
                var e=Ends(p.Key);
                return new[]{(Vertex:e.U,Edge:p.Key,Profile:p.Value,Sample:1),
                    (Vertex:e.V,Edge:p.Key,Profile:p.Value,Sample:3)};
            }).ToLookup(p=>p.Vertex);
            var visibleRiverEdges=candidateRivers?.Where(r=>r.Exposed.Count>0).Select(r=>r.Edge).ToHashSet();
            double Chord(SphericalPoint3 a,SphericalPoint3 b)
            {
                double x=a.X-b.X,y=a.Y-b.Y,z=a.Z-b.Z;
                return Math.Sqrt(x*x+y*y+z*z);
            }
            foreach(var group in channelEnds)
            {
                var vertex=group.Key;var reaches=group.ToArray();
                if(!incident.TryGetValue(vertex,out var around)||around.Count!=3||
                    around.Any(t=>!localIds.Contains(t.State.Tile.FineStrategicCellId)))continue;
                var cells=around.Select(t=>t.State.Tile.FineStrategicCellId).ToHashSet();
                var edges=cells.SelectMany(Edges).Distinct().Where(e=>{
                    var ends=Ends(e);return ends.U==vertex||ends.V==vertex;
                }).ToArray();
                if(edges.Length!=3||edges.Any(e=>walls!.ContainsKey(e)||Incident(e).Length!=2||
                    Incident(e).Any(c=>!cells.Contains(c))||
                    (visibleRiverEdges?.Contains(e)==true&&!channels.ContainsKey(e))))continue;
                var heights=edges.SelectMany(e=>Incident(e).Select(c=>Bank(e,c).At(Ends(e).U==vertex?0:4))).Distinct().ToArray();
                if(heights.Length!=1)continue;
                var occupied=reaches.SelectMany(r=>new[]{r.Profile.First,r.Profile.Second}).ToHashSet();
                if(reaches.Length==1&&occupied.Count==2)
                {
                    // The opposite cell must contain the actual liquid
                    // body on both corner sectors, not merely touch a
                    // nominal water tile. Same rule for inlet and outlet.
                    var body=around.Single(t=>!occupied.Contains(t.State.Tile.FineStrategicCellId));
                    var bodyId=body.State.Tile.FineStrategicCellId;
                    var bodyEdges=edges.Where(e=>Incident(e).Contains(bodyId)).ToArray();
                    if(bodyEdges.Length!=2||around.Where(t=>occupied.Contains(t.State.Tile.FineStrategicCellId))
                        .Any(t=>Water(t.State.Terrain)))continue;
                    if(edges.Any(e=>Incident(e).Any(c=>occupied.Contains(c)&&
                        candidateFaces!.ContainsKey(new(c,e,Ends(e).U==vertex?0:3)))))continue;
                    decimal stage;
                    var bodyFaces=bodyEdges.Select(e=>candidateFaces!.GetValueOrDefault(
                        new(bodyId,e,Ends(e).U==vertex?0:3))).ToArray();
                    if(bodyFaces.All(f=>f is not null&&!f.Frozen)&&
                        bodyFaces[0]!.RelativeLevelSumRaw==bodyFaces[1]!.RelativeLevelSumRaw)
                        stage=bodyFaces[0]!.RelativeLevelSumRaw/2m;
                    else if(bodyFaces.All(f=>f is null)&&body.State.Terrain==SuefTerrainKind.OpenWater&&
                        !candidateLakeTiles!.Contains(bodyId)&&body.RelativeWaterLevelRaw is double h)
                        stage=(decimal)h; // ocean or unmodeled legacy water
                    else continue;
                    if(Center(body)>=stage)continue; // radial ray must actually enter water
                    var reach=reaches[0];var sample=reach.Profile.Stations[reach.Sample];
                    var dry=around.Where(t=>occupied.Contains(t.State.Tile.FineStrategicCellId)).Select(t=>{
                        var c=t.State.Tile.FineStrategicCellId;
                        return new SuefRiverReliefChannel.CornerBank(c,reach.Profile.Shoulder(c,reach.Sample),
                            checked(Center(t)-heights[0]));
                    }).ToArray();
                    var origin=canonicalVertices[vertex];
                    double radius=dry.Max(b=>(double)b.Shoulder*Chord(origin,materialTiles![b.Cell].Center));
                    decimal radial=(decimal)Math.Min(1d,radius/Chord(origin,body.Center));
                    if(radial<=0m)continue;
                    var bank=new SuefRiverReliefChannel.CornerBank(bodyId,radial,checked(Center(body)-heights[0]));
                    junctions.Add(vertex,SuefRiverReliefChannel.JoinShore(dry,bank,heights[0],stage,
                        sample.BedDropRaw-sample.WaterDropRaw));
                    _riverShoreJoins.Add(vertex,(bodyId,stage));
                    continue;
                }
                if(reaches.Length<2||around.Any(t=>Water(t.State.Terrain))||
                    edges.Any(e=>Incident(e).Any(c=>candidateFaces!.ContainsKey(new(c,e,Ends(e).U==vertex?0:3)))))continue;
                var bankRows=around.OrderBy(t=>t.State.Tile.FineStrategicCellId.Value).Select(tile=>{
                    var c=tile.State.Tile.FineStrategicCellId;
                    decimal width=reaches.Where(r=>r.Profile.First==c||r.Profile.Second==c)
                        .Average(r=>r.Profile.Shoulder(c,r.Sample));
                    return new SuefRiverReliefChannel.CornerBank(c,width,Center(tile)-heights[0]);
                }).ToArray();
                var depths=reaches.Select(r=>r.Profile.Stations[r.Sample].BedDropRaw-
                    r.Profile.Stations[r.Sample].WaterDropRaw).ToArray();
                junctions.Add(vertex,SuefRiverReliefChannel.Join(bankRows,depths));
            }
            double CapFraction(StrategicVertexId vertex,StrategicVertexId other)
            {
                // Do not let a narrow river expand over a full quarter
                // merely because it reaches a shore. Use only the
                // calibrated land-bank radius, never the body-side
                // radial distance to its physical shoreline.
                var origin=canonicalVertices[vertex];
                double radius=junctions[vertex].Where(p=>!_riverShoreJoins.TryGetValue(vertex,out var shore)||
                    p.Key!=shore.Body).Max(p=>(double)p.Value.Shoulder*
                    Chord(origin,materialTiles![p.Key].Center));
                // Limit to the existing end quarter; no cap intrudes on
                // another canonical terrain sample or wet polygon.
                return SuefRiverReliefChannel.CapFraction(radius,Chord(origin,canonicalVertices[other]));
            }
            var faultEdges=new HashSet<StrategicEdgeId>();
            var normals=new Dictionary<Vector3,Vector3>();
            var rendered=new List<ViewTile>();
            var sites=new Dictionary<PhysicalTacticalTileId,SiteGeometry>();
            var halves=new Dictionary<(PhysicalTacticalTileId,StrategicVertexId,StrategicVertexId),Vector3[]>();
            foreach(var row in local)
            {
                var t=row.Tile.State;
                float centerHeight=Water(t.Terrain)?(float)((row.Tile.RelativeWaterLevelRaw??0.0)/1_000_000.0):row.Tile.RelativeElevationRaw is long raw?(source.UsesConnectedOcean?raw:Math.Max(0L,raw))/1_000_000f:Height(t.Terrain);
                var top=Position(row.Center,centerHeight);
                var textureTop=V(row.Tile.Center)*textureScale;
                var tint=ReliefTileColor(row.Tile);
                var ids=row.Tile.Boundary;
                bool water=Water(t.Terrain),visible=Visible(t);
                float footprint=ids.Average(id=>new Vector2(positions[id].X-top.X,positions[id].Z-top.Z).Length())*1.75f;
                sites.Add(t.Tile,new SiteGeometry(top,footprint,visible,ids.Select(id=>positions[id]).ToArray()));
                void Triangle(Vector3 a,Vector3 b,Vector3 c,Color ca,Color cb,Color cc,Vector3 ta,Vector3 tb,Vector3 tc,bool? waterFace=null,bool shoreBed=false,bool landRock=false)
                {
                    var n=(c-a).Cross(b-a);
                    if(n.Y<0){(b,c)=(c,b);(cb,cc)=(cc,cb);(tb,tc)=(tc,tb);n=-n;}
                    if(n.LengthSquared()<1e-12f)return;
                    _faces.Add(new(t.Tile,a,b,c,n,waterFace??(t.Terrain==SuefTerrainKind.OpenWater),ca,cb,cc,ta,tb,tc,ShoreBed:shoreBed,LandRock:landRock));
                    normals[a]=normals.GetValueOrDefault(a)+n;
                    normals[b]=normals.GetValueOrDefault(b)+n;
                    normals[c]=normals.GetValueOrDefault(c)+n;
                }
                Vector3 Ring(Vector3 edge,float radius,float fraction)
                {
                    var v=top.Lerp(edge,radius);v.Y=Mathf.Lerp(top.Y,edge.Y,fraction);return v;
                }
                if(bankRelief)
                {
                    var cid=t.Tile.FineStrategicCellId;
                    bool sharedLake=candidateFaces is not null&&
                        (fault is null||!fault.Geography.Ocean.Contains(cid))&&
                        (!water||candidateLakeTiles!.Contains(cid));
                    var bedTop=Position(row.Center,(Center(row.Tile)-sea)/1_000_000f);
                    // Frozen aquatic tiles share their frozen state with
                    // the exposed ground. Snow is an opaque terrestrial
                    // cover, not another horizontal sea-ice plane.
                    bool frozenBed=t.Terrain==SuefTerrainKind.FrozenWater;
                    var groundTint=frozenBed?EnvironmentalTint(SuefTerrainKind.FrozenPlain):tint;
                    StrategicCellId? predominant=null;
                    if(water&&!frozenBed&&!CoastalBeach)
                    {
                        // Same one-hop neighbors regardless of camera/zoom.
                        // Only the bed material is inherited, not land cover
                        // data, trees, terrain class or economic functions.
                        var adjacent=fault is not null?fault.Topology.Cells[checked((int)cid.Value-1)].AdjacentCellIds:
                            Edges(cid).SelectMany(Incident).Where(id=>id!=cid&&materialTiles!.ContainsKey(id)).Distinct().ToArray();
                        predominant=SuefCoastalMaterialDonor.Select(adjacent.Select(id=>{
                            var land=materialTiles![id];
                            return new SuefCoastalMaterialDonor.Candidate(id,land.State.Terrain,land.LandCover);
                        }),EnvironmentalPalette);
                        if(predominant is { } id)groundTint=ReliefTileColor(materialTiles![id]);
                        else if(fault is not null)
                        {
                            // An isolated exposed shoal has no adjacent land
                            // to inherit. Use its existing climate as a visual
                            // fallback, without introducing a terrestrial tile.
                            var climate=fault.Geography.Tiles[checked((int)cid.Value-1)];
                            groundTint=EnvironmentalPalette?ClimateTint(
                                SuefLandCoverReading.FromClimate(fault.EffectiveMoistureAt(cid),climate.TemperatureRaw),
                                false,row.Tile.RelativeElevationRaw):new Color("#958875");
                        }
                        else groundTint=new Color("#958875"); // no undisclosed climate lookup
                    }
                    // One physical coverage law, two base materials.
                    // Full snow remains an opaque cover. Partial snow
                    // attenuates exposed rock, not the physical gradient.
                    bool shoreBlend=water&&!frozenBed&&CoastalBeach;
                    float snow=row.Tile.LandCover is { } cover?cover.SnowMicro/1_000_000f:
                        t.Terrain is SuefTerrainKind.FrozenPlain or SuefTerrainKind.FrozenHill or SuefTerrainKind.FrozenHighland or SuefTerrainKind.FrozenMountain?1f:0f;
                    bool landBlend=!water&&snow<1f;
                    var blend=shoreBlend||landBlend?
                        new SuefExposedShoreMaterial.VertexBlend<(ulong Vertex,ulong Edge,double Fraction)>():null;
                    var shoreFaces=blend is null?null:new List<(int Face,
                        (ulong Vertex,ulong Edge,double Fraction) A,
                        (ulong Vertex,ulong Edge,double Fraction) B,
                        (ulong Vertex,ulong Edge,double Fraction) C)>();
                    var centerKey=(0UL,0UL,0d);
                    var ownCorners=new Dictionary<StrategicVertexId,Vector3>();
                    var outlineCorners=new Dictionary<StrategicVertexId,Vector3>();
                    var surfaceTop=top;
                    void Outline(StrategicVertexId id,Vector3 point)
                    {
                        if(!outlineCorners.TryGetValue(id,out var previous)||point.Y>previous.Y)outlineCorners[id]=point;
                    }
                    foreach(var eid in Edges(cid))
                    {
                        var (u,v)=Ends(eid);
                        var p=Bank(eid,cid);
                        var sectorTint=groundTint;
                        if(water&&!frozenBed&&!CoastalBeach)
                        {
                            // The existing fan sector spans precisely this
                            // edge. Copy its actual land neighbor, or use
                            // the tile-level majority/climate fallback.
                            var across=Incident(eid).FirstOrDefault(id=>id!=cid);
                            if(materialTiles!.TryGetValue(across,out var neighbor))
                            {
                                var donor=SuefCoastalMaterialDonor.SelectSector(
                                    new(across,neighbor.State.Terrain,neighbor.LandCover),predominant);
                                if(donor is { } id&&donor!=predominant)
                                    sectorTint=ReliefTileColor(materialTiles![id]);
                            }
                        }
                        float Level(double h)=>(float)((h-sea)/1_000_000d);
                        Vector3 Point(double f,double h)=>Position(f==0d?flat.Vertices[u]:f==1d?flat.Vertices[v]:
                            flat.Vertices[u].Lerp(flat.Vertices[v],(float)f),Level(h));
                        Vector3 Tex(double f)=>textureVertices[u].Lerp(textureVertices[v],(float)f);
                        ownCorners[u]=Point(0,p.At(0));ownCorners[v]=Point(1,p.At(4));
                        Outline(u,ownCorners[u]);Outline(v,ownCorners[v]);
                        SuefRetainedLakeFringe.LakeStage? Fringe(int q)=>
                            !sharedLake&&!water&&scopedRelief is not null&&scopedRelief.LakeFringe.TryGetValue(new(cid,eid,q),out var stage)?stage:null;
                        SuefLakeWetFaceGeometry.Face? CandidateFace(int q)=>
                            sharedLake&&candidateFaces!.TryGetValue(new(cid,eid,q),out var face)?face:null;
                        if(water)
                        {
                            var left=ownCorners[u];var right=ownCorners[v];
                            left.Y=Mathf.Max(left.Y,top.Y);right.Y=Mathf.Max(right.Y,top.Y);
                            Outline(u,left);Outline(v,right);
                        }
                        var fractions=new SortedSet<double>{0,.25,.5,.75,1};
                        if(walls!.TryGetValue(eid,out var wall))
                        {
                            foreach(var tri in wall.Triangles)
                                foreach(var w in new[]{tri.A,tri.B,tri.C})fractions.Add(w.Fraction);
                            if(Incident(eid).All(localIds.Contains))faultEdges.Add(eid);
                        }
                        double H(double f){int k=Math.Min(3,(int)(f*4));return p.At(k)+(p.At(k+1)-(double)p.At(k))*(f*4-k);}
                        // Exact canonical positions, not the float UV anchors.
                        var tileCenter=row.Tile.Center;
                        var gu=canonicalVertices[u];var gv=canonicalVertices[v];
                        var rockWeights=new double[4];
                        var slopeLosses=new double[4];
                        for(int k=0;k<4;k++)
                        {
                            var face=SuefGeometricTerrain.Face(tileCenter,gu,gv,Center(row.Tile),p,k);
                            rockWeights[k]=water?SuefExposedShoreMaterial.Coverage(face.Gradient):face.RockCoverage;
                            slopeLosses[k]=face.SlopeLoss;
                        }
                        channels.TryGetValue(eid,out var channel);
                        bool joinU=junctions.TryGetValue(u,out var atU),joinV=junctions.TryGetValue(v,out var atV);
                        if(channel is not null&&fractions.Count!=5)
                            throw new InvalidOperationException("River channel requires intact canonical fan quarters.");
                        // At an exposed receiving-side corner the whole
                        // existing quarter is partitioned by the approach,
                        // rather than stretching a triangular cap to shore.
                        bool Corridor(StrategicVertexId id)=>_riverShoreJoins.TryGetValue(id,out var shore)&&
                            shore.Body==cid&&bedTop.Y<DrawHeight((float)(shore.Stage/1_000_000m))&&
                            ownCorners[id].Y>DrawHeight((float)(shore.Stage/1_000_000m));
                        bool corridorU=Corridor(u),corridorV=Corridor(v);
                        if(channel is null)
                        {
                            if(joinU&&!corridorU)fractions.Add(CapFraction(u,v));
                            if(joinV&&!corridorV)fractions.Add(1d-CapFraction(v,u));
                        }
                        var fs=fractions.ToArray();
                        SuefRiverReliefChannel.BankStation Station(double f)
                        {
                            if(f==0d&&joinU)return atU![cid];
                            if(f==1d&&joinV)return atV![cid];
                            if(channel is null)return default;
                            int i=(int)(4d*f);var sample=channel.Stations[i];
                            return new(channel.Shoulder(cid,i),channel.WaterFraction(cid,i),sample.WaterDropRaw,sample.BedDropRaw);
                        }
                        int channelStart=_faces.Count;
                        Vector3 ChannelCenter(double f,decimal drop)
                        {
                            var point=Point(f,H(f));
                            point.Y-=DrawHeight((float)(drop/1_000_000m));
                            return point;
                        }
                        for(int j=0;j+1<fs.Length;j++)
                        {
                            var a=Point(fs[j],H(fs[j]));var b=Point(fs[j+1],H(fs[j+1]));
                            var ta=Tex(fs[j]);var tb=Tex(fs[j+1]);
                            var bedTint=shoreBlend?new Color("#dbc68f"):sectorTint;
                            var sa=Station(fs[j]);var sb=Station(fs[j+1]);
                            bool approachU=corridorU&&fs[j]==0d,approachV=corridorV&&fs[j+1]==1d;
                            if(approachU||approachV)
                            {
                                // O = nominal corner; E = outer quarter
                                // endpoint; C = original radial center.
                                // P is the exact same cap end as the dry
                                // bank. R-Q is a nonzero segment of the
                                // actual waterline, not a point at C.
                                var id=approachU?u:v;var other=approachU?v:u;
                                var o=approachU?a:b;var e=approachU?b:a;
                                var to=approachU?ta:tb;var te=approachU?tb:ta;
                                var station=approachU?sa:sb;
                                double f=CapFraction(id,other);
                                double edgeF=approachU?f:1d-f;
                                var cap=Point(edgeF,H(edgeF));var tc=Tex(edgeF);
                                float level=DrawHeight((float)(_riverShoreJoins[id].Stage/1_000_000m));
                                float radial=(o.Y-level)/(o.Y-bedTop.Y);
                                var rPoint=o.Lerp(bedTop,radial);rPoint.Y=level;
                                var tr=to.Lerp(textureTop,radial);
                                // Solve against the original linear fan.
                                var crossing=SuefRiverReliefChannel.ApproachCrossing(
                                    o.Y,bedTop.Y,e.Y,level,f*4d);
                                var q=o+(bedTop-o)*(float)crossing.Radial+(e-o)*(float)crossing.Lateral;
                                var tq=to+(textureTop-to)*(float)crossing.Radial+(te-to)*(float)crossing.Lateral;
                                if(cap.Y<=level){q=cap;tq=tc;}else q.Y=level;
                                var baseO=ChannelCenter(approachU?0d:1d,station.BedDropRaw);
                                var axisO=ChannelCenter(approachU?0d:1d,station.WaterDropRaw);
                                var baseR=rPoint;
                                baseR.Y-=DrawHeight((float)((station.BedDropRaw-station.WaterDropRaw)/1_000_000m));
                                var color=new Color(bedTint.R,bedTint.G,bedTint.B,
                                    (float)rockWeights[approachU?0:3]*(1f-snow));
                                int patchStart=_faces.Count;
                                void GroundPatch(Vector3 x,Vector3 y,Vector3 z,Vector3 tx,Vector3 ty,Vector3 tz)
                                    =>Triangle(x,y,z,color,color,color,tx,ty,tz,false,shoreBlend,landBlend);
                                // Two cut faces and the complementary
                                // original quarter, with common radial
                                // bed endpoint on both body sectors.
                                GroundPatch(baseO,cap,q,to,tc,tq);
                                GroundPatch(baseO,q,baseR,to,tq,tr);
                                GroundPatch(cap,e,q,tc,te,tq);
                                GroundPatch(e,bedTop,q,te,textureTop,tq);
                                GroundPatch(q,bedTop,baseR,tq,textureTop,tr);
                                var tintWater=ReliefTileColor(row.Tile with {State=t with {
                                    Terrain=SuefTerrainKind.OpenWater},LandCover=null});
                                int surfaceStart=_faces.Count;
                                var contact=q;var contactTex=tq;
                                if(cap.Y<=level)
                                {
                                    float cut=(o.Y-level)/(o.Y-cap.Y);
                                    contact=o.Lerp(cap,cut);contact.Y=level;
                                    contactTex=to.Lerp(tc,cut);
                                }
                                else Triangle(axisO,cap,q,tintWater,tintWater,tintWater,to,tc,tq,true);
                                Triangle(axisO,contact,rPoint,tintWater,tintWater,tintWater,to,contactTex,tr,true);
                                _physicalShoreContacts.Add((surfaceStart,_faces.Count-surfaceStart,rPoint,contact));
                                _riverShoreFaces.Add((id,cid,eid),(Start:patchStart,Count:_faces.Count-patchStart,
                                    Bed:baseO,Axis:axisO,Wet:rPoint));
                                // Fall through to submit the original
                                // lake/ocean polygon, without duplication
                                // of its wet half-plane.
                            }
                            else if(channel is not null||sa.Shoulder>0m||sb.Shoulder>0m)
                            {
                                // Replace the original triangle, rather
                                // than overlay a second ground surface.
                                int patchStart=_faces.Count;
                                float fa=(float)sa.Shoulder,fb=(float)sb.Shoulder;
                                var lipA=a.Lerp(bedTop,fa);var lipB=b.Lerp(bedTop,fb);
                                var lipTA=ta.Lerp(textureTop,fa);var lipTB=tb.Lerp(textureTop,fb);
                                var baseA=ChannelCenter(fs[j],sa.BedDropRaw);var baseB=ChannelCenter(fs[j+1],sb.BedDropRaw);
                                var axisA=ChannelCenter(fs[j],sa.WaterDropRaw);var axisB=ChannelCenter(fs[j+1],sb.WaterDropRaw);
                                float wa=(float)sa.WaterFraction,wb=(float)sb.WaterFraction;
                                var wetA=baseA.Lerp(lipA,wa);wetA.Y=axisA.Y;
                                var wetB=baseB.Lerp(lipB,wb);wetB.Y=axisB.Y;
                                // A shore lip may already lie under the
                                // original lake/sea plane. Never raise bedrock.
                                var groundWetA=wetA;groundWetA.Y=Mathf.Min(wetA.Y,lipA.Y);
                                var groundWetB=wetB;groundWetB.Y=Mathf.Min(wetB.Y,lipB.Y);
                                var wetTA=ta.Lerp(lipTA,wa);var wetTB=tb.Lerp(lipTB,wb);
                                var landColor=new Color(bedTint.R,bedTint.G,bedTint.B,(float)rockWeights[Math.Min(3,(int)((fs[j]+fs[j+1])*2d))]*(1f-snow));
                                double Grade(Vector3 lip,Vector3 bottom)
                                {
                                    double run=new Vector2(lip.X-bottom.X,lip.Z-bottom.Z).Length();
                                    return run>0d?Math.Abs(lip.Y-bottom.Y)/run:0d;
                                }
                                var cutColor=new Color(bedTint.R,bedTint.G,bedTint.B,
                                    (float)SuefGeometricTerrain.Coverage(
                                        Math.Max(Grade(lipA,baseA),Grade(lipB,baseB)))*(1f-snow));
                                void Ground(Vector3 x,Vector3 y,Vector3 z,Vector3 tx,Vector3 ty,Vector3 tz,Color color)
                                    =>Triangle(x,y,z,color,color,color,tx,ty,tz,false,false,landBlend);
                                Ground(bedTop,lipA,lipB,textureTop,lipTA,lipTB,landColor);
                                Ground(lipA,groundWetA,groundWetB,lipTA,wetTA,wetTB,cutColor);
                                Ground(lipA,groundWetB,lipB,lipTA,wetTB,lipTB,cutColor);
                                Ground(groundWetA,baseA,baseB,wetTA,ta,tb,cutColor);
                                Ground(groundWetA,baseB,groundWetB,wetTA,tb,wetTB,cutColor);
                                var riverTint=ReliefTileColor(row.Tile with {State=t with {Terrain=SuefTerrainKind.OpenWater},LandCover=null});
                                bool shoreA=fs[j]==0d&&_riverShoreJoins.ContainsKey(u);
                                bool shoreB=fs[j+1]==1d&&_riverShoreJoins.ContainsKey(v);
                                // On the body side preserve the existing
                                // polygon. Clip new water to the dry
                                // half-plane of the original fan.
                                decimal? bodyStage=shoreA&&_riverShoreJoins[u].Body==cid?_riverShoreJoins[u].Stage:
                                    shoreB&&_riverShoreJoins[v].Body==cid?_riverShoreJoins[v].Stage:null;
                                void Surface(Vector3 x,Vector3 y,Vector3 z,Vector3 tx,Vector3 ty,Vector3 tz,
                                    float hx,float hy,float hz)
                                {
                                    if(bodyStage is null)
                                    {
                                        Triangle(x,y,z,riverTint,riverTint,riverTint,tx,ty,tz,true);return;
                                    }
                                    float level=DrawHeight((float)(bodyStage.Value/1_000_000m));
                                    var input=new[]{(P:x,T:tx,H:hx),(P:y,T:ty,H:hy),(P:z,T:tz,H:hz)};
                                    var poly=new List<(Vector3 P,Vector3 T)>();
                                    for(int k=0;k<3;k++)
                                    {
                                        var l=input[k];var r=input[(k+1)%3];
                                        bool dry=l.H>=level,next=r.H>=level;
                                        if(dry)
                                        {
                                            var pos=l.P;if(l.H==level)pos.Y=level;
                                            poly.Add((pos,l.T));
                                        }
                                        if(dry!=next)
                                        {
                                            float f=(level-l.H)/(r.H-l.H);
                                            var pos=l.P.Lerp(r.P,f);pos.Y=level;
                                            poly.Add((pos,l.T.Lerp(r.T,f)));
                                        }
                                    }
                                    for(int k=1;k+1<poly.Count;k++)
                                        Triangle(poly[0].P,poly[k].P,poly[k+1].P,riverTint,riverTint,riverTint,
                                            poly[0].T,poly[k].T,poly[k+1].T,true);
                                }
                                float origWetA=Mathf.Lerp(a.Y,lipA.Y,wa),origWetB=Mathf.Lerp(b.Y,lipB.Y,wb);
                                Surface(axisA,wetA,wetB,ta,wetTA,wetTB,a.Y,origWetA,origWetB);
                                Surface(axisA,wetB,axisB,ta,wetTB,tb,a.Y,origWetB,b.Y);
                                int count=_faces.Count-patchStart;
                                if(fs[j]==0d&&joinU)
                                {
                                    if(shoreA)_riverShoreFaces.Add((u,cid,eid),(Start:patchStart,Count:count,Bed:baseA,Axis:axisA,Wet:wetA));
                                    else _riverJunctionFaces.Add((u,cid,eid),(patchStart,count,baseA,axisA,wetA));
                                }
                                if(fs[j+1]==1d&&joinV)
                                {
                                    if(shoreB)_riverShoreFaces.Add((v,cid,eid),(Start:patchStart,Count:count,Bed:baseB,Axis:axisB,Wet:wetB));
                                    else _riverJunctionFaces.Add((v,cid,eid),(patchStart,count,baseB,axisB,wetB));
                                }
                                // Ordinary dry channels have no original
                                // water polygon; body patches do.
                                if(bodyStage is null)continue;
                            }
                            else
                            {
                            int bedIndex=_faces.Count;
                            Triangle(bedTop,a,b,bedTint,bedTint,bedTint,textureTop,ta,tb,false,shoreBlend,landBlend);
                            if(blend is not null&&_faces.Count>bedIndex)
                            {
                                // Actual terrain is the bedrock body; no
                                // detached boulders or fabricated cliffs.
                                // Slope uses unamplified heights and the
                                // canonical tangent plane, never screen Y.
                                // Use the unsplit quarter triangle for a
                                // stable weight, independent of wall subdivisions.
                                int segment=Math.Min(3,(int)((fs[j]+fs[j+1])*2d));
                                double weight=rockWeights[segment];
                                (ulong,ulong,double) Key(double f)=>f==0d?(u.Value,0UL,0d):
                                    f==1d?(v.Value,0UL,0d):(0UL,eid.Value,f);
                                var ka=Key(fs[j]);var kb=Key(fs[j+1]);
                                blend.Add(centerKey,weight);blend.Add(ka,weight);blend.Add(kb,weight);
                                if(_faces[bedIndex].B!=a)(ka,kb)=(kb,ka);
                                shoreFaces!.Add((bedIndex,centerKey,ka,kb));
                            }
                            }
                            int quarter=Math.Min(3,(int)((fs[j]+fs[j+1])*2d));
                            var fringe=Fringe(quarter);
                            if(sharedLake)
                            {
                                // Submit the conserved quarter polygon only once, even
                                // when the bed has extra fault-wall subdivisions.
                                if(fs[j]==quarter/4d&&CandidateFace(quarter) is { } candidateFace)
                                {
                                    float y=DrawHeight((float)(candidateFace.RelativeLevelSumRaw/2_000_000d));
                                    var waterTint=ReliefTileColor(row.Tile with {State=t with {
                                        Terrain=candidateFace.Frozen?SuefTerrainKind.FrozenWater:SuefTerrainKind.OpenWater},LandCover=null});
                                    var first=Point(quarter/4d,p.At(quarter));
                                    var second=Point((quarter+1)/4d,p.At(quarter+1));
                                    var texFirst=Tex(quarter/4d);var texSecond=Tex((quarter+1)/4d);
                                    (Vector3 P,Vector3 T) WetPoint(SuefLakeWetFaceGeometry.Point bary)
                                    {
                                        float f=(float)bary.U,g=(float)bary.V;
                                        var pos=bedTop+(first-bedTop)*f+(second-bedTop)*g;pos.Y=y;
                                        return (pos,textureTop+(texFirst-textureTop)*f+(texSecond-textureTop)*g);
                                    }
                                    var poly=candidateFace.Polygon.Select(WetPoint).ToArray();
                                    int start=_faces.Count;
                                    for(int k=1;k+1<poly.Length;k++)
                                        Triangle(poly[0].P,poly[k].P,poly[k+1].P,waterTint,waterTint,waterTint,
                                            poly[0].T,poly[k].T,poly[k+1].T,!candidateFace.Frozen);
                                    if(_faces.Count>start)_candidateLakeTriangles.Add(new(cid,eid,quarter),(start,_faces.Count-start,y));
                                    if(bedTop.Y<y)surfaceTop.Y=Mathf.Max(surfaceTop.Y,y);
                                    if(quarter==0){var corner=first;corner.Y=Mathf.Max(corner.Y,y);Outline(u,corner);}
                                    if(quarter==3){var corner=second;corner.Y=Mathf.Max(corner.Y,y);Outline(v,corner);}
                                }
                            }
                            else if(water||fringe.HasValue)
                            {
                                // Same clipper for retained water and connected sub-stage land.
                                float y=DrawHeight((float)((water?(row.Tile.RelativeWaterLevelRaw??0d):fringe!.Value.LevelRaw)/1_000_000d));
                                var waterTint=water?tint:ReliefTileColor(scopedRelief!.Tiles[fringe!.Value.Source]);
                                bool liquid=water?t.Terrain==SuefTerrainKind.OpenWater:!fringe!.Value.Frozen;
                                if(bedTop.Y<y)surfaceTop.Y=Mathf.Max(surfaceTop.Y,y);
                                if(fs[j]==0d){var corner=a;corner.Y=Mathf.Max(corner.Y,y);Outline(u,corner);}
                                if(fs[j+1]==1d){var corner=b;corner.Y=Mathf.Max(corner.Y,y);Outline(v,corner);}
                                var input=new[]{(P:bedTop,T:textureTop),(P:a,T:ta),(P:b,T:tb)};
                                var poly=new List<(Vector3 P,Vector3 T)>();
                                for(int k=0;k<3;k++)
                                {
                                    var l=input[k];var r=input[(k+1)%3];
                                    bool wet=l.P.Y<y,next=r.P.Y<y;
                                    if(wet)poly.Add((new(l.P.X,y,l.P.Z),l.T));
                                    if(wet!=next)
                                    {
                                        float f=(y-l.P.Y)/(r.P.Y-l.P.Y);
                                        var cut=l.P.Lerp(r.P,f);cut.Y=y;
                                        poly.Add((cut,l.T.Lerp(r.T,f)));
                                    }
                                }
                                for(int k=1;k+1<poly.Count;k++)
                                    Triangle(poly[0].P,poly[k].P,poly[k+1].P,waterTint,waterTint,waterTint,
                                        poly[0].T,poly[k].T,poly[k+1].T,liquid);
                            }
                        }
                        if(channel is not null)
                        {
                            var middle=channel.Stations[2];
                            _riverChannels.Add((eid,cid),(channelStart,_faces.Count-channelStart,
                                ChannelCenter(.5d,middle.BedDropRaw),ChannelCenter(.5d,middle.WaterDropRaw)));
                        }
                        // Each half follows its own bank. A port may use
                        // just one side; a road never invents a common height.
                        if(scoped)
                        {
                            var mid=Point(.5,p.At(2));
                            var edgeKey=u.Value<v.Value?(u,v):(v,u);
                            halves[(t.Tile,edgeKey.Item1,edgeKey.Item2)]=new[]{top,top.Lerp(mid,.45f),top.Lerp(mid,.78f),mid};
                        }
                        int sector=Enumerable.Range(0,ids.Count).First(i=>
                            (ids[i]==u&&ids[(i+1)%ids.Count]==v)||(ids[i]==v&&ids[(i+1)%ids.Count]==u));
                        if(!water)
                        {
                            // Retain the existing deterministic tree site,
                            // but place it on the actual piecewise fan rather
                            // than interpolating through a possible ridge.
                            ulong seed=(t.Tile.FineStrategicCellId.Value*31UL+(ulong)sector*17UL)%97UL;
                            float variation=(float)seed/96f;
                            double fraction=.25d+.5d*(.18f+.64f*variation);
                            int segment=Math.Min(3,(int)(fraction*4d));
                            var ground=bedTop.Lerp(Point(fraction,H(fraction)),.78f);
                            double slopeLoss=slopeLosses[segment];
                            var treeStage=Fringe(segment);
                            var candidateTreeStage=CandidateFace(segment);
                            bool dryTree=sharedLake?candidateTreeStage is null||
                                ground.Y>=DrawHeight((float)(candidateTreeStage.RelativeLevelSumRaw/2_000_000d)):
                                treeStage is null||ground.Y>=DrawHeight((float)(treeStage.Value.LevelRaw/1_000_000d));
                            // The existing tree site is 78% of the way
                            // from center to bank: keep it outside the cut.
                            double treeShoulder=channel is null?0d:
                                (double)channel.Shoulder(cid,segment)*(1d-(4d*fraction-segment))+
                                (double)channel.Shoulder(cid,segment+1)*(4d*fraction-segment);
                            if(dryTree&&treeShoulder<1d-.78d&&
                                Tree(t.Tile,t.Terrain,visible,sector,ground,ground,footprint,row.Tile.LandCover,ids.Count) is { } tree)
                            {
                                // Existing stable seed is reused, with a
                                // separate rank from the same identity.
                                double rank=((seed*37UL)%97UL+.5d)/97d;
                                SlopeTreeCandidates++;
                                if(rank>=slopeLoss)_trees.Add(tree);
                                else SlopeSuppressedTrees++;
                            }
                        }
                    }
                    if(blend is not null)
                    {
                        float stage=DrawHeight((float)((row.Tile.RelativeWaterLevelRaw??0d)/1_000_000d));
                        Color Tint(Color basis,float coverage)=>new(basis.R,basis.G,basis.B,
                            shoreBlend?coverage:coverage*(1f-snow));
                        foreach(var s in shoreFaces!)
                        {
                            var f=_faces[s.Face];
                            float ca=blend.Read(s.A),cb=blend.Read(s.B),cc=blend.Read(s.C);
                            _faces[s.Face]=f with {CA=Tint(f.CA,ca),CB=Tint(f.CB,cb),CC=Tint(f.CC,cc)};
                            if(shoreBlend&&Mathf.Max(f.A.Y,Mathf.Max(f.B.Y,f.C.Y))>stage)
                            {
                                if(Mathf.Min(ca,Mathf.Min(cb,cc))<0.5f)ExposedSandFaces++;
                                if(Mathf.Max(ca,Mathf.Max(cb,cc))>=0.5f)ExposedRockFaces++;
                            }
                        }
                    }
                    if(scoped)sites[t.Tile]=new SiteGeometry(top,footprint,visible,ids.Select(id=>ownCorners[id]).ToArray());
                    rendered.Add(new(row.Tile,Screen(surfaceTop),ids.Select(id=>Screen(outlineCorners[id])).ToArray()));
                    continue;
                }
                for(int i=0;i<ids.Count;i++)
                {
                    var ia=ids[i];var ib=ids[(i+1)%ids.Count];
                    var a=positions[ia];var b=positions[ib];
                    var ta=textureVertices[ia];var tb=textureVertices[ib];
                    bool ice=t.Terrain==SuefTerrainKind.FrozenWater;
                    var ca=colors[(ia,water,visible,ice)];var cb=colors[(ib,water,visible,ice)];
                    var ordered=ia.Value<ib.Value?(ia,ib):(ib,ia);
                    var midpoint=(a+b)*0.5f;
                    if(water){Triangle(top,a,b,tint,ca,cb,textureTop,ta,tb);halves.Add((t.Tile,ordered.Item1,ordered.Item2),new[]{top,midpoint});continue;}
                    // For continuous terrain do not impose the historical
                    // nonlinear height-band profile on intermediate rings.
                    float h1=continuous?0.45f:0.42525f,h2=continuous?0.78f:0.876096f;
                    var a1=Ring(a,0.45f,h1);var b1=Ring(b,0.45f,h1);
                    var a2=Ring(a,0.78f,h2);var b2=Ring(b,0.78f,h2);
                    var ta1=textureTop.Lerp(ta,0.45f);var tb1=textureTop.Lerp(tb,0.45f);
                    var ta2=textureTop.Lerp(ta,0.78f);var tb2=textureTop.Lerp(tb,0.78f);
                    halves.Add((t.Tile,ordered.Item1,ordered.Item2),new[]{top,(a1+b1)*0.5f,(a2+b2)*0.5f,midpoint});
                    if(Tree(t.Tile,t.Terrain,visible,i,a2,b2,footprint,row.Tile.LandCover,ids.Count) is { } tree)_trees.Add(tree);
                    var ca1=tint.Lerp(ca,0.1f);var cb1=tint.Lerp(cb,0.1f);
                    var ca2=tint.Lerp(ca,0.65f);var cb2=tint.Lerp(cb,0.65f);
                    Triangle(top,a1,b1,tint,ca1,cb1,textureTop,ta1,tb1);
                    Triangle(a1,a2,b2,ca1,ca2,cb2,ta1,ta2,tb2);Triangle(a1,b2,b1,ca1,cb2,cb1,ta1,tb2,tb1);
                    Triangle(a2,a,b,ca2,ca,cb,ta2,ta,tb);Triangle(a2,b,b2,ca2,cb,cb2,ta2,tb,tb2);
                }
                rendered.Add(new(row.Tile,Screen(top),ids.Select(id=>Screen(positions[id])).ToArray()));
            }
            if(bankRelief)
            {
                foreach(var eid in faultEdges.OrderBy(id=>id.Value))
                {
                    var (u,v)=Ends(eid);
                    Vector3 P(SuefFaultWallGeometry.Vertex w)=>Position(flat.Vertices[u].Lerp(flat.Vertices[v],(float)w.Fraction),
                        (float)((w.HeightRaw-sea)/1_000_000d));
                    Vector3 T(SuefFaultWallGeometry.Vertex w)=>textureVertices[u].Lerp(textureVertices[v],(float)w.Fraction);
                    foreach(var w in walls![eid].Triangles)
                    {
                        var a=P(w.A);var b=P(w.B);var c=P(w.C);var n=(c-a).Cross(b-a);
                        if(n.LengthSquared()<1e-12f)continue;
                        // An actual fault scarp exposes the structural
                        // rock body, independent of either bank's biome,
                        // water class or sand/bedrock comparison mode.
                        // Alpha one selects full rock in the shared shader.
                        var tint=new Color("#726960");
                        _faces.Add(new(new PhysicalTacticalTileId(source.Physical,w.LowerBank),a,b,c,n,false,tint,tint,tint,T(w.A),T(w.B),T(w.C),true));
                        FaultWallFaces++;
                    }
                }
                var lines=new List<Vector2>();
                // Local actual bank profiles, not a collapsed common vertex.
                var riverByEdge=source.Rivers.ToDictionary(r=>r.Edge.FineStrategicEdgeId);
                var reviewRivers=fault?.Rivers.Rivers.ToDictionary(r=>r.Edge!.Value);
                // Only disclosed receiving rows in play; no hidden world
                // access or inferred receiver from a shared vertex.
                var mouthRows=local.ToDictionary(t=>t.Tile.State.Tile.FineStrategicCellId);
                var submittedMouths=new List<int>();
                var submittedMouthEdges=new List<StrategicEdgeId>();
                if(candidateRivers is not null)
                {
                    // The same clipped centerlines are now rasterized in
                    // the terrain's depth buffer rather than painted above
                    // water/ice in screen space. No extra hydraulic work.
                    UsesDepthTestedRivers=true;
                    var riverVertices=new List<Vector3>();
                    var riverColors=new List<Color>();var riverTextures=new List<Vector3>();
                    // The calibrated playable view uses world-space
                    // patches on the very same fan as the ground, not
                    // camera-facing strokes. Clip by the original water
                    // plane; never paint over a lake or sea (even ice).
                    float? WetPlane(StrategicCellId cell,StrategicEdgeId edge,int quarter)
                    {
                        var tile=materialTiles![cell];
                        if(candidateFaces!.TryGetValue(new(cell,edge,quarter),out var wet))
                            return DrawHeight((float)(wet.RelativeLevelSumRaw/2_000_000d));
                        if(Water(tile.State.Terrain)&&!candidateLakeTiles!.Contains(cell))
                            return DrawHeight((float)((tile.RelativeWaterLevelRaw??0d)/1_000_000d));
                        return null;
                    }
                    List<(Vector3 P,Vector3 T)> ClipRiver(IReadOnlyList<(Vector3 P,Vector3 T)> points,Func<Vector3,float> distance)
                    {
                        var poly=new List<(Vector3 P,Vector3 T)>();
                        for(int k=0;k<points.Count;k++)
                        {
                            var a=points[k];var b=points[(k+1)%points.Count];
                            float da=distance(a.P),db=distance(b.P);
                            bool inside=da>=0f,next=db>=0f;
                            if(inside)poly.Add(a);
                            if(inside!=next)
                            {
                                float f=da/(da-db);
                                poly.Add((a.P.Lerp(b.P,f),a.T.Lerp(b.T,f)));
                            }
                        }
                        return poly;
                    }
                    Color RiverTint(StrategicCellId cell)
                    {
                        var tile=materialTiles![cell];
                        return ReliefTileColor(tile with {State=tile.State with {Terrain=SuefTerrainKind.OpenWater},LandCover=null});
                    }
                    void Patch(IReadOnlyList<(Vector3 P,Vector3 T)> points,float? stage,Color tint)
                    {
                        var poly=stage is null?points:ClipRiver(points,p=>p.Y-stage.Value);
                        for(int k=1;k+1<poly.Count;k++)
                        {
                            if((poly[k].P-poly[0].P).Cross(poly[k+1].P-poly[0].P).Y==0f)continue;
                            foreach(var v in new[]{poly[0],poly[k],poly[k+1]})
                            {riverVertices.Add(v.P);riverTextures.Add(v.T);riverColors.Add(tint);}
                        }
                    }
                    Vector3 BankPoint(StrategicEdgeId edge,StrategicCellId cell,decimal f)
                    {
                        var (u,v)=Ends(edge);var p=Bank(edge,cell);
                        int q=Math.Min(3,(int)(f*4m));
                        double h=p.At(q)+(p.At(q+1)-(double)p.At(q))*(double)(f*4m-q);
                        return Position(flat.Vertices[u].Lerp(flat.Vertices[v],(float)f),(float)((h-sea)/1_000_000d));
                    }
                    Vector3 BankCenter(StrategicCellId cell)=>Position(mouthRows[cell].Center,
                        (Center(mouthRows[cell].Tile)-sea)/1_000_000f);
                    Vector3 BankTexture(StrategicEdgeId edge,decimal f)
                    {
                        var (u,v)=Ends(edge);
                        return textureVertices[u].Lerp(textureVertices[v],(float)f);
                    }
                    Vector3 CenterTexture(StrategicCellId cell)=>V(materialTiles![cell].Center)*textureScale;
                    void Surface(SuefLakeRiverReview.Reach reach,decimal a,decimal b)
                    {
                        int quarter=Math.Min(3,(int)(a*4m));
                        foreach(var bank in reach.SurfaceBanks)
                        {
                            if(!localIds.Contains(bank.Cell))continue;
                            float Width(decimal f)
                            {
                                int i=Math.Min(3,(int)(f*4m));
                                return (float)(bank.Fractions[i]+(bank.Fractions[i+1]-bank.Fractions[i])*(f*4m-i));
                            }
                            var p=BankPoint(reach.Edge,bank.Cell,a);var q=BankPoint(reach.Edge,bank.Cell,b);
                            var c=BankCenter(bank.Cell);
                            var ta=BankTexture(reach.Edge,a);var tb=BankTexture(reach.Edge,b);
                            var tc=CenterTexture(bank.Cell);
                            Patch(new[]{(p,ta),(q,tb),(q.Lerp(c,Width(b)),tb.Lerp(tc,Width(b))),
                                (p.Lerp(c,Width(a)),ta.Lerp(tc,Width(a)))},
                                WetPlane(bank.Cell,reach.Edge,quarter),RiverTint(bank.Cell));
                        }
                    }
                    // Visual rule only: carry the adjacent width straight
                    // towards the water, over the existing fan triangles.
                    // One rectangular strip, no new shore/channel solve.
                    void RadialSurface(SuefLakeRiverReview.Reach reach,StrategicVertexId vertex,
                        StrategicCellId body,long levelSumRaw,bool start)
                    {
                        var own=BankPoint(reach.Edge,reach.Bank,start?0m:1m);
                        var bodyCenter=BankCenter(body);
                        float stage=DrawHeight((float)((levelSumRaw/2d-sea)/1_000_000d));
                        if(own.Y<=stage||bodyCenter.Y>=stage)return;
                        Vector2 Xz(Vector3 p)=>new(p.X,p.Z);
                        var origin=Xz(own);var axis=Xz(bodyCenter)-origin;
                        float length=axis.Length();
                        if(length<=0f)return;
                        axis/=length;
                        var side=new Vector2(-axis.Y,axis.X);
                        float halfWidth=reach.SurfaceBanks.Where(b=>localIds.Contains(b.Cell))
                            .Max(b=>(float)b.Fractions[start?0:4]*(Xz(BankCenter(b.Cell))-origin).Length());
                        if(halfWidth<=0f)return;
                        float Along(Vector3 p)=>(Xz(p)-origin).Dot(axis);
                        float Across(Vector3 p)=>(Xz(p)-origin).Dot(side);
                        var tc=CenterTexture(body);var tint=RiverTint(body);
                        int firstVertex=riverVertices.Count;
                        foreach(var edge in Edges(body))
                        {
                            var (u,v)=Ends(edge);
                            if(!flat.Vertices.ContainsKey(u)||!flat.Vertices.ContainsKey(v)||
                                !textureVertices.ContainsKey(u)||!textureVertices.ContainsKey(v))continue;
                            for(int q=0;q<4;q++)
                            {
                                decimal a=q/4m,b=(q+1)/4m;
                                var triangle=new[]{(bodyCenter,tc),(BankPoint(edge,body,a),BankTexture(edge,a)),
                                    (BankPoint(edge,body,b),BankTexture(edge,b))};
                                var poly=ClipRiver(triangle,Along);
                                poly=ClipRiver(poly,p=>length-Along(p));
                                poly=ClipRiver(poly,p=>halfWidth-Across(p));
                                poly=ClipRiver(poly,p=>halfWidth+Across(p));
                                if(poly.Count>=3)
                                    Patch(poly,Mathf.Max(stage,WetPlane(body,edge,q)??stage),tint);
                            }
                        }
                        if(riverVertices.Count>firstVertex)
                            _simpleMouthRanges.Add((firstVertex,riverVertices.Count-firstVertex));
                    }
                    void Stroke(Vector3 a,Vector3 b)
                    {
                        var pa=_camera.UnprojectPosition(a);var pb=_camera.UnprojectPosition(b);
                        lines.Add(ToCanvas(pa));lines.Add(ToCanvas(pb));
                        var d=pb-pa;
                        if(d.LengthSquared()==0f)return;
                        var n=new Vector2(-d.Y,d.X).Normalized()*1.25f; // existing 2.5 px stroke
                        var forward=-_camera.GlobalTransform.Basis.Z;
                        float da=forward.Dot(a-_camera.GlobalPosition),db=forward.Dot(b-_camera.GlobalPosition);
                        if(da<=_camera.Near||db<=_camera.Near)return;
                        var al=_camera.ProjectPosition(pa+n,da);var ar=_camera.ProjectPosition(pa-n,da);
                        var bl=_camera.ProjectPosition(pb+n,db);var br=_camera.ProjectPosition(pb-n,db);
                        riverVertices.AddRange(new[]{al,ar,bl,bl,ar,br});
                        for(int k=0;k<6;k++){riverColors.Add(EnvironmentalTint(SuefTerrainKind.OpenWater));riverTextures.Add(Vector3.Up*textureScale);}
                    }
                    var localEdges=localIds.SelectMany(Edges).ToHashSet();
                    var submitted=new List<int>();
                    var exposedEnds=candidateRivers.Where(r=>r.SurfaceBanks.Count>0&&localEdges.Contains(r.Edge)).SelectMany(r=>{
                        var ends=Ends(r.Edge);
                        return new[]{(Vertex:ends.U,Visible:r.Exposed.Any(p=>p.Start==0m)),
                            (Vertex:ends.V,Visible:r.Exposed.Any(p=>p.End==1m))};
                    }).Where(p=>p.Visible).ToLookup(p=>p.Vertex);
                    foreach(var reach in candidateRivers)
                    {
                        var eid=reach.Edge;
                        if(!localEdges.Contains(eid)||!localIds.Contains(reach.Bank))continue;
                        var (u,v)=Ends(eid);
                        if(!flat.Vertices.ContainsKey(u)||!flat.Vertices.ContainsKey(v))continue;
                        var p=Bank(eid,reach.Bank);
                        Vector3 At(decimal f)
                        {
                            int q=Math.Min(3,(int)(f*4m));
                            double h=p.At(q)+(p.At(q+1)-(double)p.At(q))*(double)(f*4m-q);
                            return Position(flat.Vertices[u].Lerp(flat.Vertices[v],(float)f),(float)((h-sea)/1_000_000d));
                        }
                        int before=lines.Count,physicalStart=riverVertices.Count;
                        bool physical=scopedLake is not null&&reach.SurfaceBanks.Count>0;
                        if(channels.ContainsKey(eid))
                        {
                            submitted.Add(reach.Link);
                            // Do not let an incised reach taper to a point
                            // at an ordinary transition to a surface reach.
                            if(physical&&!junctions.ContainsKey(u)&&(exposedEnds[u].Count()>1||
                                reach.Continuation?.Vertex==u))Surface(reach,0m,.25m);
                            if(physical&&!junctions.ContainsKey(v)&&(exposedEnds[v].Count()>1||
                                reach.Continuation?.Vertex==v))Surface(reach,.75m,1m);
                        }
                        else foreach(var interval in reach.Exposed)
                        {
                            // Keep the original quarter breakpoints: a
                            // clipped line may still span several slopes.
                            var cuts=Enumerable.Range(1,3).Select(q=>q/4m)
                                .Where(f=>f>interval.Start&&f<interval.End)
                                .Prepend(interval.Start).Append(interval.End).ToArray();
                            for(int i=0;i+1<cuts.Length;i++)
                            {
                                if(physical)Surface(reach,cuts[i],cuts[i+1]);
                                else Stroke(At(cuts[i]),At(cuts[i+1]));
                            }
                        }
                        if(lines.Count>before)submitted.Add(reach.Link);
                        if(reach.Continuation is { } mouth&&mouthRows.TryGetValue(mouth.Receiver,out var receiver)&&
                            Incident(eid).All(localIds.Contains))
                        {
                            bool start=mouth.Vertex==u;
                            if(!start&&mouth.Vertex!=v)throw new InvalidOperationException("Invalid candidate mouth vertex.");
                            long corner=p.At(start?0:4);
                            long level=mouth.LevelSumRaw;
                            var ownCorners=Edges(mouth.Receiver).Where(e=>{
                                var ends=Ends(e);return ends.U==mouth.Vertex||ends.V==mouth.Vertex;
                            }).Select(e=>Bank(e,mouth.Receiver).At(Ends(e).U==mouth.Vertex?0:4)).ToArray();
                            if(ownCorners.Length!=2||ownCorners.Any(h=>h!=corner)||
                                checked(level-2L*corner)!=mouth.Approach.CornerDepthSumRaw)
                                throw new InvalidOperationException("Candidate mouth must stay on the actual hydraulic tier.");
                            decimal fraction=mouth.Approach.ShoreFraction!.Value;
                            if(fraction<=0m||fraction>=1m)throw new InvalidOperationException("Invalid candidate shore fraction.");
                            if(!_riverShoreJoins.TryGetValue(mouth.Vertex,out var joined)||joined.Body!=mouth.Receiver||
                                !channels.ContainsKey(eid))
                            {
                                if(!physical)Stroke(At(start?0m:1m),Position(flat.Vertices[mouth.Vertex].Lerp(receiver.Center,(float)fraction),
                                    (float)((level/2d-sea)/1_000_000d)));
                            }
                            submittedMouths.Add(reach.Link);submittedMouthEdges.Add(eid);
                        }
                        if(physical)
                        {
                            // Apply the same visual mouth strip to the
                            // original certified shore joins and fallback
                            // mouths. Do not replace the physical ground.
                            foreach(var vertex in new[]{u,v})
                            {
                                if(!reach.Exposed.Any(p=>vertex==u?p.Start==0m:p.End==1m))continue;
                                if(_riverShoreJoins.TryGetValue(vertex,out var shore)&&localIds.Contains(shore.Body))
                                    RadialSurface(reach,vertex,shore.Body,checked((long)(2m*shore.Stage)+2L*sea),vertex==u);
                                else if(reach.Continuation is { } m&&m.Vertex==vertex&&localIds.Contains(m.Receiver))
                                    RadialSurface(reach,vertex,m.Receiver,m.LevelSumRaw,vertex==u);
                            }
                        }
                        if(physical&&riverVertices.Count>physicalStart)
                        {
                            _physicalRiverRanges.Add(reach.Link,(physicalStart,riverVertices.Count-physicalStart));
                            if(!submitted.Contains(reach.Link))submitted.Add(reach.Link);
                        }
                    }
                    SubmittedCandidateRiverLinks=submitted.AsReadOnly();
                    SubmittedCandidateRiverSegments=lines.Count/2;
                    SubmittedRiverRibbonSegments=riverVertices.Count/6;
                    if(riverVertices.Count>0)
                    {
                        using var arrays=new global::Godot.Collections.Array();arrays.Resize((int)Mesh.ArrayType.Max);
                        arrays[(int)Mesh.ArrayType.Vertex]=riverVertices.ToArray();
                        arrays[(int)Mesh.ArrayType.Color]=riverColors.ToArray();
                        arrays[(int)Mesh.ArrayType.Normal]=Enumerable.Repeat(Vector3.Up,riverVertices.Count).ToArray();
                        arrays[(int)Mesh.ArrayType.TexUV]=riverTextures.Select(t=>new Vector2(1f,t.X)).ToArray();
                        arrays[(int)Mesh.ArrayType.TexUV2]=riverTextures.Select(t=>new Vector2(t.Y,t.Z)).ToArray();
                        _candidateRiverMesh.MaterialOverride=scopedLake is not null?_riverWaterMaterial:_riverDiagnosticMaterial;
                        var ribbon=new ArrayMesh();ribbon.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
                        ReplaceOwnedMesh(_candidateRiverMesh,ribbon);
                    }
                }
                else foreach(var eid in localIds.SelectMany(Edges).Distinct())
                {
                    if(!riverByEdge.TryGetValue(eid,out var river))continue;
                    var (u,v)=Ends(eid);
                    if(!flat.Vertices.ContainsKey(u)||!flat.Vertices.ContainsKey(v))continue;
                    var bank=(fault is not null?fault.Geography.Graph.Links[reviewRivers![eid].Flow.Link].Bank:river.Bank)??Incident(eid)[0];
                    var p=Bank(eid,bank);
                    Vector2 Point(int i)=>Screen(Position(flat.Vertices[u].Lerp(flat.Vertices[v],i/4f),
                        (p.At(i)-sea)/1_000_000f));
                    for(int i=0;i<4;i++){lines.Add(Point(i));lines.Add(Point(i+1));}
                    SuefMapMouth? mouth=river.Mouth;
                    SuefRiverMouthApproach.Terminal? reviewMouth=null;
                    if(fault is not null&&_faultMouths!.TryGetValue(eid,out var found))
                    {
                        reviewMouth=found;
                        mouth=new(found.Water,found.Approach.ShoreFraction!.Value);
                    }
                    if(mouth is not null&&mouthRows.TryGetValue(mouth.Water,out var receiver)&&
                        Incident(eid).Length==2&&Incident(eid).All(localIds.Contains))
                    {
                        if((river.To!=u&&river.To!=v)||!receiver.Tile.Boundary.Contains(river.To)||
                            receiver.Tile.RelativeWaterLevelRaw is not double stage||
                            receiver.Tile.RelativeElevationRaw is not long centerRaw||
                            mouth.ShoreFraction<=0m||mouth.ShoreFraction>=1m)
                            throw new InvalidOperationException("Invalid disclosed river mouth approach.");
                        int sample=river.To==u?0:4;
                        long corner=checked(p.At(sample)-sea);
                        // Verify against the same disclosed receiver bank
                        // and stage used for clipping, not a second world.
                        var corners=Edges(mouth.Water).Where(e=>{
                            var ends=Ends(e);return ends.U==river.To||ends.V==river.To;
                        }).Select(e=>checked(Bank(e,mouth.Water).At(Ends(e).U==river.To?0:4)-sea)).ToArray();
                        if(corners.Length!=2||corners.Any(h=>h!=corner))
                            throw new InvalidOperationException("Mouth would jump between distinct banks.");
                        decimal expected=((decimal)corner-(decimal)stage)/((decimal)corner-centerRaw);
                        if(expected!=mouth.ShoreFraction)
                            throw new InvalidOperationException("Mouth does not match the disclosed waterline.");
                        var end=Position(flat.Vertices[river.To].Lerp(receiver.Center,(float)mouth.ShoreFraction),
                            (float)(stage/1_000_000d));
                        lines.Add(Point(sample));lines.Add(Screen(end));
                        submittedMouthEdges.Add(eid);
                        if(reviewMouth is not null)submittedMouths.Add(reviewMouth.Link);
                    }
                }
                FaultRiverLines=lines.ToArray();
                SubmittedMouthLinks=submittedMouths.AsReadOnly();
                SubmittedMouthEdges=submittedMouthEdges.AsReadOnly();
            }
            using(perf.Measure(PerfPhase.MeshUpload))
            {
            ReplaceOwnedMesh(_mesh,BuildReliefMesh(normals));
            }
            using(perf.Measure(PerfPhase.ReliefAssets))
            {
                UpdateTrees();
                 BuildInfrastructure(source,sites,halves);
                BuildMilitary(source,sites,positions);
            }
            _frame=new LocalView(rendered,positions.ToDictionary(p=>p.Key,p=>Screen(p.Value)),Array.Empty<Vector2[]>(),flat.Origin,flat.Scale);
            perf.ReliefSubmission(rendered.Count,SubmittedFaces,SubmittedTreeInstances);
            _source=source;_center=center;_north=north;_zoom=zoom;
            // Diagnostic view is static between input events; water animation
            // pauses there only. Normal gameplay retains continuous rendering.
            _viewport.RenderTargetUpdateMode=_reviewGeography?SubViewport.UpdateMode.Once:SubViewport.UpdateMode.Always;
            _suspended=false;
            return _frame;
        }

        // Preserve the exact face order, winding, shared normal field,
        // vertex colors and canonical UV encoding. Submit packed arrays in
        // one call instead of five native calls for every triangle vertex.
        private ArrayMesh? BuildReliefMesh(Dictionary<Vector3,Vector3> normals)
        {
            if(_faces.Count==0)return null;
            int count=checked(_faces.Count*3),i=0;
            var vertices=new Vector3[count];var normalRows=new Vector3[count];
            var colors=new Color[count];var uv=new Vector2[count];var uv2=new Vector2[count];
            void Add(Vector3 v,Color color,Vector3 tex,bool water,Vector3? wallNormal=null,bool shoreBed=false,bool landRock=false)
            {
                vertices[i]=v;normalRows[i]=(wallNormal??normals[v]).Normalized();colors[i]=color;
                uv[i]=new Vector2(wallNormal.HasValue?-2f:shoreBed?-1f:landRock?-3f:water?1f:0f,tex.X);
                uv2[i]=new Vector2(tex.Y,tex.Z);i++;
            }
            foreach(var f in _faces)
            {
                Vector3? wall=f.Wall?f.Normal:null;
                Add(f.A,f.CA,f.TA,f.Water,wall,f.ShoreBed,f.LandRock);
                Add(f.B,f.CB,f.TB,f.Water,wall,f.ShoreBed,f.LandRock);
                Add(f.C,f.CC,f.TC,f.Water,wall,f.ShoreBed,f.LandRock);
            }
            using var arrays=new global::Godot.Collections.Array();arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex]=vertices;arrays[(int)Mesh.ArrayType.Normal]=normalRows;
            arrays[(int)Mesh.ArrayType.Color]=colors;arrays[(int)Mesh.ArrayType.TexUV]=uv;
            arrays[(int)Mesh.ArrayType.TexUV2]=uv2;
            var mesh=new ArrayMesh();mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
            return mesh;
        }

        internal PhysicalTacticalTileId? Pick(Vector2 point)
        {
            if(_frame is null||point.X<0||point.Y<0||point.X>=_size.X||point.Y>=_size.Y)return null;
            var pixel=ToViewport(point);
            var origin=_camera.ProjectRayOrigin(pixel);var direction=_camera.ProjectRayNormal(pixel);
            float best=float.PositiveInfinity;PhysicalTacticalTileId? hit=null;
            foreach(var f in _faces)
            {
                var e1=f.B-f.A;var e2=f.C-f.A;var p=direction.Cross(e2);float det=e1.Dot(p);
                if(Mathf.Abs(det)<1e-7f)continue;
                var t=origin-f.A;float u=t.Dot(p)/det;
                if(u<0||u>1)continue;
                var q=t.Cross(e1);float v=direction.Dot(q)/det;
                if(v<0||u+v>1)continue;
                float d=e2.Dot(q)/det;
                if(d>=0&&d<best){best=d;hit=f.Tile;}
            }
            return hit;
        }

        internal (PhysicalTacticalTileId Tile,Vector2 Point) Probe()
        {
            foreach(var f in _faces)
            {
                var p=ToCanvas(_camera.UnprojectPosition((f.A+f.B+f.C)/3f));
                if(Pick(p)==f.Tile)return(f.Tile,p);
            }
            throw new InvalidOperationException("No visible relief probe.");
        }
    }

    private async System.Threading.Tasks.Task VerifyReliefPerspective(Func<string,System.Threading.Tasks.Task> capture)
    {
        var relief=_playerRelief!;
        var opening=_player.CaptureContinuation().OpeningHash;
        var focus=_navigation.Center(NorthAxis);
        var flat=ReliefPresentation();
        var ids=flat.Tiles.Select(t=>t.Tile.State.Tile).ToArray();
        int faces=relief.SubmittedFaces,trees=relief.SubmittedTreeInstances;
        var original=relief.AppearanceVertices();
        var anchors=relief.TextureAnchors();
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.F7});
        var perspective=ReliefPresentation();
        if(!relief.Perspective||!ids.SequenceEqual(perspective.Tiles.Select(t=>t.Tile.State.Tile))||
            relief.SubmittedFaces!=faces||relief.SubmittedTreeInstances!=trees||
            !original.SequenceEqual(relief.AppearanceVertices()))
            throw new InvalidOperationException("Perspective changed physical mesh or tile budget.");
        relief.VerifyTextureAnchors(anchors);
        if(!flat.Tiles.Zip(perspective.Tiles,(a,b)=>a.Center.DistanceSquaredTo(b.Center)).Any(d=>d>0.01f))
            throw new InvalidOperationException("Perspective did not change projection.");
        var probe=relief.Probe();
        if(relief.Pick(probe.Point)!=probe.Tile||!ids.Contains(probe.Tile))
            throw new InvalidOperationException("Perspective ray picking lost disclosed tile identity.");
        await capture("02h_relief_perspective");
        _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.F7});
        var restored=ReliefPresentation();
        if(relief.Perspective||!flat.Tiles.Zip(restored.Tiles,(a,b)=>a.Center.DistanceSquaredTo(b.Center)).All(d=>d<0.0001f)||
            _navigation.Center(NorthAxis).DistanceSquaredTo(focus)>1e-10f||
            _player.CaptureContinuation().OpeningHash!=opening)
            throw new InvalidOperationException("Orthographic restore changed focus or authority.");
        GD.Print($"GA_SUEF_RELIEF_PERSPECTIVE_PASS same_tiles={ids.Length} terrain_faces={faces} tree_instances={trees} picking=true restore=true");
    }

    private async void ExerciseReliefSetup()
    {
        try
        {
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            _newGameCivilizations.Value=TerritorialPreview?7:2;
            _newGameStart.EmitSignal(Button.SignalName.Pressed);
        }
        catch(Exception e){Fail(e);}
    }

    private async void RunReliefPlayerSmoke()
    {
        try
        {
            async System.Threading.Tasks.Task Capture(string name)
            {
                for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                var dir=System.Environment.GetEnvironmentVariable("GA_SUEF_RELIEF_PLAYER_CAPTURE_DIR");
                if(string.IsNullOrEmpty(dir))return;
                System.IO.Directory.CreateDirectory(dir);
                var image=GetViewport().GetTexture().GetImage();
                if(image.IsEmpty()||image.SavePng(System.IO.Path.Combine(dir,name+".png"))!=Error.Ok)
                    throw new InvalidOperationException("Relief player capture failed.");
            }
            for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var before=_player.Snapshot();var opening=_player.CaptureContinuation();
            var center=_navigation.Center(NorthAxis);
            var known=_map.Tiles.Select(t=>t.State.Tile).ToHashSet();
            await Capture("01_flat");
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.V});
            var relief=ReliefPresentation();
            if(!ReliefActive||relief.Tiles.Count==0||relief.Tiles.Any(t=>!known.Contains(t.Tile.State.Tile)))
                throw new InvalidOperationException("Relief map exceeds disclosed player scope.");
            var probe=_playerRelief!.Probe();
            OnMapGuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=probe.Point});
            OnMapGuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=probe.Point});
            if(_selectedTile!=probe.Tile)throw new InvalidOperationException("Relief click lost canonical tile identity.");
            _playerRelief.VerifyTreeContract(ReliefPresentation());
            var count=_playerRelief.TreeCount;var tiles=_playerRelief.TreeTiles;
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.B});
            if(_playerRelief.Vegetation||_playerRelief.TreeCount!=count||!tiles.SetEquals(_playerRelief.TreeTiles))
                throw new InvalidOperationException("Vegetation toggle changed geometry.");
            await Capture("02a_relief_no_trees");
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.B});
            if(!_playerRelief.Vegetation||_playerRelief.Pick(probe.Point)!=probe.Tile)
                throw new InvalidOperationException("Vegetation changed terrain picking.");
            await Capture("02_relief");
            await VerifyReliefTextureNavigation(Capture);
            await VerifyReliefAppearance(Capture);
            await VerifyReliefPerspective(Capture);
            GD.Print($"GA_SUEF_RELIEF_VEGETATION_PASS disclosed=true deterministic=true remembered=true trees={count} forest_tiles={tiles.Count}");
            // Selecting a worker can intentionally recenter; the mode switch
            // itself must retain the resulting focus.
            center=_navigation.Center(NorthAxis);
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.M});
            if(!_atlas||ReliefActive)throw new InvalidOperationException("Strategic map must remain flat.");
            await Capture("03_strategic");
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.M});
            if(!ReliefActive||_navigation.Center(NorthAxis).DistanceSquaredTo(center)>1e-10f)
                throw new InvalidOperationException("Relief return changed geographical focus.");
            await Capture("04_relief_return");
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.V});
            var after=_player.Snapshot();
            var continuation=_player.CaptureContinuation();
            // Snapshot allocates fresh read-only mineral lists. Record
            // equality alone would compare those collection references,
            // even when all disclosed values are exactly unchanged.
            static bool SameTile(SuefPlayerTile a,SuefPlayerTile b)
                =>(a with {LocalMinerals=null})==(b with {LocalMinerals=null}) &&
                    (a.LocalMinerals is null?b.LocalMinerals is null:
                        b.LocalMinerals is not null&&a.LocalMinerals.SequenceEqual(b.LocalMinerals));
            if(ReliefActive)throw new InvalidOperationException("Flat mode was not restored.");
            if(continuation.OpeningHash!=opening.OpeningHash || after.Owner!=before.Owner ||
                after.Turn!=before.Turn || after.CashScaled!=before.CashScaled ||
                !after.Workers.SequenceEqual(before.Workers))
                throw new InvalidOperationException("Presentation changed the accepted opening or own workers.");
            if(after.Tiles.Count!=before.Tiles.Count ||
                !after.Tiles.Zip(before.Tiles,SameTile).All(equal=>equal))
                throw new InvalidOperationException("Presentation changed disclosed tile values.");
            if(continuation.PendingPurchases!=opening.PendingPurchases ||
                !after.PendingMoves.SequenceEqual(before.PendingMoves) ||
                !after.PendingProduction.SequenceEqual(before.PendingProduction) ||
                !after.PendingProductiveFunding.SequenceEqual(before.PendingProductiveFunding) ||
                !after.PendingProductiveWork.SequenceEqual(before.PendingProductiveWork) ||
                !after.PendingGroundFunding.SequenceEqual(before.PendingGroundFunding) ||
                !after.PendingGroundWork.SequenceEqual(before.PendingGroundWork) ||
                !after.PendingElectricalFunding.SequenceEqual(before.PendingElectricalFunding) ||
                !after.PendingElectricalWork.SequenceEqual(before.PendingElectricalWork))
                throw new InvalidOperationException("Presentation changed pending intentions.");
            await Capture("05_flat_return");
            // A real funded project, not fabricated visible capital. The
            // navigation-only authority assertion above remains unchanged.
            const ulong investment=10_000UL;
            // The founder can begin with no investable cash. Use the
            // ordinary territorial scenario and wait for actual earnings,
            // never grant funds or weaken the authoritative cash gate.
            var required=GlobalArenaMoneyScale.FromMoneyMicro(investment);
            while(_state.CashScaled<required && _state.Turn<16UL)
            {
                var next=_state.Turn+1UL;
                _advance.EmitSignal(Button.SignalName.Pressed);
                if(_state.Turn!=next)throw new InvalidOperationException("Infrastructure fixture could not advance: "+_status.Text);
            }
            if(_state.CashScaled<required)
                throw new InvalidOperationException("Infrastructure fixture has no earned construction cash.");
            var worker=_state.Workers.First(w=>_player.ProductiveFundingChoices(w.Worker).Count>0);
            var target=_player.ProductiveFundingChoices(worker.Worker).First();
            _selected=worker.Worker;FocusSelected();RequestMapRedraw();
            var buildTurn=_state.Turn+1UL;
            GD.Print($"GA_SUEF_RELIEF_INFRA_BUDGET turn={_state.Turn} cash_scaled={_state.CashScaled} investment_micro={investment}");
            _player.QueueProductiveFunding(worker.Worker,target,investment);
            _player.QueueProductiveWork(worker.Worker,target);
            Refresh();
            _UnhandledKeyInput(new InputEventKey{Pressed=true,Keycode=Key.V});
            ReliefPresentation();
            if(!_map.ProductiveAssets.Any(a=>a.Target==target&&a.Phase==SuefInfrastructurePhase.Draft)||
                _playerRelief!.HasProductiveFigure(target.Node,target.Activity))
                throw new InvalidOperationException("Unfunded draft rendered as commissioned asset.");
            await Capture("06_infrastructure_draft");
            _advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=buildTurn)throw new InvalidOperationException("Infrastructure construction turn failed: "+_status.Text);
            var active=_map.ProductiveAssets.Any(a=>a.Target==target&&a.Phase==SuefInfrastructurePhase.Active);
            if(!active)throw new InvalidOperationException("Expected small productive project to commission.");
            var commissioned=ReliefPresentation();
            _playerRelief.VerifyInfrastructureContract(_map,commissioned);
            if(!_playerRelief.HasProductiveFigure(target.Node,target.Activity))
                throw new InvalidOperationException("Commissioned asset missing from relief.");
            await Capture("07_infrastructure_active");
            GD.Print("GA_SUEF_RELIEF_INFRA_PASS actual_draft=true actual_active=true disclosed=true");
            var solar=_player.ElectricalChoices(worker.Worker).FirstOrDefault(c=>c.NewFunding&&c.Family==FoundationGeneratorFamily.Solar);
            while(solar is null&&_state.Turn<16UL)
            {
                var next=_state.Turn+1UL;_advance.EmitSignal(Button.SignalName.Pressed);
                if(_state.Turn!=next)throw new InvalidOperationException("Solar fixture turn failed: "+_status.Text);
                solar=_player.ElectricalChoices(worker.Worker).FirstOrDefault(c=>c.NewFunding&&c.Family==FoundationGeneratorFamily.Solar);
            }
            if(solar is null)throw new InvalidOperationException("No admissible solar project.");
            _player.QueueElectricalConstruction(worker.Worker,solar,1UL);Refresh();ReliefPresentation();
            if(!_map.Generators.Any(a=>a.Node==worker.Tile&&a.Phase==SuefInfrastructurePhase.Draft)||
                _playerRelief.HasGeneratorFigure(worker.Tile))throw new InvalidOperationException("Draft generator rendered as active.");
            await Capture("08_electrical_draft");
            var energyTurn=_state.Turn+1UL;_advance.EmitSignal(Button.SignalName.Pressed);
            if(_state.Turn!=energyTurn||!_map.Generators.Any(a=>a.Node==worker.Tile&&a.Phase==SuefInfrastructurePhase.Active))
                throw new InvalidOperationException("Solar commissioning failed: "+_status.Text);
            _playerRelief.VerifyInfrastructureContract(_map,ReliefPresentation());
            if(!_playerRelief.HasGeneratorFigure(worker.Tile))throw new InvalidOperationException("Commissioned generator missing.");
            await Capture("09_electrical_active");
            GD.Print("GA_SUEF_RELIEF_ENERGY_PASS draft=true active=true disclosed=true");
            GD.Print("GA_SUEF_RELIEF_PLAYER_PASS disclosed=true selection=true focus=true strategic_flat=true authority=true frames=16");
            GetTree().Quit();
        }
        catch(Exception e){Fail(e);}
    }
}
