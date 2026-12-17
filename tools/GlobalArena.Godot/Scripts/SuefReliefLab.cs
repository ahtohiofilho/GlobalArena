using Godot;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

/// <summary>Read-only visual laboratory. Canonical G48 terrain and incidence,
/// renderer-only heights; never create a player session or write a save.</summary>
public partial class SuefReliefLab : Node3D
{
    private SuefPreparedWorldGeography _geography=null!;
    private Camera3D _camera=null!;
    private MeshInstance3D _terrain=null!,_grid=null!,_rivers=null!;
    private Label _status=null!;
    private OptionButton _patchChoice=null!,_angleChoice=null!;
    private CheckButton _relief=null!,_showGrid=null!;
    private StrategicCellId[] _focus=null!;
    private int _patch;
    private float _angle=55f;
    private float _size=16f;
    private bool _raised=true;
    private int _tiles,_triangles;
    private const int Rings=5;

    public override void _Ready()
    {
        try
        {
            var options=SuefExperimentalStartup.Candidate(20261013UL,48,2).World;
            _geography=SuefNewGame.Prepare(options);
            var topology=_geography.Surface.Source.World.PhysicalTopology;
            var surface=_geography.Surface;
            bool Land(StrategicCellId id)=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land;
            var coast=topology.Cells.First(c=>Land(c.Id)&&c.AdjacentCellIds.Any(n=>surface.TerrainAt(n)==SuefTerrainKind.OpenWater));
            var mountain=topology.Cells.FirstOrDefault(c=>surface.TerrainAt(c.Id) is SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain)??coast;
            var forest=topology.Cells.FirstOrDefault(c=>surface.TerrainAt(c.Id) is SuefTerrainKind.ForestHill or SuefTerrainKind.ForestPlain)??coast;
            _focus=new[]{coast.Id,mountain.Id,forest.Id};

            var environment=new global::Godot.Environment {BackgroundMode=global::Godot.Environment.BGMode.Color,
                BackgroundColor=new Color("#26343b"),AmbientLightSource=global::Godot.Environment.AmbientSource.Color,
                AmbientLightColor=new Color("#e6edf3"),AmbientLightEnergy=0.65f};
            AddChild(new WorldEnvironment{Environment=environment});
            var sun=new DirectionalLight3D{RotationDegrees=new Vector3(-48,-35,0),LightEnergy=0.95f,ShadowEnabled=false};
            AddChild(sun);
            _camera=new Camera3D{Projection=Camera3D.ProjectionType.Orthogonal,Current=true,Near=0.1f,Far=100f};
            AddChild(_camera);
            _terrain=new MeshInstance3D{MaterialOverride=new StandardMaterial3D{VertexColorUseAsAlbedo=true,
                Roughness=1f,CullMode=BaseMaterial3D.CullModeEnum.Disabled}};
            _grid=new MeshInstance3D{MaterialOverride=LineMaterial(new Color("#46544d"))};
            _rivers=new MeshInstance3D{MaterialOverride=LineMaterial(new Color("#5db2d0"))};
            AddChild(_terrain);AddChild(_grid);AddChild(_rivers);
            ComposeControls();
            Build();
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_RELIEF_CAPTURE_DIR") is {Length:>0} capture)
                Callable.From(()=>Capture(capture)).CallDeferred();
        }
        catch(Exception e){Fail(e);}
    }

    private static StandardMaterial3D LineMaterial(Color color)=>new()
    {
        AlbedoColor=color,ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode=BaseMaterial3D.CullModeEnum.Disabled
    };
    private void ComposeControls()
    {
        var layer=new CanvasLayer();AddChild(layer);
        var panel=new PanelContainer{Position=new Vector2(14,14)};layer.AddChild(panel);
        var body=new VBoxContainer();panel.AddChild(body);
        body.AddChild(new Label{Text="GLOBAL ARENA  /  VISUAL-01"});
        body.AddChild(new Label{Text="Read-only canonical terrain study"});
        _patchChoice=new OptionButton();
        foreach(var title in new[]{"Coast","Mountain","Forest"})_patchChoice.AddItem(title);
        body.AddChild(_patchChoice);
        _patchChoice.ItemSelected+=i=>{_patch=(int)i;Build();};
        _angleChoice=new OptionButton();
        foreach(var angle in new[]{45,55,65,90})_angleChoice.AddItem($"{angle}° above horizontal",angle);
        _angleChoice.Select(1);body.AddChild(_angleChoice);
        _angleChoice.ItemSelected+=i=>{_angle=_angleChoice.GetItemId((int)i);UpdateCamera();};
        _relief=new CheckButton{Text="Procedural relief",ButtonPressed=true};body.AddChild(_relief);
        _relief.Toggled+=enabled=>{_raised=enabled;Build();};
        _showGrid=new CheckButton{Text="Canonical tile edges",ButtonPressed=true};body.AddChild(_showGrid);
        _showGrid.Toggled+=enabled=>_grid.Visible=enabled;
        _status=new Label();body.AddChild(_status);
    }

