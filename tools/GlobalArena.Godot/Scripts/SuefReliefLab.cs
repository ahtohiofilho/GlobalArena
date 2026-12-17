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
    private MultiMeshInstance3D _crowns=null!,_trunks=null!;
    private DirectionalLight3D _sun=null!;
    private Material _plainMaterial=null!,_texturedMaterial=null!;
    private CheckButton _textureToggle=null!,_treesToggle=null!,_shadowToggle=null!;
    private bool _textured=true,_trees=true,_shadows=false;
    private int _treeCount;
    private Label _status=null!;
    private OptionButton _patchChoice=null!,_angleChoice=null!;
    private CheckButton _relief=null!,_showGrid=null!;
    private OptionButton _styleChoice=null!,_amplitudeChoice=null!;
    private enum ReliefStyle { Faceted, Smooth, Terraced }
    private ReliefStyle _style=ReliefStyle.Smooth;
    private float _amplitude=1.8f;
    private sealed record Face(Vector3 A,Vector3 B,Vector3 C,Color Tint,Vector3 Normal,bool Water);
    private sealed record TreeSite(Vector3 Ground,float Scale,float Rotation);
    private StrategicCellId[] _focus=null!;
    private int _patch;
    private float _angle=45f;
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
            _sun=new DirectionalLight3D{RotationDegrees=new Vector3(-48,-35,0),LightEnergy=0.95f,ShadowEnabled=false};
            AddChild(_sun);
            _camera=new Camera3D{Projection=Camera3D.ProjectionType.Orthogonal,Current=true,Near=0.1f,Far=100f};
            AddChild(_camera);
            _plainMaterial=new StandardMaterial3D{VertexColorUseAsAlbedo=true,
                Roughness=1f,CullMode=BaseMaterial3D.CullModeEnum.Disabled};
            _texturedMaterial=new ShaderMaterial{Shader=GD.Load<Shader>("res://Shaders/SuefReliefSurface.gdshader")};
            _terrain=new MeshInstance3D{MaterialOverride=_plainMaterial};
            _crowns=new MultiMeshInstance3D{MaterialOverride=new StandardMaterial3D{AlbedoColor=new Color("#355b39"),Roughness=1f}};
            _trunks=new MultiMeshInstance3D{MaterialOverride=new StandardMaterial3D{AlbedoColor=new Color("#74523a"),Roughness=1f}};
            AddChild(_crowns);AddChild(_trunks);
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
        body.AddChild(new Label{Text="GLOBAL ARENA  /  VISUAL-03"});
        body.AddChild(new Label{Text="Read-only canonical terrain study"});
        _patchChoice=new OptionButton();
        foreach(var title in new[]{"Coast","Mountain","Forest"})_patchChoice.AddItem(title);
        body.AddChild(_patchChoice);
        _patchChoice.ItemSelected+=i=>{_patch=(int)i;Build();};
        _angleChoice=new OptionButton();
        foreach(var angle in new[]{45,55,65,90})_angleChoice.AddItem($"{angle}° above horizontal",angle);
        _angleChoice.Select(0);body.AddChild(_angleChoice);
        _angleChoice.ItemSelected+=i=>{_angle=_angleChoice.GetItemId((int)i);UpdateCamera();};
        _relief=new CheckButton{Text="Procedural relief",ButtonPressed=true};body.AddChild(_relief);
        _relief.Toggled+=enabled=>{_raised=enabled;Build();};
        _showGrid=new CheckButton{Text="Canonical tile edges",ButtonPressed=false};body.AddChild(_showGrid);_grid.Visible=false;
        _showGrid.Toggled+=enabled=>_grid.Visible=enabled;
        _styleChoice=new OptionButton();
        foreach(var style in Enum.GetValues<ReliefStyle>())_styleChoice.AddItem(style.ToString(),(int)style);
        _styleChoice.Select((int)_style);body.AddChild(_styleChoice);
        _styleChoice.ItemSelected+=i=>{_style=(ReliefStyle)i;Build();};
        _amplitudeChoice=new OptionButton();
        foreach(var value in new[]{"Relief ×1.0","Relief ×1.8","Relief ×2.5"})_amplitudeChoice.AddItem(value);
        _amplitudeChoice.Select(1);body.AddChild(_amplitudeChoice);
        _amplitudeChoice.ItemSelected+=i=>{_amplitude=i==0?1f:i==1?1.8f:2.5f;Build();};
        _textureToggle=new CheckButton{Text="Surface grain + water",ButtonPressed=_textured};body.AddChild(_textureToggle);
        _textureToggle.Toggled+=enabled=>{_textured=enabled;ApplyDecoration();};
        _treesToggle=new CheckButton{Text="Forest miniatures",ButtonPressed=_trees};body.AddChild(_treesToggle);
        _treesToggle.Toggled+=enabled=>{_trees=enabled;ApplyDecoration();};
        _shadowToggle=new CheckButton{Text="Cast shadows",ButtonPressed=_shadows};body.AddChild(_shadowToggle);
        _shadowToggle.Toggled+=enabled=>{_shadows=enabled;ApplyDecoration();};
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
            return new(v.Dot(east)/width,_raised?height*_amplitude:0f,-v.Dot(north)/width);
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
        var faces=new List<Face>();
        var normals=new Dictionary<Vector3,Vector3>();
        bool smooth=_raised&&_style==ReliefStyle.Smooth;
        bool water=false;
        var treeSites=new List<TreeSite>();
        void Triangle(Vector3 a,Vector3 b,Vector3 c,Color tint)
        {
            var weighted=(c-a).Cross(b-a);
            if(weighted.Y<0){(b,c)=(c,b);weighted=-weighted;}
            if(weighted.LengthSquared()<1e-12f)throw new InvalidOperationException("Degenerate relief face.");
            faces.Add(new(a,b,c,tint,weighted.Normalized(),water));
            if(smooth)foreach(var v in new[]{a,b,c})
                normals[v]=normals.GetValueOrDefault(v)+weighted;
        }
        Vector3 Ring(Vector3 top,Vector3 border,float radius,float heightFraction)
        {
            var v=top.Lerp(border,radius);
            v.Y=Mathf.Lerp(top.Y,border.Y,heightFraction);
            return v;
        }
        _triangles=0;
        foreach(var id in ids.OrderBy(id=>id.Value))
        {
            var cell=geometry.GetCell(id);
            var terrain=surface.TerrainAt(id);
            water=terrain==SuefTerrainKind.OpenWater;
            bool forest=terrain is SuefTerrainKind.ForestPlain or SuefTerrainKind.ForestHill;
            var top=Place(cell.Center,Height(terrain));
            var boundary=cell.BoundaryVertexIds;
            for(int i=0;i<boundary.Count;i++)
            {
                var a=boundary[i];var b=boundary[(i+1)%boundary.Count];
                var p=vertices[a];var q=vertices[b];
                var tint=Tint(terrain);
                if(!_raised||_style==ReliefStyle.Faceted||Height(terrain)==0f)
                    Triangle(top,p,q,tint);
                else
                {
                    // Continuous shared outer edge. Internal rings are only
                    // render geometry; no new tile, collision or gameplay.
                    // Smooth: rounded profile with area-weighted normals.
                    // Terrace: broad top, steep bevel and outer apron.
                    float r1=smooth?0.45f:0.62f,r2=smooth?0.78f:0.79f;
                    float h1=smooth?0.42525f:0.06f,h2=smooth?0.876096f:0.82f;
                    var p1=Ring(top,p,r1,h1);var q1=Ring(top,q,r1,h1);
                    var p2=Ring(top,p,r2,h2);var q2=Ring(top,q,r2,h2);
                    Triangle(top,p1,q1,tint);
                    Triangle(p1,p2,q2,tint);Triangle(p1,q2,q1,tint);
                    Triangle(p2,p,q,tint);Triangle(p2,q,q2,tint);
                }
                // Three small silhouettes per forest tile; leave the
                // central area free for future units. Base is interpolated
                // on the actual rendered triangle, not an arbitrary Y.
                if(forest && i%2==0)
                {
                    var baseA=(!_raised||_style==ReliefStyle.Faceted)?top.Lerp(p,0.74f):
                        Ring(top,p,smooth?0.78f:0.79f,smooth?0.876096f:0.82f);
                    var baseB=(!_raised||_style==ReliefStyle.Faceted)?top.Lerp(q,0.74f):
                        Ring(top,q,smooth?0.78f:0.79f,smooth?0.876096f:0.82f);
                    var variation=(float)((id.Value*31UL+(ulong)i*17UL)%97UL)/96f;
                    treeSites.Add(new(baseA.Lerp(baseB,0.32f+0.36f*variation),0.78f+0.44f*variation,Mathf.Tau*variation));
                }
                if(edges.Add(a.Value<b.Value?(a,b):(b,a)))
                {
                    grid.AddVertex(vertices[a]+Vector3.Up*0.008f);
                    grid.AddVertex(vertices[b]+Vector3.Up*0.008f);
                }
            }
        }
        foreach(var f in faces)
            foreach(var v in new[]{f.A,f.B,f.C})
            {
                triangles.SetNormal(smooth?normals[v].Normalized():f.Normal);
                triangles.SetColor(f.Tint);triangles.SetUV(new Vector2(f.Water?1f:0f,0));triangles.AddVertex(v);
            }
        _triangles=faces.Count;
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
        BuildTrees(treeSites);
        ApplyDecoration();
        _size=Math.Max(9.5f,vertices.Values.Max(v=>new Vector2(v.X,v.Z).Length())*1.85f);
        UpdateCamera();
        if(_terrain.Mesh.GetSurfaceCount()!=1 || _triangles<3*_tiles)
            throw new InvalidOperationException("Incomplete tactical relief geometry.");
    }

    private void BuildTrees(IReadOnlyList<TreeSite> sites)
    {
        // Two instanced meshes for all trees, independent of tile count.
        // No collision shapes, unit behavior or individual scene nodes.
        MultiMesh Instances(Mesh mesh,float offset)
        {
            var mm=new MultiMesh{TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,Mesh=mesh,InstanceCount=sites.Count};
            for(int i=0;i<sites.Count;i++)
            {
                var s=sites[i];
                var basis=new Basis(Vector3.Up,s.Rotation).Scaled(Vector3.One*s.Scale);
                mm.SetInstanceTransform(i,new Transform3D(basis,s.Ground+Vector3.Up*(offset*s.Scale)));
            }
            return mm;
        }
        _treeCount=sites.Count;
        _trunks.Multimesh=Instances(new CylinderMesh{TopRadius=0.023f,BottomRadius=0.03f,Height=0.13f,RadialSegments=5,Rings=0},0.065f);
        _crowns.Multimesh=Instances(new CylinderMesh{TopRadius=0f,BottomRadius=0.12f,Height=0.32f,RadialSegments=6,Rings=0},0.25f);
    }

    private void ApplyDecoration()
    {
        _terrain.MaterialOverride=_textured?_texturedMaterial:_plainMaterial;
        _trunks.Visible=_crowns.Visible=_trees;
        _sun.ShadowEnabled=_shadows;
    }

    private void UpdateCamera()
    {
        float radians=Mathf.DegToRad(_angle);
        _camera.Size=_size;
        _camera.Position=new Vector3(0,24f*Mathf.Sin(radians),24f*Mathf.Cos(radians));
        _camera.LookAt(Vector3.Zero,_angle==90f?Vector3.Forward:Vector3.Up);
        _status.Text=$"G48 | focus {_focus[_patch].Value}\n{_tiles} tiles / {_triangles} triangles\n{_treeCount} forest miniatures available\n{_angle:0}° | {(_raised?_style.ToString():"flat")} ×{_amplitude:0.0}";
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
            _angle=45;_angleChoice.Select(0);_raised=true;_relief.SetPressedNoSignal(true);
            _amplitude=1.8f;_amplitudeChoice.Select(1);
            _style=ReliefStyle.Smooth;_styleChoice.Select(1);
            _showGrid.SetPressedNoSignal(false);_grid.Visible=false;
            void Layers(bool texture,bool trees,bool shadows)
            {
                _textured=texture;_trees=trees;_shadows=shadows;
                _textureToggle.SetPressedNoSignal(texture);_treesToggle.SetPressedNoSignal(trees);_shadowToggle.SetPressedNoSignal(shadows);
                ApplyDecoration();
            }
            _patch=2;_patchChoice.Select(2);Build();
            if(_treeCount==0)throw new InvalidOperationException("Forest control has no visual trees.");
            Layers(false,false,false);await Frame("forest_01_control");
            Layers(true,false,false);await Frame("forest_02_surface");
            Layers(true,true,false);await Frame("forest_03_trees");
            Layers(true,true,true);await Frame("forest_04_shadows");
            _angle=55;_angleChoice.Select(1);UpdateCamera();await Frame("forest_05_angle55");
            _angle=45;_angleChoice.Select(0);_patch=0;_patchChoice.Select(0);Build();
            Layers(false,false,false);await Frame("coast_01_control");
            Layers(true,true,false);await Frame("coast_02_surface");
            Layers(true,true,true);await Frame("coast_03_shadows");
            _patch=1;_patchChoice.Select(1);_style=ReliefStyle.Terraced;_styleChoice.Select(2);Build();
            Layers(true,true,false);await Frame("mountain_terraced");
            _style=ReliefStyle.Smooth;_styleChoice.Select(1);Build();await Frame("mountain_smooth");
            GD.Print("GA_SUEF_RELIEF_PASS canonical=true layers=texture,water,trees,shadows frames=10");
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
