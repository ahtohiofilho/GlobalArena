using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private sealed partial class PlayerRelief
    {
        // One representative per occupied own tile, not one scene object
        // per worker. The same atlas and pooled nodes serve all roles.
        private const float CivilianFigureHeight=.62f;
        private const int CivilianCellWidth=48,CivilianCellHeight=64;
        private Texture2D? _civilianAtlas;
        private readonly List<Sprite3D> _civilianFigures=new();
        private readonly List<PhysicalWorkerId> _civilianFigureWorkers=new();
        private readonly HashSet<PhysicalTacticalTileId> _civilianFigureTiles=new();
        private IReadOnlyList<ResidentTile>? _civilianFigureResidents;
        private SuefPlayerMap? _civilianFigureSource;
        private ulong _civilianFigureTurn;
        internal long CivilianFigureUpdates{get;private set;}
        internal int CivilianFigureCount=>_civilianFigureTiles.Count;
        internal bool HasCivilianFigure(PhysicalTacticalTileId tile)=>_civilianFigureTiles.Contains(tile);

        private static int CivilianRole(SuefPlayerWorker worker)
        {
            if(worker.Activity!=PhysicalWorkerActivity.Producing)return 0;
            if(worker.Commodity.Value==1U)return 2;
            if(worker.Commodity.Value==2U||FoundationMineralCommodityCatalog.TryGetMineral(worker.Commodity,out _))return 3;
            return GlobalArena.Foundation.Agriculture.CropCatalog.All.Any(c=>(uint)c.Id+2U==worker.Commodity.Value)?1:0;
        }

        internal void SyncCivilianFigures(SuefPlayerSnapshot snapshot)
        {
            if(ReferenceEquals(_civilianFigureSource,_source)&&
                ReferenceEquals(_civilianFigureResidents,_residentTiles)&&_civilianFigureTurn==snapshot.Turn)return;
            _civilianFigureSource=_source;_civilianFigureResidents=_residentTiles;_civilianFigureTurn=snapshot.Turn;
            CivilianFigureUpdates++;
            _civilianFigureTiles.Clear();_civilianFigureWorkers.Clear();
            int used=0;
            if(_source is not null&&!_source.GeographyReview&&_source.FaultReview is null&&_residentTiles is not null)
            {
                var occupied=snapshot.Workers.GroupBy(w=>w.Tile)
                    .ToDictionary(g=>g.Key,g=>g.OrderBy(w=>w.Worker.Value).First());
                foreach(var resident in _residentTiles)
                {
                    var tile=resident.Tile.State.Tile;
                    if(!occupied.TryGetValue(tile,out var worker))continue;
                    _civilianAtlas??=GD.Load<Texture2D>("res://Assets/Units/ga-civilian-study.svg");
                    if(_civilianAtlas is null)continue; // Keep canonical marker fallback.
                    if(used==_civilianFigures.Count)
                    {
                        var figure=new Sprite3D{
                            Texture=_civilianAtlas,RegionEnabled=true,
                            PixelSize=CivilianFigureHeight/CivilianCellHeight,
                            Billboard=BaseMaterial3D.BillboardModeEnum.FixedY,
                            AlphaCut=SpriteBase3D.AlphaCutMode.Discard,
                            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                            TextureFilter=BaseMaterial3D.TextureFilterEnum.Linear,
                            Shaded=false,NoDepthTest=false};
                        _viewport.AddChild(figure);_civilianFigures.Add(figure);
                    }
                    var sprite=_civilianFigures[used++];
                    sprite.RegionRect=new Rect2(CivilianRole(worker)*CivilianCellWidth,0,CivilianCellWidth,CivilianCellHeight);
                    // Same resident surface anchor used by map picking;
                    // the foot stays at the tile as the camera rotates.
                    sprite.Position=resident.Center+Vector3.Up*(CivilianFigureHeight*.5f+.012f);
                    sprite.Visible=true;
                    _civilianFigureTiles.Add(tile);_civilianFigureWorkers.Add(worker.Worker);
                }
            }
            for(int i=used;i<_civilianFigures.Count;i++)_civilianFigures[i].Visible=false;
        }

        private void ClearCivilianFigures()
        {
            foreach(var sprite in _civilianFigures)sprite.Visible=false;
            _civilianFigureTiles.Clear();_civilianFigureWorkers.Clear();_civilianFigureSource=null;_civilianFigureResidents=null;
        }

        // Click the actual camera-facing rectangle, not the terrain
        // behind its head. Only invoked on a completed left click.
        // Transparent margins are intentionally a small forgiving hit area.
        internal PhysicalWorkerId? PickCivilianFigure(Vector2 point)
        {
            if(_civilianFigureWorkers.Count==0||_frame is null||point.X<0||point.Y<0||
                point.X>=_size.X||point.Y>=_size.Y)return null;
            var pixel=ToViewport(point);
            var origin=_camera.ProjectRayOrigin(pixel);
            var direction=_camera.ProjectRayNormal(pixel);
            var right=_camera.GlobalTransform.Basis.X;
            right.Y=0f;right=right.Normalized();
            var normal=right.Cross(Vector3.Up);
            float denominator=direction.Dot(normal);
            if(Mathf.Abs(denominator)<1e-6f)return null;
            float best=float.PositiveInfinity;PhysicalWorkerId? worker=null;
            for(int i=0;i<_civilianFigureWorkers.Count;i++)
            {
                var figure=_civilianFigures[i];
                float distance=(figure.Position-origin).Dot(normal)/denominator;
                if(distance<=0f||distance>=best)continue;
                var offset=origin+direction*distance-figure.Position;
                if(Mathf.Abs(offset.Dot(right))>CivilianFigureHeight*CivilianCellWidth/(2f*CivilianCellHeight)||
                    Mathf.Abs(offset.Y)>CivilianFigureHeight*.5f)continue;
                best=distance;worker=_civilianFigureWorkers[i];
            }
            if(worker is null)return null;
            PickCore(point,true,out _,out float terrainDistance);
            return best<=terrainDistance+.002f?worker:null;
        }

        internal Vector2 CivilianFigurePoint(PhysicalWorkerId worker)
        {
            int index=_civilianFigureWorkers.IndexOf(worker);
            if(index<0)throw new InvalidOperationException("Worker has no resident billboard.");
            return ToCanvas(_camera.UnprojectPosition(_civilianFigures[index].Position));
        }

        internal void VerifyCivilianFigures(SuefPlayerSnapshot snapshot)
        {
            if(_residentTiles is null)throw new InvalidOperationException("No resident terrain for civilian figures.");
            var expected=_source!.GeographyReview||_source.FaultReview is not null?
                Array.Empty<PhysicalTacticalTileId>():_residentTiles.Select(t=>t.Tile.State.Tile)
                    .Intersect(snapshot.Workers.Select(w=>w.Tile)).ToArray();
            if(!_civilianFigureTiles.SetEquals(expected)||
                _civilianFigures.Count(s=>s.Visible)!=expected.Length||_civilianFigureWorkers.Count!=expected.Length)
                throw new InvalidOperationException("Civilian figures lost resident ownership/scope.");
            if(expected.Length>0&&(_civilianAtlas is null||_civilianAtlas.GetWidth()!=192||_civilianAtlas.GetHeight()!=64))
                throw new InvalidOperationException("Civilian atlas import failed.");
            int index=0;
            foreach(var resident in _residentTiles.Where(t=>_civilianFigureTiles.Contains(t.Tile.State.Tile)))
            {
                var sprite=_civilianFigures[index++];
                var worker=snapshot.Workers.Where(w=>w.Tile==resident.Tile.State.Tile).OrderBy(w=>w.Worker.Value).First();
                if(sprite.Texture!=_civilianAtlas||sprite.NoDepthTest||sprite.Billboard!=BaseMaterial3D.BillboardModeEnum.FixedY||
                    sprite.RegionRect.Position.X!=CivilianRole(worker)*CivilianCellWidth||
                    sprite.Position.DistanceTo(resident.Center+Vector3.Up*(CivilianFigureHeight*.5f+.012f))>.0001f)
                    throw new InvalidOperationException("Civilian figure lost role, depth or surface anchor.");
            }
        }
    }
}