    private static Vector3 V(SphericalPoint3 p)=>new((float)p.X,(float)p.Y,(float)p.Z);
    // A visual class height in units of one local tile diameter, not a new
    // elevation classifier or a change in traversability.
    private static float Height(SuefTerrainKind terrain)=>terrain switch
    {
        SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater=>0f,
        SuefTerrainKind.Wetland=>0.06f,
        SuefTerrainKind.AridPlain or SuefTerrainKind.GrasslandPlain or SuefTerrainKind.ForestPlain or SuefTerrainKind.FrozenPlain=>0.12f,
        SuefTerrainKind.AridHill or SuefTerrainKind.GrasslandHill or SuefTerrainKind.ForestHill or SuefTerrainKind.FrozenHill=>0.38f,
        SuefTerrainKind.AridHighland or SuefTerrainKind.VegetatedHighland or SuefTerrainKind.FrozenHighland=>0.62f,
        SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain=>1.0f,
        _=>0.12f
    };
    private static Color Tint(SuefTerrainKind terrain)=>new(terrain switch
    {
        SuefTerrainKind.AridPlain=>"#d5b476",SuefTerrainKind.GrasslandPlain=>"#b6cf83",
        SuefTerrainKind.ForestPlain=>"#4a9563",SuefTerrainKind.FrozenPlain=>"#e0e9dd",
        SuefTerrainKind.AridHill=>"#b78a48",SuefTerrainKind.GrasslandHill=>"#8c9e5a",
        SuefTerrainKind.ForestHill=>"#286042",SuefTerrainKind.FrozenHill=>"#bfcac8",
        SuefTerrainKind.AridHighland=>"#9d714e",SuefTerrainKind.VegetatedHighland=>"#6e7950",
        SuefTerrainKind.FrozenHighland=>"#9fadb5",SuefTerrainKind.RockyMountain=>"#71696a",
        SuefTerrainKind.FrozenMountain=>"#f4f4fa",SuefTerrainKind.Wetland=>"#638d82",
        SuefTerrainKind.OpenWater=>"#487ca7",SuefTerrainKind.FrozenWater=>"#badfeb",
        _=>"#899199"
    });

