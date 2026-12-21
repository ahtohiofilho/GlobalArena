using Godot;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

// Detached physical relief only. No player session, sea surface, drainage,
// terrain classification, texture or save; never represent this as gameplay.
public partial class SuefFaultVisualLab : Node3D
{
    private StrategicTopology _topology=null!;
    private StrategicSphericalGeometry _geometry=null!;
    private SuefFaultBankRelief _plain=null!,_faulted=null!;
    private IReadOnlyList<SuefFaultWallGeometry.Wall> _walls=null!;
    private HashSet<StrategicCellId> _patch=null!;
    private MeshInstance3D _ground=null!,_wallMesh=null!,_waterMesh=null!;
    private bool _coastal;
    private long _sea;
    private IReadOnlySet<StrategicCellId>? _plainOcean,_faultOcean;
    private int _waterFaces;
    private Camera3D _camera=null!;
    private Label _status=null!;
    private CheckButton _enabled=null!;
    private Vector3 _focus,_east,_north;
    private float _width,_heightOrigin,_azimuth=35,_angle=45,_zoom=12;
    private int _groundFaces,_wallFaces;
    private const float HeightScale=1_000_000f;
    private static Vector3 V(SphericalPoint3 p)=>new((float)p.X,(float)p.Y,(float)p.Z);
    private static int I(ulong id)=>checked((int)id-1);

