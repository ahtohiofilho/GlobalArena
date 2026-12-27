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
        _status.Text=_reliefMode?"Tactical relief: F7 compares projection; P compares palettes; V reverts.":"Flat tactical view restored.";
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
        _status.Text=_playerRelief.Perspective?"Strategic perspective (F7 compares).":"Orthographic relief restored (F7 compares).";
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
        if(_playerRelief is null)_playerRelief=new PlayerRelief(_canvas,RecomposedCivilianPreview);
    }

    private LocalView ReliefPresentation()=>ReliefPresentationCore(true);

    private LocalView ReliefPresentationCore(bool compact)
    {
        using var perf=_perf.Measure(PerfPhase.Relief);
        EnsurePlayerRelief();
        Func<LocalView> projection=compact?ProjectRelief:Project;
        return _playerRelief!.Frame(DisplayMap,_canvas.Size,_navigation.Center(NorthAxis),ViewNorth(_navigation),
            _tacticalZoom,projection,_perf);
    }

    // A presentation adapter over the existing disclosed map, never the
    // prepared world. There is no alternate player or hidden geography.
    private sealed partial class PlayerRelief
    {
        private readonly SubViewport _viewport;
        private readonly Camera3D _camera;
        private readonly bool _strategicCamera;
        private readonly MeshInstance3D _mesh,_candidateRiverMesh;
        private readonly ShaderMaterial _riverWaterMaterial,_riverDiagnosticMaterial;
        private readonly MultiMeshInstance3D _trunks,_conifers,_broadleaf;
        private sealed record TreeSite(PhysicalTacticalTileId Tile,Vector3 Ground,float Scale,float Rotation,bool Broadleaf,Color Tint);
        private readonly List<TreeSite> _trees=new();
        private bool _vegetation=true;
        private bool _treeLodScope,_wideTrees;
        private int _representativeConifers,_representativeBroadleaf;
        private const float WideTreeZoom=.65f;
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
        private readonly List<(int Start,int Count,float Stage)> _simpleMouthRanges=new();
        internal int VerifyPhysicalRiverSurface(int link)
            =>_physicalRiverRanges.TryGetValue(link,out var range)?VerifyWaterRange(range):0;
        internal int VerifySimpleRiverMouths()
        {
            if(_simpleMouthRanges.Count==0)return 0;
            var mesh=_candidateRiverMesh.Mesh??throw new InvalidOperationException("Missing mouth surface.");
            using var arrays=mesh.SurfaceGetArrays(0);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int triangles=0;
            foreach(var range in _simpleMouthRanges)
            {
                int count=VerifyWaterRange((range.Start,range.Count));
                var contact=vertices.Skip(range.Start).Take(range.Count)
                    .Where(p=>Mathf.Abs(p.Y-range.Stage)<=1e-5f).ToArray();
                // A real finite contact, not merely a tip on the shoreline.
                // The band must also continue beneath the opaque receiver.
                bool buried=vertices.Skip(range.Start).Take(range.Count).Any(p=>p.Y<range.Stage-1e-5f);
                if(buried&&contact.Length>1&&contact.Any(p=>new Vector2(p.X-contact[0].X,p.Z-contact[0].Z).LengthSquared()>1e-12f))
                    triangles+=count;
            }
            return triangles;
        }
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
                if((c-a).Cross(b-a).Y<=0f)
                    throw new InvalidOperationException("Physical river surface lost its positive area or consistent winding.");
            }
            return range.Count/3;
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
        internal int SubmittedTreeInstances=>!_vegetation?0:_wideTrees?
            _representativeConifers+_representativeBroadleaf:2*_trees.Count;
        internal void TogglePerspective()
        {
            Perspective=!Perspective;
            _frame=null;
        }
        internal int TreeCount=>_trees.Count;
        internal IReadOnlySet<PhysicalTacticalTileId> TreeTiles=>_trees.Select(t=>t.Tile).ToHashSet();
        private SuefPlayerMap? _source;
        // Immutable, disclosed map rows only. Validate the complete scoped
        // payload once per source identity, not on every camera rebuild.
        private sealed class ReliefSourceIndex
        {
            internal SuefPlayerMap Source {get;}
            internal bool HasBanks {get;}
            internal Dictionary<StrategicVertexId,SuefMapVertex> Vertices {get;}
            internal Dictionary<StrategicEdgeId,SuefMapRiver>? RiversByEdge {get;}
            private readonly ILookup<StrategicCellId,(SuefLakeRiverReview.Reach Reach,int Ordinal)>? _reaches;
            internal ReliefSourceIndex(SuefPlayerMap source)
            {
                Source=source;
                HasBanks=source.Tiles.Any(t=>t.ReliefBanks.Count!=0);
                Vertices=source.PhysicalVertices.ToDictionary(v=>v.Id);
                var scopedLake=source.ScopedLakeReview;
                if(scopedLake is not null)
                {
                    var disclosed=source.Tiles.Select(t=>t.State.Tile.FineStrategicCellId).ToHashSet();
                    var banks=source.Tiles.SelectMany(t=>t.ReliefBanks.Select(b=>b.Edge.FineStrategicEdgeId))
                        .GroupBy(e=>e).ToDictionary(g=>g.Key,g=>g.Count());
                    if(source.FaultReview is not null||source.LakeMeshReview is not null||
                        (!source.GeographyReview&&source.Tiles.Any(t=>!t.State.KnownByScouts&&!t.State.UnitVisible&&!t.State.CommercialVisible))||
                        scopedLake.Faces.Keys.Any(k=>!disclosed.Contains(k.Cell))||
                        scopedLake.ModeledLakeTiles.Any(c=>!disclosed.Contains(c))||
                        scopedLake.Rivers.Any(r=>!disclosed.Contains(r.Bank)||banks.GetValueOrDefault(r.Edge)!=2||
                            (r.Continuation is { } m&&!disclosed.Contains(m.Receiver))))
                        throw new InvalidOperationException("Candidate lake payload exceeds disclosed scope.");
                }
                var reaches=source.LakeMeshReview?.RiverReview.Reaches??scopedLake?.Rivers;
                if(reaches is not null)
                    _reaches=reaches.Select((reach,i)=>(Reach:reach,Ordinal:i)).ToLookup(x=>x.Reach.Bank);
                else if(HasBanks||source.FaultReview is not null)
                    RiversByEdge=source.Rivers.ToDictionary(r=>r.Edge.FineStrategicEdgeId);
            }
            // Match the original full-scan predicate and exact order,
            // including distinct reaches sharing one edge.
            internal SuefLakeRiverReview.Reach[] LocalReaches(IReadOnlySet<StrategicCellId> cells,
                IReadOnlySet<StrategicEdgeId> edges)
                =>cells.SelectMany(cell=>_reaches![cell]).Where(x=>edges.Contains(x.Reach.Edge))
                    .OrderBy(x=>x.Ordinal).Select(x=>x.Reach).ToArray();
        }
        private ReliefSourceIndex? _reliefIndex;
        private long _reliefIndexBuilds;
        // Reuse only immutable canonical slope readings from the preceding
        // resident window. Two bounded-by-window dictionaries, not a planet
        // cache. Never reuse screen coordinates, heights or fog across views.
        private readonly record struct QuarterSamples(double A,double B,double C,double D)
        {
            internal double At(int i)=>i switch {0=>A,1=>B,2=>C,3=>D,_=>throw new ArgumentOutOfRangeException(nameof(i))};
        }
        private readonly record struct BankSamples(QuarterSamples Rock,QuarterSamples Loss);
        private Dictionary<(StrategicCellId,StrategicEdgeId),BankSamples> _previousBankSamples=new(),_nextBankSamples=new();
        private long _bankSampleHits;
        private int _lastAuxSites,_lastAuxHalves;
        internal string AuxGeometryTelemetry=>$"sites={_lastAuxSites} halves={_lastAuxHalves}";
        // First sector-cache layer: immutable canonical bank readings,
        // not camera-relative vertices or GPU meshes. A stable geographic
        // partition allows revisits beyond the immediately prior window.
        private const int SectorBankBudget=98304;
        // A bank fan is independent of the observer: the fraction along
        // the canonical chord, unscaled height, and globe-fixed anchor.
        // Keep ordinary five-point fans with their existing sector entry.
        private readonly record struct CanonicalFanVertex(double Fraction,double HeightRaw,Vector3 Anchor);
        private readonly record struct SectorBankEntry(BankSamples Samples,long Window,CanonicalFanVertex[]? Fan);
        private long _canonicalFanHits,_canonicalFanMisses;
        internal long CanonicalFanHits=>_canonicalFanHits;
        private sealed class BankSector
        {
            internal readonly Dictionary<(StrategicCellId,StrategicEdgeId),SectorBankEntry> Banks=new();
            internal long LastUse;
        }
        private readonly Dictionary<(int,int,int),BankSector> _bankSectors=new();
        private int _sectorBankCount;
        private long _sectorWindow,_sectorHits,_sectorReturnHits,_sectorMisses,_sectorEvictions;
        internal long SectorReturnHits=>_sectorReturnHits;
        internal bool SectorCacheWithinBudget=>_sectorBankCount<=SectorBankBudget;
        internal string SectorCacheTelemetry=>$"hits={_sectorHits} return_hits={_sectorReturnHits} misses={_sectorMisses} evicted_sectors={_sectorEvictions} entries={_sectorBankCount} sectors={_bankSectors.Count} budget={SectorBankBudget} fan_hits={_canonicalFanHits} fan_misses={_canonicalFanMisses}";
        private void ClearBankSectors()
        {
            _bankSectors.Clear();_sectorBankCount=0;
        }
        private static (int,int,int) BankSectorKey(Vector3 p)
        {
            static int Bin(float v)=>Math.Clamp((int)MathF.Floor((v+1f)*6f),0,11);
            return (Bin(p.X),Bin(p.Y),Bin(p.Z));
        }
        private BankSector SectorFor(Vector3 center)
        {
            var key=BankSectorKey(center);
            if(!_bankSectors.TryGetValue(key,out var sector))_bankSectors.Add(key,sector=new());
            sector.LastUse=_sectorWindow;
            return sector;
        }
        private void TrimBankSectors()
        {
            // Only trim after a complete window; never evict the sector
            // currently being traversed. Keep the most recent sectors.
            if(_sectorBankCount<=SectorBankBudget)return;
            foreach(var entry in _bankSectors.OrderBy(p=>p.Value.LastUse).ThenBy(p=>p.Key).ToArray())
            {
                _sectorBankCount-=entry.Value.Banks.Count;
                _bankSectors.Remove(entry.Key);_sectorEvictions++;
                if(_sectorBankCount<=SectorBankBudget)break;
            }
        }
        private readonly Dictionary<Vector3,Vector3> _normalScratch=new();
        private readonly Dictionary<StrategicVertexId,Vector3> _ownCornerScratch=new(),_outlineCornerScratch=new();
        private readonly SuefExposedShoreMaterial.VertexBlend<(ulong Vertex,ulong Edge,double Fraction)> _blendScratch=new();
        private readonly List<(int Face,(ulong Vertex,ulong Edge,double Fraction) A,
            (ulong Vertex,ulong Edge,double Fraction) B,(ulong Vertex,ulong Edge,double Fraction) C)> _shoreFaceScratch=new();
        private readonly SortedSet<double> _wallFractionsScratch=new();
        private static readonly double[] QuarterFractions={0,.25,.5,.75,1};
        private readonly (Vector3 P,Vector3 T)[] _clipInput=new (Vector3,Vector3)[3],_clipOutput=new (Vector3,Vector3)[6];
        private bool _verifyIndexedReaches;
        internal bool CheapLandMaterialEnabled{get;set;}=true;
        private int _cheapLandFaces;
        internal void VerifyCheapLandMaterial(Func<LocalView> build)
        {
            bool previous=CheapLandMaterialEnabled;
            try
            {
                CheapLandMaterialEnabled=false;ResetReplayWindow();
                long bytes=GC.GetAllocatedBytesForCurrentThread();
                var timer=System.Diagnostics.Stopwatch.StartNew();
                build();timer.Stop();
                double referenceMs=timer.Elapsed.TotalMilliseconds;
                long referenceBytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
                var reference=_faces.ToArray();
                var trees=_trees.ToArray();
                var links=SubmittedCandidateRiverLinks.ToArray();
                var mouths=SubmittedMouthEdges.ToArray();
                int ribbons=SubmittedRiverRibbonSegments;
                var pixels=new List<Vector2>();
                for(int x=0;x<5;x++)for(int y=0;y<5;y++)
                    pixels.Add(new Vector2(_size.X*(.025f+.95f*x/4f),_size.Y*(.025f+.95f*y/4f)));
                var picks=pixels.Select(Pick).ToArray();
                CheapLandMaterialEnabled=true;ResetReplayWindow();
                bytes=GC.GetAllocatedBytesForCurrentThread();timer.Restart();
                build();timer.Stop();
                double cheapMs=timer.Elapsed.TotalMilliseconds;
                long cheapBytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
                if(_faces.Count!=reference.Length||_cheapLandFaces==0||
                    !trees.SequenceEqual(_trees)||!links.SequenceEqual(SubmittedCandidateRiverLinks)||
                    !mouths.SequenceEqual(SubmittedMouthEdges)||ribbons!=SubmittedRiverRibbonSegments)
                    throw new InvalidOperationException("Cheap land material changed geometry counts or attached features.");
                int changed=0,land=0;
                static Color Opaque(Color c)=>new(c.R,c.G,c.B,1f);
                for(int i=0;i<reference.Length;i++)
                {
                    var a=reference[i];var b=_faces[i];
                    if(!a.LandRock)
                    {
                        if(a!=b)throw new InvalidOperationException("Cheap land material changed a protected face.");
                        continue;
                    }
                    land++;
                    if((a with {CA=Opaque(a.CA),CB=Opaque(a.CB),CC=Opaque(a.CC)})!=
                        (b with {CA=Opaque(b.CA),CB=Opaque(b.CB),CC=Opaque(b.CC)})||
                        !float.IsFinite(b.CA.A)||b.CA.A<0f||b.CA.A>1f||b.CA.A!=b.CB.A||b.CA.A!=b.CC.A)
                        throw new InvalidOperationException("Cheap land material changed geometry, base tint or coverage bounds.");
                    if(a!=b)changed++;
                }
                if(land!=_cheapLandFaces||changed==0||!picks.SequenceEqual(pixels.Select(Pick)))
                    throw new InvalidOperationException("Cheap land material did not preserve selection or exercise changed coverage.");
                VerifyFullReviewCoverage();
                GD.Print(FormattableString.Invariant($"GA_PERF04G_LAND faces={_faces.Count} land_faces={land} changed={changed} rays={pixels.Count} parity=true reference_ms={referenceMs:F2} cheap_ms={cheapMs:F2} reference_bytes={referenceBytes} cheap_bytes={cheapBytes}"));
            }
            finally
            {
                CheapLandMaterialEnabled=previous;
                if(!previous)ResetReplayWindow();
            }
        }
        internal bool OpaqueOceanEnabled{get;set;}=true;
        internal bool CoarseOceanEnabled{get;set;}=true;
        private int _coarseOceanOmittedFaces;
        // Rendering topology is cheaper; preserve the original logical
        // quarter intersections without storing twelve extra mesh vertices.
        private readonly record struct OceanPickBank(Vector2 U,Vector2 V);
        private readonly Dictionary<int,OceanPickBank> _coarseOceanPickBanks=new();
        private Vector2 _oceanPickOrigin;
        private float _oceanPickTilePixels;
        private readonly HashSet<PhysicalTacticalTileId> _opaqueOceanTiles=new();
        private int _opaqueOceanSkippedFaces;
        private long _opaqueOceanPickRepairs;
        internal string OpaqueOceanTelemetry=>$"tiles={_opaqueOceanTiles.Count} omitted_bed_faces={_opaqueOceanSkippedFaces} edge_pick_repairs={_opaqueOceanPickRepairs} omitted_surface_faces={_coarseOceanOmittedFaces}";
        internal void VerifyOpaqueOcean(Func<LocalView> build)
        {
            bool previous=OpaqueOceanEnabled,previousCoarse=CoarseOceanEnabled;
            try
            {
                OpaqueOceanEnabled=false;CoarseOceanEnabled=false;
                ResetReplayWindow();
                build();VerifyFullReviewCoverage();
                var reference=_faces.ToArray();
                var pixels=new List<Vector2>();
                for(int x=0;x<9;x++)for(int y=0;y<9;y++)
                    pixels.Add(new Vector2(_size.X*(.025f+.95f*x/8f),_size.Y*(.025f+.95f*y/8f)));
                var picks=pixels.Select(Pick).ToArray();
                OpaqueOceanEnabled=true;
                ResetReplayWindow();
                build();
                // Establish exact retained surface geometry independently
                // before testing numerical ray intersections.
                if(_opaqueOceanTiles.Count==0||_opaqueOceanSkippedFaces<=0||
                    reference.Length-_faces.Count!=_opaqueOceanSkippedFaces||
                    !reference.Where(f=>!_opaqueOceanTiles.Contains(f.Tile)||f.Water||f.Wall).SequenceEqual(_faces))
                    throw new InvalidOperationException("Opaque ocean changed retained geometry.");
                VerifyFullReviewCoverage();
                if(!picks.SequenceEqual(pixels.Select(Pick)))
                    throw new InvalidOperationException("Opaque ocean changed sampled visible ray identity.");
                GD.Print($"GA_PERF04C_OCEAN reference_faces={reference.Length} faces={_faces.Count} rays={pixels.Count} parity=true {OpaqueOceanTelemetry}");
                var fine=_faces.ToArray();
                var eligible=_opaqueOceanTiles.ToHashSet();
                CoarseOceanEnabled=true;ResetReplayWindow();build();
                if(!eligible.SetEquals(_opaqueOceanTiles)||_coarseOceanOmittedFaces<=0||
                    fine.Length-_faces.Count!=_coarseOceanOmittedFaces||
                    !fine.Where(f=>!eligible.Contains(f.Tile)).SequenceEqual(_faces.Where(f=>!eligible.Contains(f.Tile))))
                    throw new InvalidOperationException("Ocean surface coarsening changed protected geometry or face accounting.");
                // The horizontal domain must remain the same per tile,
                // not merely have the same total area over the window.
                Dictionary<PhysicalTacticalTileId,double> Areas(IEnumerable<Face> faces)
                {
                    var result=new Dictionary<PhysicalTacticalTileId,double>();
                    foreach(var f in faces)
                    {
                        if(!eligible.Contains(f.Tile))continue;
                        if(!f.Water||f.A.Y!=f.B.Y||f.A.Y!=f.C.Y)
                            throw new InvalidOperationException("Coarse ocean is not a horizontal water surface.");
                        double area=Math.Abs(((double)f.B.X-f.A.X)*((double)f.C.Z-f.A.Z)-
                            ((double)f.B.Z-f.A.Z)*((double)f.C.X-f.A.X))*.5d;
                        result[f.Tile]=result.GetValueOrDefault(f.Tile)+area;
                    }
                    return result;
                }
                var fineAreas=Areas(fine);var coarseAreas=Areas(_faces);
                if(fineAreas.Count!=coarseAreas.Count||fineAreas.Any(p=>
                    !coarseAreas.TryGetValue(p.Key,out var area)||Math.Abs(area-p.Value)>.0001d*Math.Max(1d,p.Value)))
                    throw new InvalidOperationException("Coarse ocean changed a tile's horizontal area.");
                VerifyFullReviewCoverage();
                for(int i=0;i<pixels.Count;i++)
                {
                    var actual=Pick(pixels[i]);
                    if(picks[i]!=actual)
                        throw new InvalidOperationException($"Coarse ocean changed sampled visible ray identity at {pixels[i]}: {picks[i]} -> {actual}.");
                }
                GD.Print($"GA_PERF04D_SURFACE reference_faces={fine.Length} faces={_faces.Count} omitted={_coarseOceanOmittedFaces} rays={pixels.Count} parity=true");
            }
            finally
            {
                OpaqueOceanEnabled=previous;CoarseOceanEnabled=previousCoarse;
                if(!previous||!previousCoarse)ResetReplayWindow();
            }
        }
        private long _scopedIndexBytes;
        internal void VerifyScopedBankIndex()
        {
            var index=_scopedRelief??throw new InvalidOperationException("Missing scoped bank index.");
            var source=_source??throw new InvalidOperationException("Missing disclosed source.");
            // Compare with the former grouping algorithm outside timing.
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            var tiles=source.Tiles.ToDictionary(t=>t.State.Tile.FineStrategicCellId);
            var banks=tiles.SelectMany(t=>t.Value.ReliefBanks.Select(b=>(Cell:t.Key,Bank:b)))
                .ToDictionary(x=>(x.Cell,x.Bank.Edge.FineStrategicEdgeId),x=>x.Bank);
            var groups=banks.GroupBy(p=>p.Key.Item2).ToArray();
            var edges=groups.ToDictionary(g=>g.Key,g=>g.Select(x=>x.Value).ToArray());
            var positions=source.PhysicalVertices.ToDictionary(v=>v.Id,v=>v.Position);
            var corners=banks.Values.SelectMany(b=>new[]{(b.From,H:b.RelativeHeight.At(0)),(b.To,H:b.RelativeHeight.At(4))})
                .ToLookup(p=>p.Item1,p=>p.H);
            var incident=banks.Keys.GroupBy(k=>k.Item2).ToDictionary(g=>g.Key,g=>g.Select(k=>k.Item1).OrderBy(c=>c.Value).ToArray());
            var walls=new Dictionary<StrategicEdgeId,SuefFaultWallGeometry.Wall>();
            foreach(var group in groups)
            {
                var pair=group.OrderBy(p=>p.Key.Item1.Value).ToArray();
                if(pair.Length!=2||pair[0].Value.RelativeHeight==pair[1].Value.RelativeHeight)continue;
                var a=pair[0].Value;var b=pair[1].Value;
                walls.Add(group.Key,SuefFaultWallGeometry.BuildStrip(group.Key,pair[0].Key.Item1,pair[1].Key.Item1,
                    positions[a.From],positions[a.To],a.RelativeHeight,b.RelativeHeight,corners[a.From],corners[a.To]));
            }
            long referenceBytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            if(index.Tiles.Count!=source.Tiles.Count||!edges.Keys.SequenceEqual(index.Edges.Keys)||
                !walls.Keys.SequenceEqual(index.Walls.Keys))
                throw new InvalidOperationException("Scoped bank index changed edge or wall order.");
            foreach(var pair in banks)
                if(index.Bank(pair.Key.Item1,pair.Key.Item2)!=pair.Value)
                    throw new InvalidOperationException("Scoped bank index changed an input bank.");
            foreach(var edge in edges)
                if(!edge.Value.SequenceEqual(index.Edges[edge.Key])||
                    !incident[edge.Key].SequenceEqual(index.Incident(edge.Key)))
                    throw new InvalidOperationException("Scoped bank index changed edge or incident order.");
            foreach(var wall in walls)
                if(!wall.Value.Triangles.SequenceEqual(index.Walls[wall.Key].Triangles))
                    throw new InvalidOperationException("Scoped bank index changed wall triangles.");
            GD.Print($"GA_PERF04F_SCOPE banks={banks.Count} edges={edges.Count} walls={walls.Count} reference_bytes={referenceBytes} compact_bytes={_scopedIndexBytes} parity=true");
        }

        internal void VerifyIndexedRebuild(Func<LocalView> build,Func<LocalView>? referenceBuild=null)
        {
            _verifyIndexedReaches=true;
            try
            {
                _previousBankSamples.Clear();_nextBankSamples.Clear();ClearBankSectors();
                long coldStart=GC.GetAllocatedBytesForCurrentThread();
                _frame=null;(referenceBuild??build)();
                long coldBytes=GC.GetAllocatedBytesForCurrentThread()-coldStart;
                var first=CoastalGeometryWitness(true);
                var links=SubmittedCandidateRiverLinks.ToArray();
                var mouths=SubmittedMouthLinks.ToArray();
                int ribbons=SubmittedRiverRibbonSegments,trees=TreeCount;
                Vector3[] RiverPositions()
                {
                    if(_candidateRiverMesh.Mesh is not ArrayMesh mesh)return Array.Empty<Vector3>();
                    using var arrays=mesh.SurfaceGetArrays(0);
                    return arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                }
                var referenceRivers=referenceBuild is null?null:RiverPositions();
                var referenceTrees=referenceBuild is null?null:_trees.ToArray();
                long indexes=_reliefIndexBuilds,hits=_bankSampleHits;
                int faceCapacity=_faces.Capacity,faceCount=_faces.Count;
                long warmStart=GC.GetAllocatedBytesForCurrentThread();
                _frame=null;build();
                long warmBytes=GC.GetAllocatedBytesForCurrentThread()-warmStart;
                if(_bankSampleHits<=hits)throw new InvalidOperationException("No canonical bank sample reuse on same window.");
                GD.Print($"GA_SUEF_PERF02_PASS bank_hits={_bankSampleHits-hits} cold_alloc_bytes={coldBytes} warm_alloc_bytes={warmBytes}");
                if(indexes!=_reliefIndexBuilds||first!=CoastalGeometryWitness(true)||
                    !links.SequenceEqual(SubmittedCandidateRiverLinks)||!mouths.SequenceEqual(SubmittedMouthLinks)||
                    ribbons!=SubmittedRiverRibbonSegments||trees!=TreeCount)
                    throw new InvalidOperationException("Same immutable relief source changed index or geometry on rebuild.");
                if(referenceBuild is not null)
                {
                    if(!referenceRivers!.SequenceEqual(RiverPositions())||!referenceTrees!.SequenceEqual(_trees))
                        throw new InvalidOperationException("Compact projection changed river vertices or tree sites.");
                    GD.Print($"GA_PERF04A_MESH faces={faceCount} river_vertices={referenceRivers!.Length} trees={trees} parity=true");
                }
                if(!typeof(Face).IsValueType||_faces.Count!=faceCount||_faces.Capacity!=faceCapacity)
                    throw new InvalidOperationException("Inline face storage did not retain its buffer on identical rebuild.");
                GD.Print($"GA_PERF03D_BUFFER faces={faceCount} capacity={faceCapacity} warm_alloc_bytes={warmBytes} inline=true reused=true parity=true");
                GD.Print("GA_SUEF_PERF01_PASS indexed=true order=true repeat_geometry=true trees=true");
            }
            finally{_verifyIndexedReaches=false;}
        }
        private bool _continuousAmplitudeInitialized;
        private Vector2 _size;
        private Vector3 _center,_north;
        private float _zoom;
        private LocalView? _frame;
        // Immutable world-space presentation anchors for the resident mesh.
        // Separate the geographic mesh origin from the current view.
        private sealed record ResidentTile(SuefMapTile Tile,Vector3 Center,Vector3[] Polygon);
        private IReadOnlyList<ResidentTile>? _residentTiles;
        private Dictionary<StrategicVertexId,Vector3>? _residentVertices;
        private Vector3 _meshCenter,_meshNorth,_baseCameraPosition;
        private Vector2 _residentSpan;
        private float _meshScale,_meshZoom;
        internal long MeshBuilds{get;private set;}
        internal long WindowReuses{get;private set;}
        internal bool WindowReuseEnabled{get;set;}=true;

        // Trace the *visible* viewport, not the larger resident mesh.
        // The actual Godot rays include the current pan, projection, FOV,
        // tilt and zoom. Invert the same spherical tangent projection used
        // to build the resident geometry; no terrain or visibility scan.
        internal Vector3[] PlanetGroundFootprint()
        {
            if(_frame is null||_source is null)return Array.Empty<Vector3>();
            float tilePixels=Math.Max(2f,_frame.Scale*1.1f/_source.Physical.M);
            float inverse=tilePixels/_frame.Scale;
            var points=new List<Vector3>(FootprintSamplesPerSide*4);
            foreach(var sample in FootprintViewportSamples(_size))
            {
                var pixel=ToViewport(sample);
                var origin=_camera.ProjectRayOrigin(pixel);
                var direction=_camera.ProjectRayNormal(pixel);
                if(direction.Y>=-1e-6f)return Array.Empty<Vector3>();
                var p=origin-direction*(origin.Y/direction.Y);
                if(!p.IsFinite())return Array.Empty<Vector3>();
                points.Add(FootprintSpherePoint(_meshCenter,_meshNorth,new Vector2(p.X,p.Z)*inverse));
            }
            return points.ToArray();
        }

        private LocalView ProjectResident(Vector2 origin,float scale)
        {
            Vector2 Screen(Vector3 p)=>ToCanvas(_camera.UnprojectPosition(p));
            // Fresh immutable screen rows as before, but no per-tile
            // LINQ iterator, captured delegate or growing dictionary.
            var resident=_residentTiles!;
            var rows=new ViewTile[resident.Count];
            for(int i=0;i<rows.Length;i++)
            {
                var t=resident[i];
                var polygon=new Vector2[t.Polygon.Length];
                for(int j=0;j<polygon.Length;j++)polygon[j]=Screen(t.Polygon[j]);
                rows[i]=new ViewTile(t.Tile,Screen(t.Center),polygon);
            }
            var vertices=new Dictionary<StrategicVertexId,Vector2>(_residentVertices!.Count);
            foreach(var p in _residentVertices)vertices.Add(p.Key,Screen(p.Value));
            return new LocalView(rows,vertices,Array.Empty<Vector2[]>(),origin,scale);
        }

        internal void ResetReplayWindow()
        {
            _frame=null;ClearFlatGpuSectors();
        }

        internal void VerifyResidentScreenProjection()
        {
            if(_frame is null||_residentTiles is null||_residentVertices is null)
                throw new InvalidOperationException("Missing screen projection witness.");
            Vector2 Screen(Vector3 p)=>ToCanvas(_camera.UnprojectPosition(p));
            var expected=_residentTiles.Select(t=>new ViewTile(t.Tile,Screen(t.Center),
                t.Polygon.Select(Screen).ToArray())).ToArray();
            var vertices=_residentVertices.ToDictionary(p=>p.Key,p=>Screen(p.Value));
            if(expected.Length!=_frame.Tiles.Count||vertices.Count!=_frame.Vertices.Count)
                throw new InvalidOperationException("Resident projection count differs.");
            for(int i=0;i<expected.Length;i++)
            {
                var a=expected[i];var b=_frame.Tiles[i];
                if(a.Tile!=b.Tile||a.Center!=b.Center||!a.Polygon.SequenceEqual(b.Polygon))
                    throw new InvalidOperationException("Resident screen row differs from reference.");
            }
            foreach(var p in vertices)
                if(!_frame.Vertices.TryGetValue(p.Key,out var actual)||actual!=p.Value)
                    throw new InvalidOperationException("Resident screen vertex differs from reference.");
            GD.Print($"GA_PERF03E4_SCREEN tiles={expected.Length} vertices={vertices.Count} parity=true");
        }

        private bool TryMoveWithinWindow(SuefPlayerMap source,Vector2 size,Vector3 center,Vector3 north,float zoom,
            PerfProbe perf)
        {
            // World-space river ribbons are resident; legacy diagnostic
            // screen strokes still require rebuilding. First qualify zoom
            // reuse only in the calibrated full-geography review.
            if(!WindowReuseEnabled||!_strategicCamera||source.ScopedLakeReview is null||!ReferenceEquals(source,_source)||
                size!=_size||_frame is null||_residentTiles is null||_residentVertices is null||
                SubmittedCandidateRiverSegments!=0||FaultRiverLines.Length!=0)return false;
            bool adaptive=source.GeographyReview&&source.CalibratedRelief;
            if(!adaptive&&zoom!=_zoom)return false;
            float scale=zoom==_zoom?_frame.Scale:_meshScale*zoom/_meshZoom;
            float tilePixels=Math.Max(2f,scale*1.1f/source.Physical.M);
            float meshTilePixels=Math.Max(2f,_meshScale*1.1f/source.Physical.M);
            // Above the two-pixel floor the physical mesh units are
            // independent of zoom: scale/tilePixels == M/1.1.
            if(zoom!=_zoom&&(tilePixels<=2f||meshTilePixels<=2f))return false;
            float units=_meshScale/meshTilePixels;
            var right=_meshNorth.Cross(_meshCenter).Normalized();
            var target=new Vector3(center.Dot(right)*units,0f,-center.Dot(_meshNorth)*units);
            // Bounded review-only hysteresis: double the previous drift
            // allowance, without expanding the mesh or relaxing the actual
            // signed-height frustum guard. At G96 this is ~2.63 degrees.
            float drift=adaptive?4f:2f;
            if(center.Dot(_meshCenter)<=0f||target.LengthSquared()>drift*drift)return false;
            var back=new Vector3(-north.Dot(right),0f,north.Dot(_meshNorth));
            if(back.LengthSquared()<.99f)return false;
            back=back.Normalized();
            // In-plane azimuth changes require no new geometry if the
            // original resident rectangle contains the rotated frustum.
            // Retain the prior 5-degree limit outside calibrated review.
            if(!adaptive&&back.Z<.9961947f)return false;
            var previous=_camera.Transform;
            float previousFov=_camera.Fov,previousSize=_camera.Size,previousFar=_camera.Far;
            float heightUnits=adaptive?ReliefHeightPixels(source,scale,true)/tilePixels:0f;
            var basePosition=_baseCameraPosition;
            if(zoom!=_zoom)
            {
                float verticalSpan=size.Y/tilePixels;
                var lens=ClearedStrategicCamera(verticalSpan,heightUnits,Perspective);
                float tilt=Mathf.DegToRad(StrategicTiltDegrees);
                basePosition=new Vector3(0,Mathf.Sin(tilt)*lens.Distance,Mathf.Cos(tilt)*lens.Distance);
                _camera.Fov=lens.Fov;_camera.Size=verticalSpan;
                _camera.Far=Mathf.Max(500f,lens.Distance+4f*(heightUnits+verticalSpan));
            }
            _camera.Position=target+back*basePosition.Z+Vector3.Up*basePosition.Y;
            _camera.LookAt(target,Vector3.Up);
            bool Reject()
            {
                _camera.Transform=previous;_camera.Fov=previousFov;
                _camera.Size=previousSize;_camera.Far=previousFar;
                return false;
            }
            // Test the new frustum against the ORIGINAL resident window,
            // not a rectangle recomputed as if a new mesh were already
            // available. Bound the entire signed height slab at all four
            // corners; preserve two units of margin for boundary cells.
            var span=(adaptive?_residentSpan:ReliefWindowSpan(_size,tilePixels,true)/tilePixels)-new Vector2(2f,2f);
            foreach(float x in new[]{0f,_size.X})
                foreach(float y in new[]{0f,_size.Y})
                {
                    var pixel=ToViewport(new Vector2(x,y));
                    var o=_camera.ProjectRayOrigin(pixel);var d=_camera.ProjectRayNormal(pixel);
                    if(d.Y>=-1e-6f)return Reject();
                    var low=o+d*((-heightUnits-o.Y)/d.Y);
                    var high=o+d*((heightUnits-o.Y)/d.Y);
                    if(Mathf.Abs(low.X)>span.X||Mathf.Abs(low.Z)>span.Y||
                        Mathf.Abs(high.X)>span.X||Mathf.Abs(high.Z)>span.Y)return Reject();
                }
            using var measured=perf.Measure(PerfPhase.ReliefReuse);
            _frame=ProjectResident(_frame.Origin,scale);
            _baseCameraPosition=basePosition;
            _center=center;_north=north;_zoom=zoom;WindowReuses++;
            ApplyTreePresentation(zoom);
            _viewport.RenderTargetUpdateMode=source.GeographyReview?SubViewport.UpdateMode.Once:SubViewport.UpdateMode.Always;
            _suspended=false;
            return true;
        }
        // Inline face data in the existing reusable list. Recoloring a
        // face now replaces a value instead of allocating another object.
        private readonly record struct Face(PhysicalTacticalTileId Tile,Vector3 A,Vector3 B,Vector3 C,Vector3 Normal,bool Water,Color CA,Color CB,Color CC,Vector3 TA,Vector3 TB,Vector3 TC,bool Wall=false,bool ShoreBed=false,bool LandRock=false);
        private readonly List<Face> _faces=new();
        private readonly record struct PickBlock(int First,int Count,Vector3 Min,Vector3 Max);
        private readonly List<PickBlock> _pickBlocks=new();
        internal Texture2D Texture=>_viewport.GetTexture();
        internal PlayerRelief(Control owner,bool strategicCamera=false)
        {
            _strategicCamera=strategicCamera;
            Perspective=strategicCamera;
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
            _flatGpuMaterial=new ShaderMaterial{Shader=material.Shader};
            _flatGpuMaterial.SetShaderParameter("grain_atlas",atlas);
            _flatGpuMaterial.SetShaderParameter("canonical_sector",true);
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
            _source=null;_frame=null;_residentTiles=null;_residentVertices=null;_reliefIndex=null;_scopedRelief=null;_scopedReliefSource=null;_previousBankSamples.Clear();_nextBankSamples.Clear();ClearBankSectors();ClearFlatGpuSectors();_normalScratch.Clear();_faces.Clear();_pickBlocks.Clear();ReplaceOwnedMesh(_mesh,null);ReplaceOwnedMesh(_candidateRiverMesh,null);_trees.Clear();
             ReplaceOwnedMesh(_infrastructureMesh,null);_activeSites.Clear();_activeEdges.Clear();ClearAdvanced();ClearMilitary();
            foreach(var batch in new[]{_trunks,_conifers,_broadleaf})batch.Multimesh.InstanceCount=0;
        }

        internal void ToggleVegetation()
        {
            _vegetation=!_vegetation;
            ApplyTreePresentation(_zoom,true);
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

        private void ApplyTreePresentation(float zoom,bool force=false)
        {
            bool wide=_treeLodScope&&zoom<=WideTreeZoom;
            if(!force&&wide==_wideTrees)return;
            _wideTrees=wide;
            _trunks.Visible=_vegetation&&!wide;
            _conifers.Visible=_broadleaf.Visible=_vegetation;
            _conifers.Multimesh.VisibleInstanceCount=wide?_representativeConifers:-1;
            _broadleaf.Multimesh.VisibleInstanceCount=wide?_representativeBroadleaf:-1;
        }

        internal void VerifyTreePresentation(float zoom)
        {
            bool wide=_treeLodScope&&zoom<=WideTreeZoom;
            int represented=_trees.Select(t=>t.Tile).Distinct().Count();
            if(!_treeLodScope||!_vegetation||_wideTrees!=wide||
                _representativeConifers+_representativeBroadleaf!=represented||
                _trunks.Visible==wide||!_conifers.Visible||!_broadleaf.Visible||
                _trunks.Multimesh.InstanceCount!=_trees.Count||
                _conifers.Multimesh.InstanceCount+_broadleaf.Multimesh.InstanceCount!=_trees.Count||
                _conifers.Multimesh.VisibleInstanceCount!=(wide?_representativeConifers:-1)||
                _broadleaf.Multimesh.VisibleInstanceCount!=(wide?_representativeBroadleaf:-1)||
                SubmittedTreeInstances!=(wide?represented:2*_trees.Count))
                throw new InvalidOperationException("Tree presentation did not preserve full detail or representative prefix.");
            GD.Print(FormattableString.Invariant($"GA_PERF04E_TREES zoom={zoom:F2} full_instances={2*_trees.Count} submitted={SubmittedTreeInstances} represented={represented} wide={wide.ToString().ToLowerInvariant()} parity=true"));
        }

        private void UpdateTrees(float zoom,bool scope)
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
            _treeLodScope=scope;
            Fill(_trunks,_trees,0.065f,false);
            if(scope)
            {
                // One actual, deterministic existing crown per occupied
                // tile at wide zoom. Prefix order is computed on rebuild,
                // not on camera movement. Full tree sites remain resident.
                var seen=new HashSet<PhysicalTacticalTileId>();
                var conifers=new List<TreeSite>();var broadleaf=new List<TreeSite>();
                var extraConifers=new List<TreeSite>();var extraBroadleaf=new List<TreeSite>();
                foreach(var tree in _trees)
                {
                    bool first=seen.Add(tree.Tile);
                    (tree.Broadleaf?(first?broadleaf:extraBroadleaf):
                        (first?conifers:extraConifers)).Add(tree);
                }
                _representativeConifers=conifers.Count;_representativeBroadleaf=broadleaf.Count;
                conifers.AddRange(extraConifers);broadleaf.AddRange(extraBroadleaf);
                Fill(_conifers,conifers,0.25f,true);
                Fill(_broadleaf,broadleaf,0.22f,true);
            }
            else
            {
                _representativeConifers=_representativeBroadleaf=0;
                Fill(_conifers,_trees.Where(t=>!t.Broadleaf).ToArray(),0.25f,true);
                Fill(_broadleaf,_trees.Where(t=>t.Broadleaf).ToArray(),0.22f,true);
            }
            ApplyTreePresentation(zoom,true);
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
            var right=_camera.GlobalTransform.Basis.X;
            var back=_camera.GlobalTransform.Basis.Z;back.Y=0f;back=back.Normalized();
            return offset=>Screen(ground+(right*offset.X+back*offset.Y)*units);
        }

        // A height envelope bounds the mesh footprint, but cannot help if
        // the camera itself starts below tall terrain. Dolly back along the
        // same axis when clearance requires it and narrow the lens to retain
        // the requested ground-focus scale. The nominal 12-degree lens is
        // unchanged otherwise. Narrower rays fit the existing shared window.
        private static (float Distance,float Fov) ClearedStrategicCamera(float verticalSpan,float heightUnits,bool perspective)
        {
            float tilt=Mathf.DegToRad(StrategicTiltDegrees);
            float halfFov=Mathf.DegToRad(StrategicVerticalFovDegrees*.5f);
            float nominal=perspective?verticalSpan/(2f*Mathf.Tan(halfFov)):100f;
            if(heightUnits<=0f)return(nominal,StrategicVerticalFovDegrees);
            // Orthographic ray origins also span the vertical image plane.
            float offset=perspective?0f:verticalSpan*.5f*Mathf.Cos(tilt);
            float distance=Mathf.Max(nominal,(heightUnits+offset+2f)/Mathf.Sin(tilt));
            float fov=perspective&&distance>nominal?
                Mathf.RadToDeg(2f*Mathf.Atan(verticalSpan/(2f*distance))):StrategicVerticalFovDegrees;
            return(distance,fov);
        }

        internal void VerifyStrategicCamera()
        {
            if(!_strategicCamera||_frame is null)throw new InvalidOperationException("Missing strategic camera frame.");
            float tilePixels=Mathf.Max(2f,_frame.Scale*1.1f/_source!.Physical.M);
            float heightUnits=ReliefHeightPixels(_source,_frame.Scale,true)/tilePixels;
            var expected=ClearedStrategicCamera(_size.Y/tilePixels,heightUnits,Perspective);
            float tilt=Mathf.RadToDeg(Mathf.Atan2(_baseCameraPosition.Y,_baseCameraPosition.Z));
            if(Mathf.Abs(tilt-StrategicTiltDegrees)>.001f||Mathf.Abs(_camera.Fov-expected.Fov)>.001f||
                Mathf.Abs(_baseCameraPosition.Length()-expected.Distance)>.001f||
                _camera.Projection!=(Perspective?Camera3D.ProjectionType.Perspective:Camera3D.ProjectionType.Orthogonal))
                throw new InvalidOperationException("Strategic camera profile differs from the approved experiment.");
            var span=ReliefWindowSpan(_size,tilePixels,true);
            foreach(float x in new[]{0f,_size.X})
                foreach(float y in new[]{0f,_size.Y})
                {
                    var pixel=ToViewport(new Vector2(x,y));
                    var o=_camera.ProjectRayOrigin(pixel);var d=_camera.ProjectRayNormal(pixel);
                    if(d.Y>=0f)throw new InvalidOperationException("Strategic camera exposes the horizon.");
                    var p=o-d*(o.Y/d.Y);
                    if(Mathf.Abs(p.X*tilePixels)>span.X-2f*tilePixels||
                        Mathf.Abs(p.Z*tilePixels)>span.Y-2f*tilePixels)
                        throw new InvalidOperationException("Strategic ground footprint exceeds prepared window margin.");
                }
        }

        internal LocalView Frame(SuefPlayerMap source,Vector2 size,Vector3 center,Vector3 north,float zoom,Func<LocalView> project,PerfProbe perf)
        {
            if(ReferenceEquals(source,_source)&&size==_size&&center==_center&&north==_north&&zoom==_zoom&&_frame is not null)
            {
                if(_suspended)_viewport.RenderTargetUpdateMode=source.GeographyReview?SubViewport.UpdateMode.Once:SubViewport.UpdateMode.Always;
                _suspended=false;
                return _frame;
            }
            if(TryMoveWithinWindow(source,size,center,north,zoom,perf))return _frame!;
            using var rebuild=perf.Measure(PerfPhase.ReliefBuild);
            MeshBuilds++;
            var preparePerf=perf.Measure(PerfPhase.ReliefPrepare);
            if(_reliefIndex is null||!ReferenceEquals(source,_reliefIndex.Source))
            {
                using var indexPerf=perf.Measure(PerfPhase.ReliefSourceIndex);
                _reliefIndex=new(source);
                _previousBankSamples.Clear();_nextBankSamples.Clear();ClearBankSectors();ClearFlatGpuSectors();
                _reliefIndexBuilds++;
            }
            var sourceIndex=_reliefIndex;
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
            float fieldOfView=_strategicCamera?StrategicVerticalFovDegrees:18f;
            float tilt=Mathf.DegToRad(_strategicCamera?StrategicTiltDegrees:45f);
            float distance=Perspective?verticalSpan/(2f*Mathf.Tan(Mathf.DegToRad(fieldOfView*0.5f))):100f;
            float heightPixels=ReliefHeightPixels(source,flat.Scale,_strategicCamera);
            float heightUnits=heightPixels/tilePixels;
            if(_strategicCamera)
                (distance,fieldOfView)=ClearedStrategicCamera(verticalSpan,heightUnits,Perspective);
            _camera.Far=_strategicCamera?Mathf.Max(500f,distance+4f*(heightUnits+verticalSpan)):500f;
            _camera.Projection=Perspective?Camera3D.ProjectionType.Perspective:Camera3D.ProjectionType.Orthogonal;
            _camera.KeepAspect=Camera3D.KeepAspectEnum.Height;
            _camera.Size=verticalSpan;
            _camera.Fov=fieldOfView;
            _camera.Position=_strategicCamera?new Vector3(0,Mathf.Sin(tilt)*distance,Mathf.Cos(tilt)*distance):
                new Vector3(0,0.70710678f*distance,0.70710678f*distance);
            _camera.LookAt(Vector3.Zero,Vector3.Up);
            _meshCenter=center;_meshNorth=north;_baseCameraPosition=_camera.Position;
            bool geometric=source.FaultReview is not null||sourceIndex.HasBanks;
            float heightScale=geometric?flat.Scale/tilePixels/(float)SuefGeometricTerrain.PlanetRadius:1f;
            float DrawHeight(float height)=>height*ReliefAmplitude*heightScale;
            Vector3 Position(Vector2 p,float height)=>new((p.X-flat.Origin.X)/tilePixels,DrawHeight(height),(p.Y-flat.Origin.Y)/tilePixels);
            Vector2 Screen(Vector3 p)=>ToCanvas(_camera.UnprojectPosition(p));

            // A local window with buffer for tilt and raised peaks. Shared
            // heights/colors depend ONLY on the disclosed front-side rows,
            // not an undisclosed neighbor or a second geography lookup.
            var span=ReliefWindowSpan(_size,tilePixels,_strategicCamera,heightPixels);
            _residentSpan=span/tilePixels;_meshScale=flat.Scale;_meshZoom=zoom;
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
            var canonicalVertices=geometric?needed.ToDictionary(id=>id,id=>sourceIndex.Vertices[id].Position):
                new Dictionary<StrategicVertexId,SphericalPoint3>();
            var textureVertices=needed.ToDictionary(id=>id,id=>V(sourceIndex.Vertices[id].Position)*textureScale);
            // Exact original height conversion on local disclosed vertices.
            var physicalHeights=continuous?needed.Where(id=>sourceIndex.Vertices[id].RelativeElevationRaw.HasValue)
                .ToDictionary(id=>id,id=>{
                    long raw=sourceIndex.Vertices[id].RelativeElevationRaw!.Value;
                    return (source.UsesConnectedOcean?raw:Math.Max(0L,raw))/1_000_000f;
                }):null;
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
                // Only legacy non-bank fans consume averaged corner colors.
                // The canonical bank path uses tile and sector material weights.
                // Preserve its positions, but do not allocate unused tint groups.
                if(geometric)continue;
                // Preserve shoreline, ice boundary and remembered/visible distinction.
                // Open and frozen water never share a tint average.
                foreach(var group in rows.GroupBy(t=>(Water(t.State.Terrain),Visible(t.State),t.State.Terrain==SuefTerrainKind.FrozenWater)))
                {
                    var tint=group.Select(ReliefTileColor).ToArray();
                    colors[(id,group.Key.Item1,group.Key.Item2,group.Key.Item3)]=new Color(tint.Average(c=>c.R),tint.Average(c=>c.G),tint.Average(c=>c.B));
                }
            }

            _faces.Clear();_pickBlocks.Clear();_trees.Clear();_candidateLakeTriangles.Clear();FaultWallFaces=0;FaultRiverLines=Array.Empty<Vector2>();
            SubmittedMouthLinks=Array.Empty<int>();SubmittedMouthEdges=Array.Empty<StrategicEdgeId>();
            SubmittedCandidateRiverLinks=Array.Empty<int>();SubmittedCandidateRiverSegments=0;
            UsesDepthTestedRivers=false;SubmittedRiverRibbonSegments=0;_physicalRiverRanges.Clear();_simpleMouthRanges.Clear();ReplaceOwnedMesh(_candidateRiverMesh,null);
            ExposedSandFaces=ExposedRockFaces=0;
            SlopeSuppressedTrees=SlopeTreeCandidates=0;_cheapLandFaces=0;
            var fault=source.FaultReview;
            var lakeReview=source.LakeMeshReview;
            if(lakeReview is not null&&(!source.GeographyReview||fault is null||source.Tiles.Count!=fault.Topology.Cells.Count))
                throw new InvalidOperationException("Candidate lake mesh is restricted to locked full review.");
            var scopedLake=source.ScopedLakeReview;
            // Scoped payload already validated by the immutable source index.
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
            bool scoped=fault is null&&sourceIndex.HasBanks;
            if(scoped&&!ReferenceEquals(_scopedReliefSource,source))
            {
                using var scopePerf=perf.Measure(PerfPhase.ReliefScope);
                long scopeBytes=GC.GetAllocatedBytesForCurrentThread();
                _scopedRelief=new(source);
                _scopedIndexBytes=GC.GetAllocatedBytesForCurrentThread()-scopeBytes;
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
            var faultEdges=new HashSet<StrategicEdgeId>();
            var normals=_normalScratch;normals.Clear();
            _nextBankSamples.Clear();
            bool sectorCaching=source.GeographyReview&&source.CalibratedRelief&&scoped;
            if(sectorCaching)_sectorWindow++;
            _opaqueOceanTiles.Clear();_opaqueOceanSkippedFaces=0;_coarseOceanOmittedFaces=0;
            _coarseOceanPickBanks.Clear();_oceanPickOrigin=flat.Origin;_oceanPickTilePixels=tilePixels;
            // Interior open water only. Both the tile and every edge
            // neighbor must have the same opaque water stage, no modeled
            // lake and no fault wall, with every bed sample strictly below.
            // A full one-tile submerged guard retains coastal bed normals.
            bool cheapOcean=OpaqueOceanEnabled&&sectorCaching&&source.ScopedLakeReview is not null&&
                candidateLakeTiles is not null&&walls is not null;
            var submerged=new Dictionary<StrategicCellId,bool>();
            bool Submerged(StrategicCellId id)
            {
                if(submerged.TryGetValue(id,out bool cached))return cached;
                bool valid=materialTiles!.TryGetValue(id,out var tile)&&
                    tile.State.Terrain==SuefTerrainKind.OpenWater&&
                    tile.RelativeWaterLevelRaw is double stage&&
                    !candidateLakeTiles!.Contains(id)&&Center(tile)-sea<stage;
                if(valid)
                {
                    double stageRaw=tile!.RelativeWaterLevelRaw!.Value;
                    foreach(var edge in Edges(id))
                    {
                        if(walls!.ContainsKey(edge)){valid=false;break;}
                        var p=Bank(edge,id);
                        for(int k=0;k<5;k++)
                            if(p.At(k)-sea>=stageRaw){valid=false;break;}
                        if(!valid)break;
                    }
                }
                submerged.Add(id,valid);return valid;
            }
            bool InteriorOcean(StrategicCellId id,SuefMapTile tile)
            {
                if(!cheapOcean||!Submerged(id))return false;
                foreach(var edge in Edges(id))
                {
                    var neighbors=Incident(edge);
                    if(neighbors.Length!=2)return false;
                    foreach(var other in neighbors)
                        if(other!=id&&(!Submerged(other)||
                            materialTiles![other].RelativeWaterLevelRaw!=tile.RelativeWaterLevelRaw))
                            return false;
                }
                return true;
            }
            // Infrastructure and military are the only consumers of
            // these auxiliary anchors. In the full scoped review, avoid
            // materializing them for every unoccupied tile and bank.
            HashSet<PhysicalTacticalTileId>? requiredSites=null,requiredHalves=null;
            if(sectorCaching)
            {
                requiredSites=new();
                requiredHalves=new();
                foreach(var a in source.ProductiveAssets)
                    if(a.Phase==SuefInfrastructurePhase.Active)requiredSites.Add(a.Target.Node);
                foreach(var a in source.IndustrialAssets)
                    if(a.Phase==SuefInfrastructurePhase.Active)requiredSites.Add(a.Node);
                foreach(var a in source.Generators)
                    if(a.Phase==SuefInfrastructurePhase.Active)requiredSites.Add(a.Node);
                foreach(var a in source.EdgeAssets)
                    if(a.Phase==SuefInfrastructurePhase.Active){requiredHalves.Add(a.A);requiredHalves.Add(a.B);}
                foreach(var a in source.ElectricalLines)
                    if(a.Phase==SuefInfrastructurePhase.Active){requiredHalves.Add(a.A);requiredHalves.Add(a.B);}
                requiredSites.UnionWith(requiredHalves);
                foreach(var u in source.MilitaryUnits)
                    if(u.TilePosition is { } tile)requiredSites.Add(tile);
            }
            // Decide eligibility once for every resident tile before
            // emitting any faces. Only coarsen a shared edge when both
            // resident banks take the same opaque-water shortcut.
            var simpleOcean=new HashSet<StrategicCellId>();
            if(cheapOcean)
                foreach(var row in local)
                {
                    var tile=row.Tile.State.Tile;
                    if(requiredSites!.Contains(tile)||requiredHalves!.Contains(tile))continue;
                    if(InteriorOcean(tile.FineStrategicCellId,row.Tile))simpleOcean.Add(tile.FineStrategicCellId);
                }
            var rendered=new List<ResidentTile>();
            var sites=new Dictionary<PhysicalTacticalTileId,SiteGeometry>();
            var halves=new Dictionary<(PhysicalTacticalTileId,StrategicVertexId,StrategicVertexId),Vector3[]>();
            preparePerf.Dispose();
            var terrainPerf=perf.Measure(PerfPhase.ReliefTerrain);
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
                bool needSite=requiredSites is null||requiredSites.Contains(t.Tile);
                bool needHalf=requiredHalves is null||requiredHalves.Contains(t.Tile);
                // Scoped bank sites use their own bank corners below.
                if(needSite&&!(bankRelief&&scoped))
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
                    if(simpleOcean.Contains(cid))
                    {
                        // Keep fine quarters at every transition to
                        // protected geometry. Two eligible resident
                        // banks may share a single planar edge instead.
                        // The physical bank is unchanged.
                        var outline=_outlineCornerScratch;outline.Clear();
                        foreach(var eid in Edges(cid))
                        {
                            var (u,v)=Ends(eid);
                            Vector3 Point(double f)=>Position(f==0d?flat.Vertices[u]:f==1d?flat.Vertices[v]:
                                flat.Vertices[u].Lerp(flat.Vertices[v],(float)f),centerHeight);
                            Vector3 Tex(double f)=>textureVertices[u].Lerp(textureVertices[v],(float)f);
                            var a=Point(0);var ta=Tex(0);
                            outline[u]=a;
                            var adjacent=Incident(eid);
                            bool coarse=CoarseOceanEnabled&&adjacent.Length==2&&
                                simpleOcean.Contains(adjacent[0])&&simpleOcean.Contains(adjacent[1]);
                            int stride=coarse?4:1;
                            int firstFace=_faces.Count;
                            for(int q=stride;q<=4;q+=stride)
                            {
                                double fraction=q/4d;
                                var b=Point(fraction);var tb=Tex(fraction);
                                Triangle(top,a,b,tint,tint,tint,textureTop,ta,tb,true);
                                a=b;ta=tb;
                            }
                            _opaqueOceanSkippedFaces+=4;
                            if(coarse)
                            {
                                _coarseOceanOmittedFaces+=3;
                                if(_faces.Count==firstFace+1)
                                    _coarseOceanPickBanks.Add(firstFace,new(flat.Vertices[u],flat.Vertices[v]));
                            }
                            outline[v]=a;
                        }
                        _opaqueOceanTiles.Add(t.Tile);
                        rendered.Add(new(row.Tile,top,ids.Select(id=>outline[id]).ToArray()));
                        continue;
                    }
                    var bankSector=sectorCaching?SectorFor(V(row.Tile.Center)):null;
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
                    // A dry quarter already has a physical slope reading.
                    // Use its scalar rock coverage directly in review,
                    // avoiding the per-tile vertex-key blend and second
                    // material pass. Coastal blend remains unchanged.
                    bool cheapLand=CheapLandMaterialEnabled&&sectorCaching&&source.ScopedLakeReview is not null&&landBlend;
                    var blend=shoreBlend||(landBlend&&!cheapLand)?_blendScratch:null;
                    var shoreFaces=blend is null?null:_shoreFaceScratch;
                    blend?.Clear();shoreFaces?.Clear();
                    var centerKey=(0UL,0UL,0d);
                    var ownCorners=_ownCornerScratch;ownCorners.Clear();
                    var outlineCorners=_outlineCornerScratch;outlineCorners.Clear();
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
                        // Ordinary banks already have the canonical four
                        // quarters; allocate subdivisions only for actual walls.
                        var fs=QuarterFractions;
                        if(walls!.TryGetValue(eid,out var wall))
                        {
                            var fractions=_wallFractionsScratch;fractions.Clear();
                            foreach(double f in QuarterFractions)fractions.Add(f);
                            foreach(var tri in wall.Triangles)
                            {fractions.Add(tri.A.Fraction);fractions.Add(tri.B.Fraction);fractions.Add(tri.C.Fraction);}
                            fs=fractions.ToArray();
                            if(Incident(eid).All(localIds.Contains))faultEdges.Add(eid);
                        }
                        double H(double f){int k=Math.Min(3,(int)(f*4));return p.At(k)+(p.At(k+1)-(double)p.At(k))*(f*4-k);}
                        // Exact canonical positions, not the float UV anchors.
                        var tileCenter=row.Tile.Center;
                        var gu=canonicalVertices[u];var gv=canonicalVertices[v];
                        BankSamples ReadSamples()
                        {
                            (double Rock,double Loss) At(int k)
                            {
                                var face=SuefGeometricTerrain.Face(tileCenter,gu,gv,Center(row.Tile),p,k);
                                return (water?SuefExposedShoreMaterial.Coverage(face.Gradient):face.RockCoverage,face.SlopeLoss);
                            }
                            var s0=At(0);var s1=At(1);var s2=At(2);var s3=At(3);
                            return new(new(s0.Rock,s1.Rock,s2.Rock,s3.Rock),new(s0.Loss,s1.Loss,s2.Loss,s3.Loss));
                        }
                        var sampleKey=(cid,eid);
                        BankSamples samples;
                        CanonicalFanVertex[]? fan=null;
                        if(bankSector is not null)
                        {
                            if(bankSector.Banks.TryGetValue(sampleKey,out var entry))
                            {
                                samples=entry.Samples;fan=entry.Fan;
                                _bankSampleHits++;_sectorHits++;
                                if(entry.Window<_sectorWindow-1)_sectorReturnHits++;
                                if(_verifyIndexedReaches&&samples!=ReadSamples())
                                    throw new InvalidOperationException("Sector cache changed canonical bank samples.");
                            }
                            else
                            {
                                samples=ReadSamples();_sectorBankCount++;_sectorMisses++;
                            }
                            // The fault-specific variable subdivision path
                            // remains direct. Ordinary quarter fans reuse
                            // canonical geometry across distant anchors.
                            if(ReferenceEquals(fs,QuarterFractions))
                            {
                                CanonicalFanVertex ReadVertex(int k)
                                {
                                    double f=QuarterFractions[k];
                                    return new(f,H(f),Tex(f));
                                }
                                if(fan is null)
                                {
                                    fan=new CanonicalFanVertex[QuarterFractions.Length];
                                    for(int k=0;k<fan.Length;k++)fan[k]=ReadVertex(k);
                                    _canonicalFanMisses++;
                                }
                                else
                                {
                                    _canonicalFanHits++;
                                    if(_verifyIndexedReaches)
                                        for(int k=0;k<fan.Length;k++)
                                            if(fan[k]!=ReadVertex(k))
                                                throw new InvalidOperationException("Cached canonical fan differs from direct bank geometry.");
                                }
                            }
                            bankSector.Banks[sampleKey]=new(samples,_sectorWindow,fan);
                        }
                        else
                        {
                            if(_previousBankSamples.TryGetValue(sampleKey,out samples))
                            {
                                _bankSampleHits++;
                                if(_verifyIndexedReaches&&samples!=ReadSamples())
                                    throw new InvalidOperationException("Canonical bank cache changed slope samples.");
                            }
                            else samples=ReadSamples();
                            _nextBankSamples.Add(sampleKey,samples);
                        }
                        for(int j=0;j+1<fs.Length;j++)
                        {
                            // Project the stored chord fraction through the
                            // current exact endpoint projection, preserving
                            // shared float vertices and the normal field.
                            var left=fan is null?new CanonicalFanVertex(fs[j],H(fs[j]),Tex(fs[j])):fan[j];
                            var right=fan is null?new CanonicalFanVertex(fs[j+1],H(fs[j+1]),Tex(fs[j+1])):fan[j+1];
                            var a=Point(left.Fraction,left.HeightRaw);var b=Point(right.Fraction,right.HeightRaw);
                            var ta=left.Anchor;var tb=right.Anchor;
                            var bedTint=shoreBlend?new Color("#dbc68f"):sectorTint;
                            if(cheapLand)
                            {
                                int segment=Math.Min(3,(int)((fs[j]+fs[j+1])*2d));
                                float coverage=(float)samples.Rock.At(segment)*(1f-snow);
                                bedTint=new Color(bedTint.R,bedTint.G,bedTint.B,coverage);
                            }
                            int bedIndex=_faces.Count;
                            Triangle(bedTop,a,b,bedTint,bedTint,bedTint,textureTop,ta,tb,false,shoreBlend,landBlend);
                            if(cheapLand&&_faces.Count>bedIndex)_cheapLandFaces++;
                            if(blend is not null&&_faces.Count>bedIndex)
                            {
                                // Actual terrain is the bedrock body; no
                                // detached boulders or fabricated cliffs.
                                // Slope uses unamplified heights and the
                                // canonical tangent plane, never screen Y.
                                // Use the unsplit quarter triangle for a
                                // stable weight, independent of wall subdivisions.
                                int segment=Math.Min(3,(int)((fs[j]+fs[j+1])*2d));
                                double weight=samples.Rock.At(segment);
                                (ulong,ulong,double) Key(double f)=>f==0d?(u.Value,0UL,0d):
                                    f==1d?(v.Value,0UL,0d):(0UL,eid.Value,f);
                                var ka=Key(fs[j]);var kb=Key(fs[j+1]);
                                blend.Add(centerKey,weight);blend.Add(ka,weight);blend.Add(kb,weight);
                                if(_faces[bedIndex].B!=a)(ka,kb)=(kb,ka);
                                shoreFaces!.Add((bedIndex,centerKey,ka,kb));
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
                                    // Stream the same ordered fan without a temporary
                                    // managed array for each clipped wet polygon.
                                    var poly=candidateFace.Polygon;
                                    int start=_faces.Count;
                                    if(poly.Count>=3)
                                    {
                                        var root=WetPoint(poly[0]);var previous=WetPoint(poly[1]);
                                        for(int k=2;k<poly.Count;k++)
                                        {
                                            var next=WetPoint(poly[k]);
                                            Triangle(root.P,previous.P,next.P,waterTint,waterTint,waterTint,
                                                root.T,previous.T,next.T,!candidateFace.Frozen);
                                            previous=next;
                                        }
                                    }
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
                                var input=_clipInput;
                                input[0]=(bedTop,textureTop);input[1]=(a,ta);input[2]=(b,tb);
                                var poly=_clipOutput;int count=0;
                                for(int k=0;k<3;k++)
                                {
                                    var l=input[k];var r=input[(k+1)%3];
                                    bool wet=l.P.Y<y,next=r.P.Y<y;
                                    if(wet)poly[count++]=(new(l.P.X,y,l.P.Z),l.T);
                                    if(wet!=next)
                                    {
                                        float f=(y-l.P.Y)/(r.P.Y-l.P.Y);
                                        var cut=l.P.Lerp(r.P,f);cut.Y=y;
                                        poly[count++]=(cut,l.T.Lerp(r.T,f));
                                    }
                                }
                                for(int k=1;k+1<count;k++)
                                    Triangle(poly[0].P,poly[k].P,poly[k+1].P,waterTint,waterTint,waterTint,
                                        poly[0].T,poly[k].T,poly[k+1].T,liquid);
                            }
                        }
                        // Each half follows its own bank. A port may use
                        // just one side; a road never invents a common height.
                        if(scoped&&needHalf)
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
                            double slopeLoss=samples.Loss.At(segment);
                            var treeStage=Fringe(segment);
                            var candidateTreeStage=CandidateFace(segment);
                            bool dryTree=sharedLake?candidateTreeStage is null||
                                ground.Y>=DrawHeight((float)(candidateTreeStage.RelativeLevelSumRaw/2_000_000d)):
                                treeStage is null||ground.Y>=DrawHeight((float)(treeStage.Value.LevelRaw/1_000_000d));
                            if(dryTree&&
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
                    if(scoped&&needSite)sites[t.Tile]=new SiteGeometry(top,footprint,visible,ids.Select(id=>ownCorners[id]).ToArray());
                    rendered.Add(new(row.Tile,surfaceTop,ids.Select(id=>outlineCorners[id]).ToArray()));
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
                rendered.Add(new(row.Tile,top,ids.Select(id=>positions[id]).ToArray()));
            }
            (_previousBankSamples,_nextBankSamples)=(_nextBankSamples,_previousBankSamples);
            _nextBankSamples.Clear();
            if(sectorCaching)TrimBankSectors();
            terrainPerf.Dispose();
            if(bankRelief)
            {
                var wallPerf=perf.Measure(PerfPhase.ReliefWalls);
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
                wallPerf.Dispose();
                using var riverPerf=perf.Measure(PerfPhase.ReliefRivers);
                var lines=new List<Vector2>();
                // No whole-world river dictionary allocation on each frame.
                var riverByEdge=sourceIndex.RiversByEdge;
                var reviewRivers=candidateRivers is null?fault?.Rivers.Rivers.ToDictionary(r=>r.Edge!.Value):null;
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
                        void Emit(IReadOnlyList<(Vector3 P,Vector3 T)> poly)
                        {
                            for(int k=1;k+1<poly.Count;k++)
                            {
                                var a=poly[0];var b=poly[k];var c=poly[k+1];
                                float winding=(c.P-a.P).Cross(b.P-a.P).Y;
                                if(Mathf.Abs(winding)<1e-12f)continue;
                                if(winding<0f)(b,c)=(c,b);
                                foreach(var v in new[]{a,b,c})
                                {riverVertices.Add(v.P);riverTextures.Add(v.T);riverColors.Add(tint);}
                            }
                        }
                        // Do not taper or discard the buried end of the
                        // strip. The opaque water/ice mesh already hides
                        // it via the normal depth test. Keep the split
                        // only at a real crossing for the contact witness.
                        if(stage is float y&&points.Any(p=>p.P.Y<y)&&points.Any(p=>p.P.Y>y))
                        {
                            Emit(ClipRiver(points,p=>p.Y-y));
                            Emit(ClipRiver(points,p=>y-p.Y));
                        }
                        else Emit(points);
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
                    Vector2 Xz(Vector3 p)=>new(p.X,p.Z);
                    // One width per reach. Use the existing calibrated
                    // midpoint fractions, expressed in projected map units.
                    // The width stays the same through the receiving tile.
                    float ReachHalfWidth(SuefLakeRiverReview.Reach reach)
                    {
                        var a=Xz(BankPoint(reach.Edge,reach.Bank,0m));
                        var b=Xz(BankPoint(reach.Edge,reach.Bank,1m));
                        var axis=b-a;
                        if(axis.LengthSquared()==0f)return 0f;
                        axis=axis.Normalized();
                        var side=new Vector2(-axis.Y,axis.X);
                        var widths=reach.SurfaceBanks.Where(bank=>localIds.Contains(bank.Cell))
                            .Select(bank=>Mathf.Abs((Xz(BankCenter(bank.Cell))-a).Dot(side))*(float)bank.Fractions[2]).ToArray();
                        return widths.Length==0?0f:widths.Average();
                    }
                    // Reuse the disclosed fan quarters for neighboring
                    // reaches. No per-reach terrain mesh reconstruction.
                    var riverFans=new Dictionary<StrategicCellId,
                        List<((Vector3 P,Vector3 T)[] Triangle,float? Stage)>>();
                    List<((Vector3 P,Vector3 T)[] Triangle,float? Stage)> Fan(StrategicCellId cell)
                    {
                        if(riverFans.TryGetValue(cell,out var cached))return cached;
                        var result=new List<((Vector3 P,Vector3 T)[] Triangle,float? Stage)>();
                        var c=BankCenter(cell);var tc=CenterTexture(cell);
                        foreach(var edge in Edges(cell))
                        {
                            var (u,v)=Ends(edge);
                            if(!flat.Vertices.ContainsKey(u)||!flat.Vertices.ContainsKey(v)||
                                !textureVertices.ContainsKey(u)||!textureVertices.ContainsKey(v))continue;
                            for(int q=0;q<4;q++)
                            {
                                decimal a=q/4m,b=(q+1)/4m;
                                result.Add((new[]{(c,tc),(BankPoint(edge,cell,a),BankTexture(edge,a)),
                                    (BankPoint(edge,cell,b),BankTexture(edge,b))},WetPlane(cell,edge,q)));
                            }
                        }
                        riverFans.Add(cell,result);return result;
                    }
                    // The only calibrated river primitive: a rectangular
                    // band clipped to the original terrain triangles and
                    // terrain fan, including the short buried overlap.
                    // The existing opaque water plane masks the excess.
                    void PaintBand(StrategicCellId cell,Vector3 from,Vector3 to,float halfWidth,
                        float startPad,float endPad,float? receivingStage=null)
                    {
                        var origin=Xz(from);var axis=Xz(to)-origin;
                        float length=axis.Length();
                        if(length<=0f||halfWidth<=0f)return;
                        axis/=length;
                        var side=new Vector2(-axis.Y,axis.X);
                        float Along(Vector3 p)=>(Xz(p)-origin).Dot(axis);
                        float Across(Vector3 p)=>(Xz(p)-origin).Dot(side);
                        var tint=RiverTint(cell);
                        foreach(var fan in Fan(cell))
                        {
                            var triangle=fan.Triangle;
                            float a=Along(triangle[0].P),b=Along(triangle[1].P),c=Along(triangle[2].P);
                            if(Mathf.Max(a,Mathf.Max(b,c))<-startPad||Mathf.Min(a,Mathf.Min(b,c))>length+endPad)continue;
                            a=Across(triangle[0].P);b=Across(triangle[1].P);c=Across(triangle[2].P);
                            if(Mathf.Max(a,Mathf.Max(b,c))<-halfWidth||Mathf.Min(a,Mathf.Min(b,c))>halfWidth)continue;
                            var poly=ClipRiver(triangle,p=>Along(p)+startPad);
                            if(poly.Count<3)continue;
                            poly=ClipRiver(poly,p=>length+endPad-Along(p));
                            if(poly.Count<3)continue;
                            poly=ClipRiver(poly,p=>halfWidth-Across(p));
                            if(poly.Count<3)continue;
                            poly=ClipRiver(poly,p=>halfWidth+Across(p));
                            if(poly.Count<3)continue;
                            float? stage=fan.Stage;
                            if(receivingStage is float receiver)
                                stage=Mathf.Max(receiver,stage??receiver);
                            Patch(poly,stage,tint);
                        }
                    }
                    // Exposed endpoint on a disclosed water-bearing
                    // tile. A radial strip reaches the original water
                    // plane; it is not a new hydraulic continuation.
                    void PaintMouth(SuefLakeRiverReview.Reach reach,StrategicVertexId vertex,
                        StrategicCellId body,long levelSumRaw,bool start,float width)
                    {
                        var own=BankPoint(reach.Edge,reach.Bank,start?0m:1m);
                        var bodyCenter=BankCenter(body);
                        float stage=DrawHeight((float)((levelSumRaw/2d-sea)/1_000_000d));
                        if(own.Y<=stage||bodyCenter.Y>=stage)return;
                        int firstVertex=riverVertices.Count;
                        PaintBand(body,own,bodyCenter,width,width,0f,stage);
                        if(riverVertices.Count>firstVertex)
                            _simpleMouthRanges.Add((firstVertex,riverVertices.Count-firstVertex,stage));
                    }
                    // For an inlet or an otherwise uncertified visual
                    // contact, allow the same strip only when one local
                    // receiving sector has a matching bank tier and a
                    // wet center. Do not invent a route across a fault.
                    (StrategicCellId Cell,long Stage)? VisualReceiver(SuefLakeRiverReview.Reach reach,
                        StrategicVertexId vertex,bool start)
                    {
                        if(!incident.TryGetValue(vertex,out var around))return null;
                        long corner=Bank(reach.Edge,reach.Bank).At(start?0:4);
                        var receivers=new List<(StrategicCellId Cell,long Stage)>();
                        foreach(var tile in around)
                        {
                            var cell=tile.State.Tile.FineStrategicCellId;
                            if(!localIds.Contains(cell))continue;
                            var edges=Edges(cell).Where(e=>{var ends=Ends(e);return ends.U==vertex||ends.V==vertex;}).ToArray();
                            if(edges.Length!=2||edges.Any(e=>Bank(e,cell).At(Ends(e).U==vertex?0:4)!=corner))continue;
                            var stages=edges.Select(e=>candidateFaces!.GetValueOrDefault(new(cell,e,Ends(e).U==vertex?0:3)))
                                .Where(f=>f is not null).Select(f=>f!.RelativeLevelSumRaw+2L*sea).Distinct().ToArray();
                            if(stages.Length==0&&Water(tile.State.Terrain)&&!candidateLakeTiles!.Contains(cell)&&
                                tile.RelativeWaterLevelRaw is double h)
                                stages=new[]{checked((long)(2d*h)+2L*sea)};
                            if(stages.Length==1&&2L*Center(tile)<stages[0]&&2L*corner>stages[0])
                                receivers.Add((cell,stages[0]));
                        }
                        return receivers.Count==1?receivers[0]:null;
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
                    var localReaches=sourceIndex.LocalReaches(localIds,localEdges);
                    if(_verifyIndexedReaches&&!localReaches.SequenceEqual(candidateRivers.Where(reach=>
                        localEdges.Contains(reach.Edge)&&localIds.Contains(reach.Bank))))
                        throw new InvalidOperationException("Indexed river selection differs from full scan or original order.");
                    foreach(var reach in localReaches)
                    {
                        var eid=reach.Edge;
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
                        float width=physical?ReachHalfWidth(reach):0f;
                        foreach(var interval in reach.Exposed)
                        {
                            if(physical)
                            {
                                foreach(var bank in reach.SurfaceBanks.Where(b=>localIds.Contains(b.Cell)))
                                    // The same half-width overlap at a
                                    // wet cutoff as at a dry junction.
                                    PaintBand(bank.Cell,BankPoint(eid,bank.Cell,interval.Start),
                                        BankPoint(eid,bank.Cell,interval.End),width,width,width);
                            }
                            else
                            {
                                var cuts=Enumerable.Range(1,3).Select(q=>q/4m)
                                    .Where(f=>f>interval.Start&&f<interval.End)
                                    .Prepend(interval.Start).Append(interval.End).ToArray();
                                for(int i=0;i+1<cuts.Length;i++)Stroke(At(cuts[i]),At(cuts[i+1]));
                            }
                        }
                        if(physical&&riverVertices.Count>physicalStart)
                            _physicalRiverRanges.Add(reach.Link,(physicalStart,riverVertices.Count-physicalStart));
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
                            if(!physical)Stroke(At(start?0m:1m),Position(flat.Vertices[mouth.Vertex].Lerp(receiver.Center,(float)fraction),
                                (float)((level/2d-sea)/1_000_000d)));
                            submittedMouths.Add(reach.Link);submittedMouthEdges.Add(eid);
                        }
                        if(physical)
                        {
                            foreach(var vertex in new[]{u,v})
                            {
                                bool start=vertex==u;
                                if(!reach.Exposed.Any(p=>start?p.Start==0m:p.End==1m))continue;
                                if(reach.Continuation is { } m&&m.Vertex==vertex&&localIds.Contains(m.Receiver))
                                    PaintMouth(reach,vertex,m.Receiver,m.LevelSumRaw,start,width);
                                else if(VisualReceiver(reach,vertex,start) is { } contact)
                                    PaintMouth(reach,vertex,contact.Cell,contact.Stage,start,width);
                            }
                        }
                        if(physical&&riverVertices.Count>physicalStart)
                        {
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
                    if(!riverByEdge!.TryGetValue(eid,out var river))continue;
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
            SubmitTerrain(source,normals);
            }
            using(perf.Measure(PerfPhase.ReliefAssets))
            {
                UpdateTrees(zoom,sectorCaching&&_strategicCamera&&source.ScopedLakeReview is not null);
                 BuildInfrastructure(source,sites,halves);
                BuildMilitary(source,sites,positions);
                _lastAuxSites=sites.Count;_lastAuxHalves=halves.Count;
            }
            using(perf.Measure(PerfPhase.ReliefResident))
            {
                BuildPickBlocks();
                _residentTiles=rendered;_residentVertices=positions;
                _frame=ProjectResident(flat.Origin,flat.Scale);
            }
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
        private ArrayMesh? BuildReliefMesh(Dictionary<Vector3,Vector3> normals,bool[]? excluded=null,int excludedCount=0)
        {
            int count=checked((_faces.Count-excludedCount)*3),i=0;
            if(count==0)return null;
            var vertices=new Vector3[count];var normalRows=new Vector3[count];
            var colors=new Color[count];var uv=new Vector2[count];var uv2=new Vector2[count];
            void Add(Vector3 v,Color color,Vector3 tex,bool water,Vector3? wallNormal=null,bool shoreBed=false,bool landRock=false)
            {
                vertices[i]=v;normalRows[i]=(wallNormal??normals[v]).Normalized();colors[i]=color;
                uv[i]=new Vector2(wallNormal.HasValue?-2f:shoreBed?-1f:landRock?-3f:water?1f:0f,tex.X);
                uv2[i]=new Vector2(tex.Y,tex.Z);i++;
            }
            for(int faceIndex=0;faceIndex<_faces.Count;faceIndex++)
            {
                if(excluded is not null&&excluded[faceIndex])continue;
                var f=_faces[faceIndex];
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

        // Retain contiguous face order (including separate walls).
        // Bounds are built once per resident mesh, not once per pointer
        // event. No alternate geometry, sorting, or changed tie-break.
        private void BuildPickBlocks()
        {
            _pickBlocks.Clear();
            for(int first=0;first<_faces.Count;)
            {
                int end=first;
                var tile=_faces[first].Tile;
                var lo=new Vector3(float.PositiveInfinity,float.PositiveInfinity,float.PositiveInfinity);
                var hi=new Vector3(float.NegativeInfinity,float.NegativeInfinity,float.NegativeInfinity);
                void Include(Vector3 p)
                {
                    lo=new Vector3(Mathf.Min(lo.X,p.X),Mathf.Min(lo.Y,p.Y),Mathf.Min(lo.Z,p.Z));
                    hi=new Vector3(Mathf.Max(hi.X,p.X),Mathf.Max(hi.Y,p.Y),Mathf.Max(hi.Z,p.Z));
                }
                while(end<_faces.Count&&end-first<64&&_faces[end].Tile==tile)
                {
                    var f=_faces[end++];Include(f.A);Include(f.B);Include(f.C);
                }
                // Expand for floating-point roundoff at shared edges.
                var pad=new Vector3(.001f,.001f,.001f);
                _pickBlocks.Add(new(first,end-first,lo-pad,hi+pad));
                first=end;
            }
        }

        private static bool RayMeetsBlock(Vector3 origin,Vector3 direction,PickBlock block)
        {
            // Double precision slab test; conservative for planar walls
            // and zero direction components. No nearest-distance pruning
            // so the original strict d < best triangle tie rule survives.
            double near=0d,far=double.PositiveInfinity;
            bool Axis(float o,float d,float lo,float hi)
            {
                if(d==0f)return o>=lo&&o<=hi;
                double a=((double)lo-o)/d,b=((double)hi-o)/d;
                near=Math.Max(near,Math.Min(a,b));
                far=Math.Min(far,Math.Max(a,b));
                return near<=far;
            }
            return Axis(origin.X,direction.X,block.Min.X,block.Max.X)&&
                Axis(origin.Y,direction.Y,block.Min.Y,block.Max.Y)&&
                Axis(origin.Z,direction.Z,block.Min.Z,block.Max.Z);
        }

        internal PhysicalTacticalTileId? Pick(Vector2 point)=>PickCore(point,true,out _);

        private PhysicalTacticalTileId? PickCore(Vector2 point,bool indexed,out int tested)
        {
            tested=0;
            if(_frame is null||point.X<0||point.Y<0||point.X>=_size.X||point.Y>=_size.Y)return null;
            var pixel=ToViewport(point);
            var origin=_camera.ProjectRayOrigin(pixel);var direction=_camera.ProjectRayNormal(pixel);
            float best=float.PositiveInfinity;PhysicalTacticalTileId? hit=null;
            int count=0;
            // Reconstruct the original projected quarter endpoints only
            // for ray candidates. Preserve arithmetic, winding and ordering,
            // including the strict nearest-distance tie rule.
            void Visit(int i,Action<Face> visit)
            {
                var f=_faces[i];
                if(!_coarseOceanPickBanks.TryGetValue(i,out var bank))
                {visit(f);return;}
                Vector3 Point(int q)
                {
                    var p=q==0?bank.U:q==4?bank.V:bank.U.Lerp(bank.V,q/4f);
                    return new((p.X-_oceanPickOrigin.X)/_oceanPickTilePixels,
                        f.A.Y,(p.Y-_oceanPickOrigin.Y)/_oceanPickTilePixels);
                }
                var a=Point(0);
                for(int q=1;q<=4;q++)
                {
                    var b=Point(q);
                    var n=(b-f.A).Cross(a-f.A);
                    if(n.LengthSquared()>=1e-12f)
                        visit(n.Y<0?f with {B=b,C=a}:f with {B=a,C=b});
                    a=b;
                }
            }
            void Test(Face f)
            {
                count++;
                var e1=f.B-f.A;var e2=f.C-f.A;var p=direction.Cross(e2);float det=e1.Dot(p);
                if(Mathf.Abs(det)<1e-7f)return;
                var t=origin-f.A;float u=t.Dot(p)/det;
                if(u<0||u>1)return;
                var q=t.Cross(e1);float v=direction.Dot(q)/det;
                if(v<0||u+v>1)return;
                float d=e2.Dot(q)/det;
                if(d>=0&&d<best){best=d;hit=f.Tile;}
            }
            Action<Face> test=Test;
            if(indexed)
            {
                foreach(var block in _pickBlocks)
                    if(RayMeetsBlock(origin,direction,block))
                        for(int i=block.First;i<block.First+block.Count;i++)Visit(i,test);
            }
            else for(int i=0;i<_faces.Count;i++)Visit(i,test);
            // A strict float ray/triangle intersection can reject both
            // triangles at a shared edge. The old hidden seabed could
            // conceal that miss. Only on a complete miss, retry the actual
            // retained horizontal ocean triangles in double precision
            // with a sub-pixel geometric tolerance. Never invent a tile
            // from the nominal map or bypass the resident geometry.
            if(!hit.HasValue&&_opaqueOceanTiles.Count!=0&&direction.Y<0f)
            {
                double nearest=double.PositiveInfinity;
                void Retry(Face f)
                {
                    if(!f.Water||!_opaqueOceanTiles.Contains(f.Tile)||
                        f.A.Y!=f.B.Y||f.A.Y!=f.C.Y)return;
                    count++;
                    double d=((double)f.A.Y-origin.Y)/direction.Y;
                    if(d<0d||d>=nearest)return;
                    double x=origin.X+d*direction.X,z=origin.Z+d*direction.Z;
                    double Cross(Vector3 a,Vector3 b,double px,double pz)
                        =>((double)b.X-a.X)*(pz-a.Z)-((double)b.Z-a.Z)*(px-a.X);
                    double area=Cross(f.A,f.B,f.C.X,f.C.Z);
                    if(area==0d)return;
                    double sign=area>0d?1d:-1d;
                    bool Inside(Vector3 a,Vector3 b)
                    {
                        double dx=(double)b.X-a.X,dz=(double)b.Z-a.Z;
                        return sign*Cross(a,b,x,z)>=-0.00001d*Math.Sqrt(dx*dx+dz*dz);
                    }
                    if(Inside(f.A,f.B)&&Inside(f.B,f.C)&&Inside(f.C,f.A))
                    {nearest=d;hit=f.Tile;}
                }
                Action<Face> retry=Retry;
                if(indexed)
                {
                    foreach(var block in _pickBlocks)
                        if(RayMeetsBlock(origin,direction,block))
                            for(int i=block.First;i<block.First+block.Count;i++)Visit(i,retry);
                }
                else for(int i=0;i<_faces.Count;i++)Visit(i,retry);
                if(hit.HasValue&&indexed)_opaqueOceanPickRepairs++;
            }
            tested=count;return hit;
        }

        // Qualify the common observer-independent horizontal representation
        // against the existing complete mesh, including wet faces and walls.
        // This is a prerequisite for a GPU-resident sector path, not a new
        // rendering projection. The current height remains in local units.
        internal void VerifyCanonicalFaceProjection()
        {
            if(_source is null||_frame is null||_faces.Count==0)
                throw new InvalidOperationException("Missing canonical projection witness.");
            float tilePixels=Math.Max(2f,_meshScale*1.1f/_source.Physical.M);
            float factor=_meshScale/tilePixels/(_source.Physical.M/1.1f);
            var east=_meshNorth.Cross(_meshCenter).Normalized();
            float maxError=0f;int vertices=0;
            void Check(Vector3 p,Vector3 anchor)
            {
                var expected=new Vector2(anchor.Dot(east),-anchor.Dot(_meshNorth))*factor;
                float error=expected.DistanceTo(new Vector2(p.X,p.Z));
                if(!float.IsFinite(error)||error>.001f)
                    throw new InvalidOperationException($"Canonical horizontal projection differs by {error} local units.");
                maxError=Math.Max(maxError,error);vertices++;
            }
            foreach(var face in _faces)
            {Check(face.A,face.TA);Check(face.B,face.TB);Check(face.C,face.TC);}
            GD.Print(FormattableString.Invariant($"GA_PERF03E2_PROJECTION vertices={vertices} max_error={maxError:F8} parity=true"));
        }

        internal void VerifyIndexedPicking()
        {
            if(_frame is null||_faces.Count==0)throw new InvalidOperationException("Missing resident picking geometry.");
            long indexedTests=0,referenceTests=0,indexedTicks=0,referenceTicks=0;
            int rays=0;
            // Inset corners, interior and exact center, in the actual
            // Godot camera. Compare canonical identity, not just hits.
            foreach(float x in new[]{.025f,.25f,.5f,.75f,.975f})
                foreach(float y in new[]{.025f,.25f,.5f,.75f,.975f})
                {
                    var point=new Vector2(_size.X*x,_size.Y*y);
                    long t=System.Diagnostics.Stopwatch.GetTimestamp();
                    var indexed=PickCore(point,true,out int n);
                    indexedTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-t;
                    t=System.Diagnostics.Stopwatch.GetTimestamp();
                    var reference=PickCore(point,false,out int m);
                    referenceTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-t;
                    if(indexed!=reference)
                        throw new InvalidOperationException($"Indexed picking differs from full triangle scan at {point}.");
                    indexedTests+=n;referenceTests+=m;rays++;
                }
            if(indexedTests>=referenceTests)
                throw new InvalidOperationException("Picking broad phase did not reject any triangles.");
            GD.Print(FormattableString.Invariant($"GA_PERF03B_PICK rays={rays} parity=true faces={_faces.Count} blocks={_pickBlocks.Count} indexed_tests={indexedTests} reference_tests={referenceTests} indexed_ms={indexedTicks*1000d/System.Diagnostics.Stopwatch.Frequency:F3} reference_ms={referenceTicks*1000d/System.Diagnostics.Stopwatch.Frequency:F3}"));
        }

        // Full review has no fog holes. Sample actual submitted geometry
        // at inset screen points, including the near edge of tall relief.
        internal void VerifyFullReviewCoverage()
        {
            if(_source?.GeographyReview!=true||_frame is null)throw new InvalidOperationException("Require full review coverage.");
            foreach(float x in new[]{.025f,.25f,.5f,.75f,.975f})
                foreach(float y in new[]{.025f,.25f,.5f,.75f,.975f})
                    if(!Pick(new Vector2(_size.X*x,_size.Y*y)).HasValue)
                    {
                        var pixel=ToViewport(new Vector2(_size.X*x,_size.Y*y));
                        var origin=_camera.ProjectRayOrigin(pixel);var direction=_camera.ProjectRayNormal(pixel);
                        float minY=_faces.Min(f=>Mathf.Min(f.A.Y,Mathf.Min(f.B.Y,f.C.Y)));
                        float maxY=_faces.Max(f=>Mathf.Max(f.A.Y,Mathf.Max(f.B.Y,f.C.Y)));
                        throw new InvalidOperationException($"Full relief window missed screen ray {x:F3},{y:F3} at zoom {_zoom:F2}; origin={origin} direction={direction} meshY=[{minY:F3},{maxY:F3}] camera={_camera.Position} fov={_camera.Fov:F3} far={_camera.Far:F3}.");
                    }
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