    private void Build()
    {
        var surface=_geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        var geometry=_geography.PhysicalGeometry;
        var focus=_focus[_patch];
        var ids=new HashSet<StrategicCellId>{focus};
        var frontier=new[]{focus};
        for(int ring=0;ring<Rings;ring++)
            frontier=frontier.SelectMany(id=>topology.Cells[checked((int)id.Value-1)].AdjacentCellIds)
                .Where(ids.Add).ToArray();
        var center=V(geometry.GetCell(focus).Center).Normalized();
        var north=(Vector3.Back-center*Vector3.Back.Dot(center)).Normalized();
        if(north.LengthSquared()<0.01f)north=(Vector3.Up-center*Vector3.Up.Dot(center)).Normalized();
        var east=north.Cross(center).Normalized();
        float width=topology.Cells[checked((int)focus.Value-1)].AdjacentCellIds
            .Select(id=>V(geometry.GetCell(id).Center).DistanceTo(center)).Average();
        Vector3 Place(SphericalPoint3 point,float height)
        {
            var v=V(point);
            return new(v.Dot(east)/width,_raised?height:0f,-v.Dot(north)/width);
        }
        var vertices=new Dictionary<StrategicVertexId,Vector3>();
        foreach(var id in ids.SelectMany(id=>geometry.GetCell(id).BoundaryVertexIds).Distinct())
        {
            // Exactly one position for every canonical shared vertex.
            // All incident cells, including beyond the patch, determine the
            // height. Any water incidence keeps the common shoreline at zero.
            var adjacent=topology.Vertices[checked((int)id.Value-1)].IncidentCellIds;
            var heights=adjacent.Select(t=>Height(surface.TerrainAt(t))).ToArray();
            float height=heights.Any(h=>h==0f)?0f:heights.Average();
            vertices.Add(id,Place(geometry.GetVertex(id).Position,height));
        }
        var triangles=new SurfaceTool();triangles.Begin(Mesh.PrimitiveType.Triangles);
        var grid=new SurfaceTool();grid.Begin(Mesh.PrimitiveType.Lines);
        var edges=new HashSet<(StrategicVertexId,StrategicVertexId)>();
        _triangles=0;
        foreach(var id in ids.OrderBy(id=>id.Value))
        {
            var cell=geometry.GetCell(id);
            var terrain=surface.TerrainAt(id);
            var top=Place(cell.Center,Height(terrain));
            var boundary=cell.BoundaryVertexIds;
            for(int i=0;i<boundary.Count;i++)
            {
                var a=boundary[i];var b=boundary[(i+1)%boundary.Count];
                var p=vertices[a];var q=vertices[b];
                // Godot front faces use clockwise winding. Explicit upward
                // normals also keep lighting independent of polygon order.
                var normal=(q-top).Cross(p-top).Normalized();
                if(normal.Y<0){(p,q)=(q,p);normal=-normal;}
                foreach(var v in new[]{top,p,q})
                {triangles.SetNormal(normal);triangles.SetColor(Tint(terrain));triangles.AddVertex(v);}
                _triangles++;
                if(edges.Add(a.Value<b.Value?(a,b):(b,a)))
                {
                    grid.AddVertex(vertices[a]+Vector3.Up*0.008f);
                    grid.AddVertex(vertices[b]+Vector3.Up*0.008f);
                }
            }
        }
        _terrain.Mesh=triangles.Commit();_grid.Mesh=grid.Commit();
        var riverLines=new SurfaceTool();riverLines.Begin(Mesh.PrimitiveType.Lines);
        int riverCount=0;
        foreach(var river in surface.MaterializedRivers(1_000_000L))
            if(vertices.TryGetValue(river.Residual.From,out var a)&&vertices.TryGetValue(river.Residual.To,out var b))
            {
                riverLines.AddVertex(a+Vector3.Up*0.018f);riverLines.AddVertex(b+Vector3.Up*0.018f);riverCount++;
            }
        _rivers.Mesh=riverCount>0?riverLines.Commit():null;
        _tiles=ids.Count;
        _size=Math.Max(14f,vertices.Values.Max(v=>new Vector2(v.X,v.Z).Length())*2.8f);
        UpdateCamera();
        if(_terrain.Mesh.GetSurfaceCount()!=1 || _triangles<3*_tiles)
            throw new InvalidOperationException("Incomplete tactical relief geometry.");
    }

    private void UpdateCamera()
    {
        float radians=Mathf.DegToRad(_angle);
        _camera.Size=_size;
        _camera.Position=new Vector3(0,24f*Mathf.Sin(radians),24f*Mathf.Cos(radians));
        _camera.LookAt(Vector3.Zero,_angle==90f?Vector3.Forward:Vector3.Up);
        _status.Text=$"G48 | focus {_focus[_patch].Value}\n{_tiles} tiles / {_triangles} triangles\n{_angle:0}° | {(_raised?"relief":"flat")}";
    }

    private async void Capture(string path)
    {
        try
        {
            System.IO.Directory.CreateDirectory(path);
            async System.Threading.Tasks.Task Frame(string name)
            {
                for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                var image=GetViewport().GetTexture().GetImage();
                if(image.IsEmpty()||image.SavePng(System.IO.Path.Combine(path,name+".png"))!=Error.Ok)
                    throw new InvalidOperationException("Could not capture "+name);
            }
            // Same exact terrain and framing across the first comparisons.
            _patch=1;_patchChoice.Select(1);
            _angle=90;_angleChoice.Select(3);_raised=false;_relief.SetPressedNoSignal(false);Build();await Frame("01_flat_90");
            _angle=55;_angleChoice.Select(1);UpdateCamera();await Frame("02_flat_55");
            _raised=true;_relief.SetPressedNoSignal(true);Build();
            foreach(var angle in new[]{45,55,65})
            {
                _angle=angle;_angleChoice.Select(angle==45?0:angle==55?1:2);UpdateCamera();
                await Frame($"03_relief_{angle}");
            }
            _angle=55;_angleChoice.Select(1);_patch=0;_patchChoice.Select(0);Build();await Frame("04_coast_55");
            _patch=2;_patchChoice.Select(2);Build();await Frame("05_forest_55");
            GD.Print("GA_SUEF_RELIEF_PASS canonical=true modes=flat,relief angles=45,55,65,90 patches=3 frames=7");
            GetTree().Quit();
        }
        catch(Exception e){Fail(e);}
    }

    private void Fail(Exception e)
    {
        GD.PushError("GA_SUEF_RELIEF_FAIL "+e);
        GetTree().Quit(1);
    }
}
