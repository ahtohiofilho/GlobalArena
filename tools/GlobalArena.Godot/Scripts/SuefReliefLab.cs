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
    private MultiMeshInstance3D _crowns=null!,_broadleaf=null!,_trunks=null!;
    private CheckButton _blendToggle=null!,_variedToggle=null!;
    private Button _benchmark=null!;
    private bool _blend=true,_varied=true,_measuring;
    private double _buildMs;
    private DirectionalLight3D _sun=null!;
    private Material _plainMaterial=null!,_texturedMaterial=null!;
    private CheckButton _textureToggle=null!,_treesToggle=null!,_shadowToggle=null!;
    private bool _textured=true,_trees=true,_shadows=false;
    private int _treeCount;
    private MeshInstance3D _roads=null!,_regionBoundary=null!,_hoverOutline=null!,_selectedOutline=null!;
    private CheckButton _infrastructureToggle=null!;
    private Label _selectionReadout=null!;
    private bool _infrastructure=true;
    private StrategicCellId? _hovered,_selected;
    private Vector2? _press;
    private IReadOnlyList<Face> _pickFaces=Array.Empty<Face>();
    private readonly Dictionary<StrategicCellId,Vector3[]> _outlines=new();
    private int _roadLinks,_boundaryLinks;
    private Node3D _unitLayer=null!;
    private OptionButton _unitModeChoice=null!,_unitScaleChoice=null!;
    private enum UnitMode { Hidden, Tokens, Sprites }
    private UnitMode _unitMode=UnitMode.Sprites;
    private float _unitScale=1f;
    private sealed record UnitFixture(string Kind,StrategicCellId Tile,Vector3 Anchor,int Count,Sprite3D Sprite,Label3D Badge);
    private readonly List<UnitFixture> _fixtures=new();
    private readonly Dictionary<string,Texture2D> _unitTextures=new();
    private Label _status=null!;
    private OptionButton _patchChoice=null!,_angleChoice=null!;
    private CheckButton _relief=null!,_showGrid=null!;
    private OptionButton _styleChoice=null!,_amplitudeChoice=null!;
    private enum ReliefStyle { Faceted, Smooth, Terraced }
    private ReliefStyle _style=ReliefStyle.Smooth;
    private float _amplitude=1.8f;
    private sealed record Face(Vector3 A,Vector3 B,Vector3 C,Color Tint,Vector3 Normal,bool Water,StrategicCellId Tile);
    private sealed record TreeSite(Vector3 Ground,float Scale,float Rotation,bool Broadleaf,Color Tint);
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
            var foliage=new StandardMaterial3D{VertexColorUseAsAlbedo=true,Roughness=1f};
            _crowns=new MultiMeshInstance3D{MaterialOverride=foliage};
            _broadleaf=new MultiMeshInstance3D{MaterialOverride=foliage};
            _trunks=new MultiMeshInstance3D{MaterialOverride=new StandardMaterial3D{AlbedoColor=new Color("#74523a"),Roughness=1f}};
            AddChild(_crowns);AddChild(_broadleaf);AddChild(_trunks);
            _unitLayer=new Node3D();AddChild(_unitLayer);
            foreach(var name in new[]{"infantry","armor","naval","air","token"})
                _unitTextures.Add(name,GD.Load<Texture2D>($"res://Art/ReliefLab/{name}.svg")??throw new InvalidOperationException("Missing test sprite "+name));
            _grid=new MeshInstance3D{MaterialOverride=LineMaterial(new Color("#46544d"))};
            _rivers=new MeshInstance3D{MaterialOverride=LineMaterial(new Color("#5db2d0"))};
            AddChild(_terrain);AddChild(_grid);AddChild(_rivers);
            _roads=new MeshInstance3D{MaterialOverride=LineMaterial(new Color("#d5b17a"))};
            _regionBoundary=new MeshInstance3D{MaterialOverride=LineMaterial(new Color("#b56a5e"))};
            _hoverOutline=new MeshInstance3D{MaterialOverride=LineMaterial(Colors.White)};
            _selectedOutline=new MeshInstance3D{MaterialOverride=LineMaterial(new Color("#ffcd63"))};
            AddChild(_roads);AddChild(_regionBoundary);AddChild(_hoverOutline);AddChild(_selectedOutline);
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
        body.AddChild(new Label{Text="GLOBAL ARENA  /  VISUAL-06"});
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
        _unitModeChoice=new OptionButton();
        foreach(var mode in Enum.GetValues<UnitMode>())_unitModeChoice.AddItem("Units: "+mode,(int)mode);
        _unitModeChoice.Select((int)_unitMode);body.AddChild(_unitModeChoice);
        _unitModeChoice.ItemSelected+=i=>{_unitMode=(UnitMode)i;UpdateUnitPresentation();};
        _unitScaleChoice=new OptionButton();
        foreach(var size in new[]{"Unit size ×0.8","Unit size ×1.0","Unit size ×1.3"})_unitScaleChoice.AddItem(size);
        _unitScaleChoice.Select(1);body.AddChild(_unitScaleChoice);
        _unitScaleChoice.ItemSelected+=i=>{_unitScale=i==0?0.8f:i==1?1f:1.3f;UpdateUnitPresentation();};
        _infrastructureToggle=new CheckButton{Text="Road / board-boundary samples",ButtonPressed=_infrastructure};body.AddChild(_infrastructureToggle);
        _infrastructureToggle.Toggled+=enabled=>{_infrastructure=enabled;ApplyDecoration();};
        body.AddChild(new Label{Text="Illustrative assets — no orders"});
        body.AddChild(new Label{Text="Hover / click terrain to inspect"});
        _selectionReadout=new Label{Text="Selected: none"};body.AddChild(_selectionReadout);
        _blendToggle=new CheckButton{Text="Organic terrain transitions",ButtonPressed=_blend};body.AddChild(_blendToggle);
        _blendToggle.Toggled+=enabled=>{_blend=enabled;Build();};
        _variedToggle=new CheckButton{Text="Mixed forest silhouettes",ButtonPressed=_varied};body.AddChild(_variedToggle);
        _variedToggle.Toggled+=enabled=>{_varied=enabled;Build();};
        _benchmark=new Button{Text="Measure local scene"};body.AddChild(_benchmark);
        _benchmark.Pressed+=async()=>{try{await Measure("manual");}catch(Exception e){GD.PushError("Relief measurement: "+e);}};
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
        var watch=System.Diagnostics.Stopwatch.StartNew();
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
        var edgeTints=new Dictionary<(StrategicVertexId Vertex,bool Water),Color>();
        bool Aquatic(SuefTerrainKind t)=>t is SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater;
        foreach(var id in ids.SelectMany(id=>geometry.GetCell(id).BoundaryVertexIds).Distinct())
        {
            // Exactly one position for every canonical shared vertex.
            // All incident cells, including beyond the patch, determine the
            // height. Any water incidence keeps the common shoreline at zero.
            var adjacent=topology.Vertices[checked((int)id.Value-1)].IncidentCellIds;
            var heights=adjacent.Select(t=>Height(surface.TerrainAt(t))).ToArray();
            float height=heights.Any(h=>h==0f)?0f:heights.Average();
            vertices.Add(id,Place(geometry.GetVertex(id).Position,height));
            if(_blend)
                foreach(var group in adjacent.Select(t=>surface.TerrainAt(t)).GroupBy(Aquatic))
                {
                    var colors=group.Select(Tint).ToArray();
                    edgeTints.Add((id,group.Key),new Color(colors.Average(x=>x.R),colors.Average(x=>x.G),colors.Average(x=>x.B)));
                }
        }
        var triangles=new SurfaceTool();triangles.Begin(Mesh.PrimitiveType.Triangles);
        var grid=new SurfaceTool();grid.Begin(Mesh.PrimitiveType.Lines);
        var edges=new HashSet<(StrategicVertexId,StrategicVertexId)>();
        var faces=new List<Face>();
        _outlines.Clear();
        StrategicCellId currentTile=default;
        var roadHalves=new Dictionary<(StrategicCellId,StrategicVertexId,StrategicVertexId),Vector3[]>();
        var normals=new Dictionary<Vector3,Vector3>();
        var shades=new Dictionary<(StrategicCellId,Vector3),Color>();
        bool smooth=_raised&&_style==ReliefStyle.Smooth;
        bool water=false;
        var treeSites=new List<TreeSite>();
        var tileCenters=new Dictionary<StrategicCellId,Vector3>();
        void Triangle(Vector3 a,Vector3 b,Vector3 c,Color tint)
        {
            var weighted=(c-a).Cross(b-a);
            if(weighted.Y<0){(b,c)=(c,b);weighted=-weighted;}
            if(weighted.LengthSquared()<1e-12f)throw new InvalidOperationException("Degenerate relief face.");
            faces.Add(new(a,b,c,tint,weighted.Normalized(),water,currentTile));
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
            currentTile=id;
            var cell=geometry.GetCell(id);
            var terrain=surface.TerrainAt(id);
            water=terrain==SuefTerrainKind.OpenWater;
            bool forest=terrain is SuefTerrainKind.ForestPlain or SuefTerrainKind.ForestHill;
            var top=Place(cell.Center,Height(terrain));
            tileCenters.Add(id,top);
            var boundary=cell.BoundaryVertexIds;
            var baseTint=Tint(terrain);
            shades[(id,top)]=baseTint;
            _outlines[id]=boundary.Select(v=>vertices[v]).ToArray();
            for(int i=0;i<boundary.Count;i++)
            {
                var a=boundary[i];var b=boundary[(i+1)%boundary.Count];
                var p=vertices[a];var q=vertices[b];
                var tint=baseTint;
                // Same boundary color for incident tiles of the same
                // surface group. Coast remains sharp; centers retain the
                // canonical terrain palette. No geometric alteration.
                var tintA=_blend?edgeTints[(a,Aquatic(terrain))]:tint;
                var tintB=_blend?edgeTints[(b,Aquatic(terrain))]:tint;
                shades[(id,p)]=tintA;shades[(id,q)]=tintB;
                var ordered=a.Value<b.Value?(a,b):(b,a);
                var half=new List<Vector3>{top};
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
                    shades[(id,p1)]=tint.Lerp(tintA,0.10f);shades[(id,q1)]=tint.Lerp(tintB,0.10f);
                    shades[(id,p2)]=tint.Lerp(tintA,0.65f);shades[(id,q2)]=tint.Lerp(tintB,0.65f);
                    half.Add((p1+q1)*0.5f);half.Add((p2+q2)*0.5f);
                    Triangle(top,p1,q1,tint);
                    Triangle(p1,p2,q2,tint);Triangle(p1,q2,q1,tint);
                    Triangle(p2,p,q,tint);Triangle(p2,q,q2,tint);
                }
                half.Add((p+q)*0.5f);
                roadHalves.Add((id,ordered.Item1,ordered.Item2),half.ToArray());
                // Three small silhouettes per forest tile; leave the
                // central area free for future units. Base is interpolated
                // on the actual rendered triangle, not an arbitrary Y.
                var seed=(id.Value*31UL+(ulong)i*17UL)%97UL;
                if(forest && (_varied?seed%5UL<3UL:i%2==0))
                {
                    var baseA=(!_raised||_style==ReliefStyle.Faceted)?top.Lerp(p,0.74f):
                        Ring(top,p,smooth?0.78f:0.79f,smooth?0.876096f:0.82f);
                    var baseB=(!_raised||_style==ReliefStyle.Faceted)?top.Lerp(q,0.74f):
                        Ring(top,q,smooth?0.78f:0.79f,smooth?0.876096f:0.82f);
                    var variation=(float)seed/96f;
                    var foliage=_varied?new Color("#304d35").Lerp(new Color("#77945b"),variation):new Color("#355b39");
                    bool broadleaf=_varied&&seed%3UL!=0;
                    treeSites.Add(new(baseA.Lerp(baseB,_varied?0.18f+0.64f*variation:0.32f+0.36f*variation),
                        _varied?0.65f+0.60f*variation:0.78f+0.44f*variation,Mathf.Tau*variation,broadleaf,foliage));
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
                triangles.SetColor(_blend?shades[(f.Tile,v)]:f.Tint);triangles.SetUV(new Vector2(f.Water?1f:0f,0));triangles.AddVertex(v);
            }
        _triangles=faces.Count;_pickFaces=faces;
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
        BuildUnitFixtures(tileCenters);
        BuildInfrastructure(tileCenters,vertices,roadHalves);
        if(_selected.HasValue&&!_outlines.ContainsKey(_selected.Value))_selected=null;
        _hovered=null;_press=null;RefreshOutlines();
        ApplyDecoration();
        _size=Math.Max(9.5f,vertices.Values.Max(v=>new Vector2(v.X,v.Z).Length())*1.85f);
        UpdateCamera();
        if(_terrain.Mesh.GetSurfaceCount()!=1 || _triangles<3*_tiles)
            throw new InvalidOperationException("Incomplete tactical relief geometry.");
        _buildMs=watch.Elapsed.TotalMilliseconds;
    }

    private void BuildTrees(IReadOnlyList<TreeSite> sites)
    {
        // Three instanced batches; no individual tree nodes.
        MultiMesh Instances(Mesh mesh,float offset,IReadOnlyList<TreeSite> rows,bool colors)
        {
            var mm=new MultiMesh{TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,UseColors=colors,Mesh=mesh,InstanceCount=rows.Count};
            for(int i=0;i<rows.Count;i++)
            {
                var s=rows[i];
                var basis=new Basis(Vector3.Up,s.Rotation).Scaled(Vector3.One*s.Scale);
                mm.SetInstanceTransform(i,new Transform3D(basis,s.Ground+Vector3.Up*(offset*s.Scale)));
                if(colors)mm.SetInstanceColor(i,s.Tint);
            }
            return mm;
        }
        _treeCount=sites.Count;
        _trunks.Multimesh=Instances(new CylinderMesh{TopRadius=0.023f,BottomRadius=0.03f,Height=0.13f,RadialSegments=5,Rings=0},0.065f,sites,false);
        _crowns.Multimesh=Instances(new CylinderMesh{TopRadius=0f,BottomRadius=0.12f,Height=0.32f,RadialSegments=6,Rings=0},0.25f,sites.Where(s=>!s.Broadleaf).ToArray(),true);
        _broadleaf.Multimesh=Instances(new SphereMesh{Radius=0.14f,Height=0.28f,RadialSegments=7,Rings=3},0.22f,sites.Where(s=>s.Broadleaf).ToArray(),true);
    }

    private void ApplyDecoration()
    {
        _terrain.MaterialOverride=_textured?_texturedMaterial:_plainMaterial;
        _trunks.Visible=_crowns.Visible=_broadleaf.Visible=_trees;
        _sun.ShadowEnabled=_shadows;
        _roads.Visible=_regionBoundary.Visible=_infrastructure;
    }

    private void BuildUnitFixtures(IReadOnlyDictionary<StrategicCellId,Vector3> centers)
    {
        foreach(var child in _unitLayer.GetChildren()){_unitLayer.RemoveChild(child);child.QueueFree();}
        _fixtures.Clear();
        var surface=_geography.Surface;
        var land=centers.Keys.Where(id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land)
            .OrderBy(id=>centers[id].LengthSquared()).ThenBy(id=>id.Value).ToArray();
        var water=centers.Keys.Where(id=>surface.TerrainAt(id)==SuefTerrainKind.OpenWater)
            .OrderBy(id=>centers[id].LengthSquared()).ThenBy(id=>id.Value).ToArray();
        if(land.Length<3)throw new InvalidOperationException("Unit study requires three land anchors.");
        float Distance(StrategicCellId a,StrategicCellId b)
        {
            var d=centers[a]-centers[b];return new Vector2(d.X,d.Z).Length();
        }
        var infantry=land.FirstOrDefault(id=>surface.TerrainAt(id) is SuefTerrainKind.ForestPlain or SuefTerrainKind.ForestHill);
        if(!infantry.IsValid)infantry=land[0];
        var armor=land.FirstOrDefault(id=>Distance(id,infantry)>1.6f);
        if(!armor.IsValid)armor=land.First(id=>id!=infantry);
        var air=land.FirstOrDefault(id=>Distance(id,infantry)>1.4f && Distance(id,armor)>1.4f);
        if(!air.IsValid)air=land.First(id=>id!=infantry&&id!=armor);

        void Add(string kind,StrategicCellId tile,int count,float altitude)
        {
            // A single visual token per fixture/formation, not a unit
            // created in the kernel. The center is an actual mesh vertex.
            var sprite=new Sprite3D{Texture=_unitTextures[kind],Billboard=BaseMaterial3D.BillboardModeEnum.Enabled,
                PixelSize=0.006f,Shaded=false,Centered=true,NoDepthTest=false};
            var badge=new Label3D{Text=count>1?$"×{count}":"",Billboard=BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize=28,OutlineSize=8,PixelSize=0.004f,Modulate=new Color("#fff5d8"),NoDepthTest=false};
            _unitLayer.AddChild(sprite);_unitLayer.AddChild(badge);
            _fixtures.Add(new(kind,tile,centers[tile]+Vector3.Up*altitude,count,sprite,badge));
        }
        Add("infantry",infantry,1,0f);
        Add("armor",armor,3,0f);
        if(water.Length>0)Add("naval",water[0],1,0f);
        Add("air",air,1,0.85f);
        if(_fixtures.Any(f=>!centers.ContainsKey(f.Tile)))throw new InvalidOperationException("Invalid unit anchor.");
    }

    private void UpdateUnitPresentation()
    {
        if(_camera is null)return;
        _unitLayer.Visible=_unitMode!=UnitMode.Hidden;
        var up=_camera.GlobalTransform.Basis.Y.Normalized();
        var toward=_camera.GlobalTransform.Basis.Z.Normalized();
        float pixel=0.006f*_unitScale;
        foreach(var f in _fixtures)
        {
            f.Sprite.Texture=_unitTextures[_unitMode==UnitMode.Tokens?"token":f.Kind];
            f.Sprite.PixelSize=pixel;
            f.Sprite.Modulate=_unitMode==UnitMode.Tokens?new Color(f.Kind switch
            {
                "infantry"=>"#c8e0a0","armor"=>"#c8bf98","naval"=>"#99d9f8",_=>"#e4c5ff"
            }):Colors.White;
            // The artwork's foot is at row 112 of its 128-pixel canvas.
            // Offset in camera-up direction so it stays on the exact
            // ground anchor as the orthographic inclination changes.
            f.Sprite.Position=f.Anchor+up*(48f*pixel)+toward*0.012f;
            f.Badge.Position=f.Anchor+up*(118f*pixel)+toward*0.02f;
            f.Badge.Visible=f.Count>1;
        }
    }

    // Thin continuous ribbons are decorative only. The centerline follows
    // the actual mesh sector, including every bevel ring and shared edge.
    private static void Ribbon(SurfaceTool mesh,Vector3 a,Vector3 b,float width,float lift)
    {
        var lateral=new Vector3(b.Z-a.Z,0,a.X-b.X).Normalized()*width*0.5f;
        var offset=Vector3.Up*lift;
        var p=a-lateral+offset;var q=a+lateral+offset;var r=b-lateral+offset;var s=b+lateral+offset;
        foreach(var v in new[]{p,q,r,q,s,r})mesh.AddVertex(v);
    }

    private void BuildInfrastructure(IReadOnlyDictionary<StrategicCellId,Vector3> centers,
        IReadOnlyDictionary<StrategicVertexId,Vector3> vertices,
        IReadOnlyDictionary<(StrategicCellId,StrategicVertexId,StrategicVertexId),Vector3[]> halves)
    {
        var topology=_geography.Surface.Source.World.PhysicalTopology;
        var geometry=_geography.PhysicalGeometry;
        var surface=_geography.Surface;
        // A known canonical regional board is not a sovereignty claim.
        // Its overlap is visualized as one sample outline, not as ownership.
        var focus=_focus[_patch];
        var board=_geography.Boards.Where(p=>p.Value.Contains(focus))
            .OrderBy(p=>p.Key.Value).First().Value.ToHashSet();
        var road=new SurfaceTool();road.Begin(Mesh.PrimitiveType.Triangles);
        var border=new SurfaceTool();border.Begin(Mesh.PrimitiveType.Triangles);
        _roadLinks=0;_boundaryLinks=0;
        // Short connected land-only illustrative road between two mock
        // formations. If disconnected, retain a single adjacent land link.
        var start=_fixtures.First(f=>f.Kind=="infantry").Tile;
        var goal=_fixtures.First(f=>f.Kind=="armor").Tile;
        var previous=new Dictionary<StrategicCellId,StrategicCellId>{{start,start}};
        var queue=new Queue<StrategicCellId>();queue.Enqueue(start);
        while(queue.Count>0&&!previous.ContainsKey(goal))
        {
            var at=queue.Dequeue();
            foreach(var n in topology.Cells[checked((int)at.Value-1)].AdjacentCellIds.OrderBy(n=>n.Value))
                if(centers.ContainsKey(n)&&surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land&&previous.TryAdd(n,at))
                    queue.Enqueue(n);
        }
        if(!previous.ContainsKey(goal))goal=previous.Keys.FirstOrDefault(n=>n!=start);
        if(goal.IsValid&&previous.ContainsKey(goal))
            for(var at=goal;at!=start;at=previous[at])
            {
                var prior=previous[at];
                var shared=geometry.GetCell(at).BoundaryVertexIds.Intersect(geometry.GetCell(prior).BoundaryVertexIds)
                    .OrderBy(v=>v.Value).ToArray();
                if(shared.Length!=2)throw new InvalidOperationException("Road must use a canonical shared edge.");
                var from=halves[(prior,shared[0],shared[1])];
                var to=halves[(at,shared[0],shared[1])];
                if(from[^1]!=to[^1])throw new InvalidOperationException("Road crossing has a discontinuous midpoint.");
                foreach(var half in new[]{from,to})
                    for(int i=1;i<half.Length;i++)Ribbon(road,half[i-1],half[i],0.045f,0.028f);
                _roadLinks++;
            }
        foreach(var edgeId in centers.Keys.SelectMany(id=>topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds).Distinct().OrderBy(id=>id.Value))
        {
            var edge=topology.Edges[checked((int)edgeId.Value-1)];
            var cells=edge.IncidentCellIds;
            if(cells.Count!=2||!centers.ContainsKey(cells[0])||!centers.ContainsKey(cells[1])||
                board.Contains(cells[0])==board.Contains(cells[1]))continue;
            var shared=geometry.GetCell(cells[0]).BoundaryVertexIds.Intersect(geometry.GetCell(cells[1]).BoundaryVertexIds).ToArray();
            if(shared.Length!=2)throw new InvalidOperationException("Board edge must be canonical.");
            Ribbon(border,vertices[shared[0]],vertices[shared[1]],0.025f,0.044f);
            _boundaryLinks++;
        }
        _roads.Mesh=_roadLinks>0?road.Commit():null;
        _regionBoundary.Mesh=_boundaryLinks>0?border.Commit():null;
    }

    // Ray intersects the very same triangles submitted to the renderer.
    // Decorative units and vegetation do not replace the tile hit identity.
    // No physics server or independent flattened picking polygon.
    private StrategicCellId? Pick(Vector2 point)
    {
        var origin=_camera.ProjectRayOrigin(point);
        var direction=_camera.ProjectRayNormal(point);
        float best=float.PositiveInfinity;
        StrategicCellId? hit=null;
        foreach(var f in _pickFaces)
        {
            var edge1=f.B-f.A;var edge2=f.C-f.A;
            var p=direction.Cross(edge2);float det=edge1.Dot(p);
            if(Mathf.Abs(det)<1e-7f)continue;
            var t=origin-f.A;float u=t.Dot(p)/det;
            if(u<0f||u>1f)continue;
            var q=t.Cross(edge1);float v=direction.Dot(q)/det;
            if(v<0f||u+v>1f)continue;
            float distance=edge2.Dot(q)/det;
            if(distance>=0f&&distance<best){best=distance;hit=f.Tile;}
        }
        return hit;
    }

    private void RefreshOutlines()
    {
        Mesh? Outline(StrategicCellId? id,float lift)
        {
            if(!id.HasValue||!_outlines.TryGetValue(id.Value,out var points))return null;
            var tool=new SurfaceTool();tool.Begin(Mesh.PrimitiveType.Triangles);
            for(int i=0;i<points.Length;i++)Ribbon(tool,points[i],points[(i+1)%points.Length],0.025f,lift);
            return tool.Commit();
        }
        _hoverOutline.Mesh=Outline(_hovered,0.07f);
        _selectedOutline.Mesh=Outline(_selected,0.055f);
        _selectionReadout.Text=_selected is { } id?$"Tile {id.Value}: {_geography.Surface.TerrainAt(id)}":"Selected: none";
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if(_camera is null)return;
        if(input is InputEventMouseMotion motion)
        {
            if((motion.ButtonMask&MouseButtonMask.Left)==0)_press=null;
            var hit=Pick(motion.Position);
            if(hit!=_hovered){_hovered=hit;RefreshOutlines();}
        }
        else if(input is InputEventMouseButton button && button.ButtonIndex==MouseButton.Left)
        {
            if(button.Pressed)_press=button.Position;
            else
            {
                if(_press is { } p&&p.DistanceTo(button.Position)<=6f)
                {
                    _selected=Pick(button.Position);RefreshOutlines();
                }
                _press=null;
            }
        }
        else if(input is InputEventKey key&&key.Pressed&&key.Keycode==Key.Escape)
        {
            _hovered=null;_selected=null;_press=null;RefreshOutlines();
        }
    }

    private void UpdateCamera()
    {
        float radians=Mathf.DegToRad(_angle);
        _camera.Size=_size;
        _camera.Position=new Vector3(0,24f*Mathf.Sin(radians),24f*Mathf.Cos(radians));
        _camera.LookAt(Vector3.Zero,_angle==90f?Vector3.Forward:Vector3.Up);
        UpdateUnitPresentation();
        _hovered=null;_press=null;RefreshOutlines();
        _status.Text=$"G48 | focus {_focus[_patch].Value}\n{_tiles} tiles / {_triangles} triangles\n{_treeCount} forest miniatures available\n{_roadLinks} road / {_boundaryLinks} board links\n{_angle:0}° | {(_raised?_style.ToString():"flat")} ×{_amplitude:0.0}";
    }

    // Frame intervals include VSync, driver, CPU and scheduling.
    // Pick timing is CPU wall time, not a GPU timestamp.
    private async System.Threading.Tasks.Task Measure(string profile)
    {
        if(_measuring)return;
        _measuring=true;_benchmark.Disabled=true;
        try
        {
            var samples=new List<double>();
            for(int i=0;i<8;i++)await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            var timer=System.Diagnostics.Stopwatch.StartNew();
            double prior=0;
            for(int i=0;i<60;i++)
            {
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                double now=timer.Elapsed.TotalMilliseconds;
                samples.Add(now-prior);prior=now;
            }
            var rect=GetViewport().GetVisibleRect().Size;
            timer.Restart();int hits=0;
            for(int i=0;i<120;i++)
            {
                var point=new Vector2(rect.X*(0.30f+0.40f*(i%12)/11f),rect.Y*(0.25f+0.50f*(i/12)/9f));
                if(Pick(point).HasValue)hits++;
            }
            double pick=timer.Elapsed.TotalMilliseconds/120;
            samples.Sort();
            var message=FormattableString.Invariant($"GA_SUEF_RELIEF_METRIC profile={profile} tiles={_tiles} triangles={_triangles} trees={_treeCount} viewport={rect.X}x{rect.Y} build_ms={_buildMs:F2} frame_p50_ms={samples[29]:F2} frame_p95_ms={samples[56]:F2} pick_mean_ms={pick:F3} hits={hits}/120 shadows={_shadows}");
            GD.Print(message);
            _status.Text+=$"\nFrame p50 / p95: {samples[29]:F1} / {samples[56]:F1} ms\nPick mean: {pick:F3} ms";
        }
        finally{_measuring=false;_benchmark.Disabled=false;}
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
            _amplitude=1.8f;_amplitudeChoice.Select(1);_style=ReliefStyle.Smooth;_styleChoice.Select(1);
            _showGrid.SetPressedNoSignal(false);_grid.Visible=false;
            _unitMode=UnitMode.Sprites;_unitModeChoice.Select((int)_unitMode);
            _unitScale=1.3f;_unitScaleChoice.Select(2);
            void Organic(bool blend,bool varied)
            {
                _blend=blend;_varied=varied;
                _blendToggle.SetPressedNoSignal(blend);_variedToggle.SetPressedNoSignal(varied);
                Build();
            }
            _patch=2;_patchChoice.Select(2);
            Organic(false,false);await Frame("forest_01_control");await Measure("control");
            Organic(true,false);await Frame("forest_02_blended");
            Organic(true,true);await Frame("forest_03_organic");await Measure("organic");
            _angle=55;_angleChoice.Select(1);UpdateCamera();await Frame("forest_04_angle55");
            _angle=45;_angleChoice.Select(0);_patch=0;_patchChoice.Select(0);
            Organic(false,false);await Frame("coast_01_control");
            Organic(true,true);await Frame("coast_02_organic");
            _patch=1;_patchChoice.Select(1);_style=ReliefStyle.Terraced;_styleChoice.Select(2);
            Organic(false,false);await Frame("mountain_01_control");
            Organic(true,true);await Frame("mountain_02_organic");
            GD.Print("GA_SUEF_RELIEF_PASS canonical=true organic=true measurement=true frames=8");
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