    public override void _Ready()
    {
        try
        {
            ulong seed=ulong.Parse(System.Environment.GetEnvironmentVariable("GA_SUEF_FAULT_SEED")??"987654321",
                System.Globalization.CultureInfo.InvariantCulture);
            string text=System.Environment.GetEnvironmentVariable("GA_SUEF_FAULT_MODEL")??"IslandChains";
            if(!Enum.TryParse<SuefPlanetMorphologyLab.Model>(text,out var model)||model.ToString()!=text)
                throw new ArgumentException("Select a named morphology model.");
            var watch=System.Diagnostics.Stopwatch.StartNew();
            _coastal=System.Environment.GetEnvironmentVariable("GA_SUEF_FAULT_COASTAL")=="1";
            SuefPhysicalReliefProjection shared;
            if(_coastal)
            {
                var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
                    geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
                var prepared=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},model);
                _topology=prepared.Surface.Source.World.PhysicalTopology;
                _geometry=prepared.PhysicalGeometry;shared=prepared.Surface.Source.SharedRelief!;
                _sea=prepared.Surface.Source.World.SeaLevelRaw;
                SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,prepared.Surface);
            }
            else
            {
                _topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48,0));
                IWorldGenerator generator=new DeterministicWorldGenerator();
                _geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
                    WorldGenerationVersion.Initial,_topology.Parameters)).StrategicSphericalGeometry;
                shared=SuefRegionalFaultLab.SampleParent(_topology,_geometry,seed,model);
            }
            _plain=SuefFaultBankRelief.FromProjection(_topology,shared,
                SuefRegionalFaultLab.Project(_topology,_geometry,shared,seed,false));
            _faulted=SuefFaultBankRelief.FromProjection(_topology,shared,
                SuefRegionalFaultLab.Project(_topology,_geometry,shared,seed,true));
            _walls=SuefFaultWallGeometry.Build(_topology,_geometry,_faulted);
            if(_walls.Count==0)throw new InvalidOperationException("No fault trace on this seed.");
            // Diagnostic focus, not a worldgen rule: choose strongest measured wall.
            if(_coastal)
            {
                _plainOcean=SuefFaultOceanContactLab.Read(_topology,_plain,_sea).Sampled.OceanTiles;
                _faultOcean=SuefFaultOceanContactLab.Read(_topology,_faulted,_sea).Sampled.OceanTiles;
            }
            bool SeaFacing(StrategicEdgeId id)
            {
                if(!_coastal)return true;
                var e=_topology.Edges[I(id.Value)];var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
                if(_faultOcean!.Contains(a)==_faultOcean.Contains(b))return false;
                var wet=_faulted.Bank(id,_faultOcean.Contains(a)?a:b);
                var dry=_faulted.Bank(id,_faultOcean.Contains(a)?b:a);
                return Enumerable.Range(0,5).Any(i=>wet.At(i)<_sea&&dry.At(i)>_sea);
            }
            var candidates=_faulted.SplitEdges.Where(SeaFacing).ToArray();
            if(candidates.Length==0)throw new InvalidOperationException("No matching fault in this seed; select another seed or dry mode.");
            var edgeId=candidates.OrderByDescending(id=>
            {
                var e=_topology.Edges[I(id.Value)];
                var a=_faulted.Bank(id,e.IncidentCellIds[0]);var b=_faulted.Bank(id,e.IncidentCellIds[1]);
                return Enumerable.Range(0,5).Max(i=>Math.Abs(a.At(i)-b.At(i)));
            }).ThenBy(id=>id.Value).First();
            var edge=_topology.Edges[I(edgeId.Value)];
            var focus=edge.IncidentCellIds[0];
            _patch=edge.IncidentCellIds.ToHashSet();
            var frontier=_patch.ToArray();
            for(int ring=0;ring<5;ring++)
                frontier=frontier.SelectMany(id=>_topology.Cells[I(id.Value)].AdjacentCellIds).Where(_patch.Add).ToArray();
            _focus=V(_geometry.GetCell(focus).Center);
            _north=(Vector3.Back-_focus*Vector3.Back.Dot(_focus)).Normalized();
            if(_north.LengthSquared()<0.01f)_north=(Vector3.Up-_focus*Vector3.Up.Dot(_focus)).Normalized();
            _east=_north.Cross(_focus).Normalized();
            _width=_topology.Cells[I(focus.Value)].AdjacentCellIds.Select(id=>V(_geometry.GetCell(id).Center).DistanceTo(_focus)).Average();
            _heightOrigin=(_coastal?_sea:_plain.Center(focus))/HeightScale;
            AddChild(new WorldEnvironment{Environment=new global::Godot.Environment{
                BackgroundMode=global::Godot.Environment.BGMode.Color,BackgroundColor=new Color("#26343b"),
                AmbientLightSource=global::Godot.Environment.AmbientSource.Color,AmbientLightColor=new Color("#e6edf3"),AmbientLightEnergy=0.65f}});
            AddChild(new DirectionalLight3D{RotationDegrees=new Vector3(-48,-35,0),LightEnergy=1.0f,ShadowEnabled=false});
            var material=new StandardMaterial3D{VertexColorUseAsAlbedo=true,Roughness=1,CullMode=BaseMaterial3D.CullModeEnum.Disabled};
            _ground=new MeshInstance3D{MaterialOverride=material};AddChild(_ground);
            _wallMesh=new MeshInstance3D{MaterialOverride=material};AddChild(_wallMesh);
            _waterMesh=new MeshInstance3D{MaterialOverride=material};AddChild(_waterMesh);
            _camera=new Camera3D{Current=true,Projection=Camera3D.ProjectionType.Orthogonal,Near=0.1f,Far=100f};AddChild(_camera);
            GetWindow().Title=$"GA WORLDGEN-15M | {model} | seed {seed} | {(_coastal?"coastal":"dry")} relief diagnostic";
            ComposeControls(model,seed,edgeId);
            UpdateCamera();Build(true);
            GD.Print($"GA_FAULT_VISUAL_READY seed={seed} model={model} focus_edge={edgeId.Value} patch={_patch.Count} prepare_ms={watch.ElapsedMilliseconds}");
            if(System.Environment.GetEnvironmentVariable("GA_SUEF_FAULT_CAPTURE_DIR") is {Length:>0} dir)
                Callable.From(()=>Capture(dir)).CallDeferred();
        }
        catch(Exception e){Fail(e);}
    }

    private void ComposeControls(SuefPlanetMorphologyLab.Model model,ulong seed,StrategicEdgeId edge)
    {
        var layer=new CanvasLayer();AddChild(layer);
        var panel=new PanelContainer{Position=new Vector2(12,12)};layer.AddChild(panel);
        var body=new VBoxContainer();panel.AddChild(body);
        body.AddChild(new Label{Text="WORLDGEN-15M | PHYSICAL FAULT LAB"});
        body.AddChild(new Label{Text=$"{model} | seed {seed} | edge {edge.Value}"});
        body.AddChild(new Label{Text=_coastal?"Prepared relief + sampled ocean — no lakes, rivers or gameplay":"Raw parent relief only — no sea, rivers or gameplay"});
        _enabled=new CheckButton{Text="Regional faults",ButtonPressed=true};body.AddChild(_enabled);
        _enabled.Toggled+=value=>Build(value);
        void Slider(string label,double min,double max,double value,Action<double> change)
        {
            body.AddChild(new Label{Text=label});
            var slider=new HSlider{MinValue=min,MaxValue=max,Value=value,CustomMinimumSize=new Vector2(250,0)};
            body.AddChild(slider);slider.ValueChanged+=value=>change(value);
        }
        Slider("Camera rotation",0,360,_azimuth,v=>{_azimuth=(float)v;UpdateCamera();});
        Slider("View angle",20,85,_angle,v=>{_angle=(float)v;UpdateCamera();});
        Slider("Zoom (smaller = closer)",4,20,_zoom,v=>{_zoom=(float)v;UpdateCamera();});
        _status=new Label();body.AddChild(_status);
    }

    private void UpdateCamera()
    {
        float a=Mathf.DegToRad(_angle),r=Mathf.DegToRad(_azimuth);
        _camera.Size=_zoom;
        _camera.Position=new Vector3(Mathf.Sin(r)*Mathf.Cos(a),Mathf.Sin(a),Mathf.Cos(r)*Mathf.Cos(a))*30;
        _camera.LookAt(Vector3.Zero,Vector3.Up);
    }

    private Vector3 Place(SphericalPoint3 p,double h)
    {
        var v=V(p);
        return new(v.Dot(_east)/_width,(float)(h/HeightScale)-_heightOrigin,-v.Dot(_north)/_width);
    }
    private static SphericalPoint3 Direction(SphericalPoint3 a,SphericalPoint3 b,double t)
        =>t==0?a:t==1?b:new((1-t)*a.X+t*b.X,(1-t)*a.Y+t*b.Y,(1-t)*a.Z+t*b.Z);
    private static double Height(SuefFaultBankRelief.Profile p,double t)
    {
        int i=Math.Min(3,(int)(t*4));double u=t*4-i;
        return p.At(i)+(p.At(i+1)-(double)p.At(i))*u;
    }

    private void Build(bool enabled)
    {
        var relief=enabled?_faulted:_plain;
        var walls=enabled?_walls.Where(w=>_topology.Edges[I(w.Edge.Value)].IncidentCellIds.All(_patch.Contains))
            .ToDictionary(w=>w.Edge):new Dictionary<StrategicEdgeId,SuefFaultWallGeometry.Wall>();
        var ground=new SurfaceTool();ground.Begin(Mesh.PrimitiveType.Triangles);
        var wallMesh=new SurfaceTool();wallMesh.Begin(Mesh.PrimitiveType.Triangles);
        var water=new SurfaceTool();water.Begin(Mesh.PrimitiveType.Triangles);
        var ocean=enabled?_faultOcean:_plainOcean;
        _groundFaces=0;_wallFaces=0;_waterFaces=0;
        Color Tint(double height)=>new Color("#677c50").Lerp(new Color("#c5b79c"),
            Mathf.Clamp((float)(height/HeightScale+0.5),0,1));
        void Triangle(SurfaceTool mesh,Vector3 a,Vector3 b,Vector3 c,Color ca,Color cb,Color cc,bool groundFace)
        {
            var n=(c-a).Cross(b-a);
            if(groundFace&&n.Y<0){(b,c)=(c,b);(cb,cc)=(cc,cb);n=-n;}
            if(n.LengthSquared()<1e-14f)throw new InvalidOperationException("Degenerate physical review face.");
            n=n.Normalized();
            foreach(var (point,color) in new[]{(a,ca),(b,cb),(c,cc)})
            {mesh.SetNormal(n);mesh.SetColor(color);mesh.AddVertex(point);}
        }
        // Clip the exact displayed terrain triangle to the sea plane.
        // A sampled ocean cell has a submerged center, but its raised
        // fan portions must remain exposed. No blanket tile water cap.
        void SeaTriangle(Vector3 a,Vector3 b,Vector3 c)
        {
            float seaY=(float)(_sea/HeightScale)-_heightOrigin;
            var input=new[]{a,b,c};var polygon=new List<Vector3>();
            for(int i=0;i<3;i++)
            {
                var p=input[i];var q=input[(i+1)%3];
                bool pin=p.Y<seaY,qin=q.Y<seaY;
                if(pin)polygon.Add(new Vector3(p.X,seaY,p.Z));
                if(pin!=qin)
                {
                    var cut=p.Lerp(q,(seaY-p.Y)/(q.Y-p.Y));
                    polygon.Add(new Vector3(cut.X,seaY,cut.Z));
                }
            }
            var tint=new Color("#367cac");
            for(int i=1;i+1<polygon.Count;i++)
            {
                if((polygon[i]-polygon[0]).Cross(polygon[i+1]-polygon[0]).LengthSquared()<1e-14f)continue;
                Triangle(water,polygon[0],polygon[i],polygon[i+1],tint,tint,tint,true);
                _waterFaces++;
            }
        }
        foreach(var id in _patch.OrderBy(id=>id.Value))
        {
            var center=relief.Center(id);
            var top=Place(_geometry.GetCell(id).Center,center);
            foreach(var edgeId in _topology.Cells[I(id.Value)].IncidentEdgeIds)
            {
                var edge=_topology.Edges[I(edgeId.Value)];
                var a=_geometry.Vertices[I(edge.IncidentVertexIds[0].Value)].Position;
                var b=_geometry.Vertices[I(edge.IncidentVertexIds[1].Value)].Position;
                var profile=relief.Bank(edgeId,id);
                var fractions=new SortedSet<double>{0,0.25,0.5,0.75,1};
                if(walls.TryGetValue(edgeId,out var wall))
                    foreach(var t in wall.Triangles)
                        foreach(var v in new[]{t.A,t.B,t.C})fractions.Add(v.Fraction);
                var f=fractions.ToArray();
                for(int j=0;j+1<f.Length;j++)
                {
                    double h0=Height(profile,f[j]),h1=Height(profile,f[j+1]);
                    var p=Place(Direction(a,b,f[j]),h0);var q=Place(Direction(a,b,f[j+1]),h1);
                    Triangle(ground,top,p,q,Tint(center),Tint(h0),Tint(h1),true);
                    _groundFaces++;
                    if(_coastal&&ocean!.Contains(id))SeaTriangle(top,p,q);
                }
            }
        }
        foreach(var wall in walls.Values)
            foreach(var t in wall.Triangles)
            {
                var tint=new Color("#a19078");
                Triangle(wallMesh,Place(t.A.Direction,t.A.HeightRaw),Place(t.B.Direction,t.B.HeightRaw),
                    Place(t.C.Direction,t.C.HeightRaw),tint,tint,tint,false);
                _wallFaces++;
            }
        _ground.Mesh=ground.Commit();
        _wallMesh.Mesh=_wallFaces==0?null:wallMesh.Commit();
        _waterMesh.Mesh=_waterFaces==0?null:water.Commit();
        _status.Text=$"Tiles: {_patch.Count} | Ground faces: {_groundFaces}\nWall faces: {_wallFaces} | Water faces: {_waterFaces} | Height scale: fixed";
        GD.Print($"GA_FAULT_VISUAL_MESH enabled={enabled} ground_faces={_groundFaces} wall_faces={_wallFaces} water_faces={_waterFaces} coastal={_coastal}");
    }

    private async void Capture(string dir)
    {
        try
        {
            System.IO.Directory.CreateDirectory(dir);
            async System.Threading.Tasks.Task Frame(string name)
            {
                for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                if(GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(dir,name+".png"))!=Error.Ok)
                    throw new InvalidOperationException("Capture failed.");
            }
            if(_wallFaces<=0||_ground.Mesh is null||_wallMesh.Mesh is null)
                throw new InvalidOperationException("Faulted patch has no actual geometry.");
            if(_coastal&&(_waterFaces<=0||_waterMesh.Mesh is null))
                throw new InvalidOperationException("Coastal patch has no actual water geometry.");
            await Frame("fault-on");
            _enabled.ButtonPressed=false;
            if(_wallFaces!=0||_wallMesh.Mesh is not null||_ground.Mesh is null)
                throw new InvalidOperationException("Disabled fault did not remove walls.");
            if(_coastal&&(_waterFaces<=0||_waterMesh.Mesh is null))
                throw new InvalidOperationException("Reference coastal patch has no water geometry.");
            await Frame("fault-off");
            _enabled.ButtonPressed=true;
            if(_wallFaces<=0)throw new InvalidOperationException("Fault toggle did not restore walls.");
            if(_coastal)
            {
                if(_waterFaces<=0||_waterMesh.Mesh is null)throw new InvalidOperationException("Water not restored.");
                GD.Print("GA_FAULT_COAST_PASS matched=true water=true walls=true restored=true");
            }
            GD.Print("GA_FAULT_VISUAL_PASS matched=true walls=true off=true restored=true");
            GetTree().Quit();
        }
        catch(Exception e){Fail(e);}
    }

    private void Fail(Exception e)
    {GD.PushError("GA_FAULT_VISUAL_FAIL "+e);GetTree().Quit(1);}
}
