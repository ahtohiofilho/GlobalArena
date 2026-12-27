using Godot;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private sealed partial class PlayerRelief
    {
        private readonly MeshInstance3D _infrastructureMesh;
        private sealed record SiteGeometry(Vector3 Center,float Footprint,bool Visible,Vector3[] Boundary);
        private readonly HashSet<(PhysicalTacticalTileId Tile,FoundationProductiveActivity Activity)> _activeSites=new();
        private readonly HashSet<(PhysicalTacticalEdgeId Edge,StrategicCellId? Bank)> _activeEdges=new();
        private readonly HashSet<PhysicalTacticalTileId> _factorySites=new(),_generatorSites=new();
        private readonly HashSet<PhysicalTacticalEdgeId> _powerLines=new();
        internal bool HasGeneratorFigure(PhysicalTacticalTileId tile)=>_generatorSites.Contains(tile);
        internal bool HasElectricalLineFigure(PhysicalTacticalEdgeId edge)=>_powerLines.Contains(edge);
        private void ClearAdvanced(){_factorySites.Clear();_generatorSites.Clear();_powerLines.Clear();}

        private MeshInstance3D CreateInfrastructureMesh()
        {
            var node=new MeshInstance3D{MaterialOverride=new StandardMaterial3D
            {
                VertexColorUseAsAlbedo=true,ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode=BaseMaterial3D.CullModeEnum.Disabled
            }};
            _viewport.AddChild(node);
            return node;
        }

        internal bool HasProductiveFigure(PhysicalTacticalTileId tile,FoundationProductiveActivity activity)
            =>_activeSites.Contains((tile,activity));
        internal bool HasConnectionFigure(PhysicalTacticalEdgeId edge,StrategicCellId? bank)
            =>_activeEdges.Contains((edge,bank));

        private static void Quad(SurfaceTool tool,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color)
        {
            foreach(var v in new[]{a,b,c,a,c,d}){tool.SetColor(color);tool.AddVertex(v);}
        }

        // Small stylized solid, not a physical obstacle. Explicit side
        // colors keep the low-cost material readable without cast shadows.
        private static void Block(SurfaceTool tool,Vector3 ground,float x,float z,float height,Color color)
        {
            var a=ground+new Vector3(-x,0,-z);var b=ground+new Vector3(x,0,-z);
            var c=ground+new Vector3(x,0,z);var d=ground+new Vector3(-x,0,z);
            var up=Vector3.Up*height;
            Quad(tool,a+up,b+up,c+up,d+up,color.Lightened(0.14f));
            Quad(tool,a,b,b+up,a+up,color.Darkened(0.25f));
            Quad(tool,b,c,c+up,b+up,color.Darkened(0.12f));
            Quad(tool,c,d,d+up,c+up,color);
            Quad(tool,d,a,a+up,d+up,color.Darkened(0.18f));
        }

        // A roof shares the existing vertex-colored infrastructure batch.
        // No new model instance or material per building.
        private static void Gable(SurfaceTool tool,Vector3 eave,float x,float z,float rise,Color color)
        {
            var a=eave+new Vector3(-x,0,-z);var b=eave+new Vector3(x,0,-z);
            var c=eave+new Vector3(x,0,z);var d=eave+new Vector3(-x,0,z);
            var p=eave+new Vector3(0,rise,-z);var q=eave+new Vector3(0,rise,z);
            Quad(tool,a,p,q,d,color.Darkened(.12f));
            Quad(tool,p,b,c,q,color.Lightened(.12f));
            foreach(var v in new[]{a,b,p,d,q,c}){tool.SetColor(color);tool.AddVertex(v);}
        }

        private static void Ribbon(SurfaceTool tool,Vector3 a,Vector3 b,float width,Color color)
        {
            var side=new Vector3(b.Z-a.Z,0,a.X-b.X).Normalized()*width*0.5f;
            var lift=Vector3.Up*0.018f;
            Quad(tool,a-side+lift,a+side+lift,b+side+lift,b-side+lift,color);
        }

        private void BuildInfrastructure(SuefPlayerMap source,
            IReadOnlyDictionary<PhysicalTacticalTileId,SiteGeometry> sites,
            IReadOnlyDictionary<(PhysicalTacticalTileId,StrategicVertexId,StrategicVertexId),Vector3[]> halves)
        {
            _activeSites.Clear();_activeEdges.Clear();ClearAdvanced();
            using var tool=new SurfaceTool();tool.Begin(Mesh.PrimitiveType.Triangles);
            // Projected rows already filter ownership, knowledge and
            // surviving commissioned capital. No direct ledger reads.
            foreach(var group in source.ProductiveAssets.Where(a=>a.Phase==SuefInfrastructurePhase.Active)
                .GroupBy(a=>a.Target.Node))
            {
                if(!sites.TryGetValue(group.Key,out var site))continue;
                var activities=group.Select(a=>a.Target.Activity).Distinct().OrderBy(a=>a).ToArray();
                for(int i=0;i<activities.Length;i++)
                {
                    var activity=activities[i];
                    // Anchor on the first ring, leave the center available
                    // for the own-worker marker and use separate sectors.
                    int sector=(i*2)%site.Boundary.Length;
                    var edge=site.Boundary[sector];
                    var ground=site.Center.Lerp(edge,0.45f);
                    ground.Y=Mathf.Lerp(site.Center.Y,edge.Y,0.42525f);
                    float k=site.Footprint;
                    Color Tint(string hex)=>site.Visible?new Color(hex):new Color(hex).Darkened(0.4f);
                    switch(activity)
                    {
                        case FoundationProductiveActivity.Agriculture:
                            // Commissioned capital is a farm shed, not evidence
                            // of a presently cultivated crop. Actual crops use their own batch.
                            if(_strategicCamera)
                            {
                                var p=ground+Vector3.Up*.012f;
                                Block(tool,p,.065f*k,.055f*k,.065f*k,Tint("#c1a27d"));
                                Gable(tool,p+Vector3.Up*(.065f*k),.073f*k,.064f*k,.035f*k,Tint("#785943"));
                            }
                            else for(int row=-1;row<=1;row++)
                                Block(tool,ground+new Vector3(row*0.065f*k,0.012f,0),0.023f*k,0.10f*k,0.026f*k,Tint("#b7a05b"));
                            break;
                        case FoundationProductiveActivity.Forestry:
                            Block(tool,ground+Vector3.Up*0.012f,0.085f*k,0.072f*k,0.06f*k,Tint("#92643e"));
                            Block(tool,ground+Vector3.Up*(0.072f*k),0.062f*k,0.05f*k,0.045f*k,Tint("#c3a174"));
                            break;
                        case FoundationProductiveActivity.Mining:
                            Block(tool,ground+Vector3.Up*0.012f,0.08f*k,0.07f*k,0.12f*k,Tint("#696f71"));
                            Block(tool,ground+Vector3.Up*(0.12f*k),0.04f*k,0.04f*k,0.06f*k,Tint("#b6b2a5"));
                            break;
                        default:continue;
                    }
                    _activeSites.Add((group.Key,activity));
                }
            }

            foreach(var asset in source.EdgeAssets.Where(a=>a.Phase==SuefInfrastructurePhase.Active)
                .DistinctBy(a=>(a.Edge,a.RiverBank)))
            {
                var (from,to)=asset.From.Value<asset.To.Value?(asset.From,asset.To):(asset.To,asset.From);
                if(!halves.TryGetValue((asset.A,from,to),out var a)||
                    !halves.TryGetValue((asset.B,from,to),out var b))continue;
                if(a[^1]!=b[^1]&&!source.Tiles.Any(t=>t.ReliefBanks.Count!=0))
                    throw new InvalidOperationException("Infrastructure edge has discontinuous geometry.");
                float k=Math.Min(sites[asset.A].Footprint,sites[asset.B].Footprint);
                if(asset.PortLand is { } bank)
                {
                    var land=bank==asset.A?a:b;
                    var anchor=land[^2].Lerp(land[^1],0.65f);
                    Block(tool,anchor+Vector3.Up*0.015f,0.095f*k,0.075f*k,0.045f*k,new Color("#ab8967"));
                    Block(tool,anchor+Vector3.Up*(0.05f*k),0.035f*k,0.035f*k,0.09f*k,new Color("#e5d5ae"));
                }
                else
                {
                    foreach(var half in new[]{a,b})
                        for(int i=1;i<half.Length;i++)
                            Ribbon(tool,half[i-1],half[i],0.06f*k,new Color("#cbb083"));
                }
                _activeEdges.Add((asset.Edge,asset.RiverBank));
            }
            BuildAdvanced(tool,source,sites,halves);
            ReplaceOwnedMesh(_infrastructureMesh,_activeSites.Count+_activeEdges.Count+_factorySites.Count+_generatorSites.Count+_powerLines.Count>0?tool.Commit():null);
        }

        private static Vector3 SiteAnchor(SiteGeometry site,int sector)
        {
            var edge=site.Boundary[sector%site.Boundary.Length];
            var ground=site.Center.Lerp(edge,0.45f);
            ground.Y=Mathf.Lerp(site.Center.Y,edge.Y,0.42525f);
            return ground+Vector3.Up*0.022f;
        }

        private void BuildAdvanced(SurfaceTool tool,SuefPlayerMap source,
            IReadOnlyDictionary<PhysicalTacticalTileId,SiteGeometry> sites,
            IReadOnlyDictionary<(PhysicalTacticalTileId,StrategicVertexId,StrategicVertexId),Vector3[]> halves)
        {
            foreach(var group in source.IndustrialAssets.Where(a=>a.Phase==SuefInfrastructurePhase.Active).GroupBy(a=>a.Node))
            {
                if(!sites.TryGetValue(group.Key,out var site))continue;
                float k=site.Footprint;var p=SiteAnchor(site,1);
                var color=new Color(group.Any(a=>a.IsMilitary)?"#78817a":"#a5a3a1");
                if(!site.Visible)color=color.Darkened(0.4f);
                Block(tool,p,0.105f*k,0.085f*k,0.10f*k,color);
                if(_strategicCamera)Gable(tool,p+Vector3.Up*(.10f*k),.112f*k,.092f*k,.045f*k,new Color("#7f6150"));
                Block(tool,p+new Vector3(-0.06f*k,0.10f*k,0),0.022f*k,0.022f*k,0.15f*k,color.Lightened(0.15f));
                Block(tool,p+new Vector3(0.05f*k,0.10f*k,0),0.022f*k,0.022f*k,0.10f*k,color.Lightened(0.15f));
                _factorySites.Add(group.Key);
            }
            foreach(var group in source.Generators.Where(a=>a.Phase==SuefInfrastructurePhase.Active).GroupBy(a=>a.Node))
            {
                if(!sites.TryGetValue(group.Key,out var site))continue;
                float k=site.Footprint;var p=SiteAnchor(site,3);
                var family=group.OrderBy(a=>a.Family).First().Family;
                Color Tint(string hex)=>site.Visible?new Color(hex):new Color(hex).Darkened(0.4f);
                if(family==FoundationGeneratorFamily.Solar)
                {
                    for(int i=-1;i<=1;i++)
                    {
                        var q=p+new Vector3(i*.07f*k,0,0);
                        if(!_strategicCamera){Block(tool,q,.027f*k,.085f*k,.035f*k,Tint("#3c688a"));continue;}
                        Block(tool,q,.012f*k,.020f*k,.055f*k,Tint("#687d87"));
                        var a=q+new Vector3(-.03f*k,.09f*k,-.085f*k);
                        var b=q+new Vector3(.03f*k,.09f*k,-.085f*k);
                        var c=q+new Vector3(.03f*k,.025f*k,.085f*k);
                        var d=q+new Vector3(-.03f*k,.025f*k,.085f*k);
                        Quad(tool,a,b,c,d,Tint("#35485a"));
                        var inset=.003f*k;
                        Quad(tool,a.Lerp(b,.07f)+Vector3.Up*inset,b.Lerp(a,.07f)+Vector3.Up*inset,
                            c.Lerp(d,.07f)+Vector3.Up*inset,d.Lerp(c,.07f)+Vector3.Up*inset,Tint("#467fa3"));
                    }
                }
                else if(family==FoundationGeneratorFamily.Wind)
                {
                    Block(tool,p,0.018f*k,0.018f*k,0.24f*k,Tint("#d9e3e7"));
                    Block(tool,p+Vector3.Up*(0.22f*k),0.095f*k,0.015f*k,0.023f*k,Tint("#f1f1df"));
                }
                else
                {
                    Block(tool,p,0.085f*k,0.085f*k,0.09f*k,Tint("#92a7ae"));
                    Block(tool,p+Vector3.Up*(0.09f*k),0.045f*k,0.045f*k,0.11f*k,Tint("#d9d6b8"));
                }
                _generatorSites.Add(group.Key);
            }
            foreach(var line in source.ElectricalLines.Where(a=>a.Phase==SuefInfrastructurePhase.Active).DistinctBy(a=>a.Edge))
            {
                if(!halves.TryGetValue((line.A,line.From,line.To),out var a)||!halves.TryGetValue((line.B,line.From,line.To),out var b))continue;
                // Recomposition preserves separate physical bank heights.
                // Towers follow their own bank, with an elevated connector
                // across the actual fault rather than flattening the relief.
                if(a[^1]!=b[^1]&&!source.Tiles.Any(t=>t.ReliefBanks.Count!=0))
                    throw new InvalidOperationException("Electrical edge discontinuity.");
                float k=Math.Min(sites[line.A].Footprint,sites[line.B].Footprint);
                var tint=new Color("#90bbdc");
                foreach(var half in new[]{a,b})
                    for(int i=1;i<half.Length;i++)Ribbon(tool,half[i-1]+Vector3.Up*(0.08f*k),half[i]+Vector3.Up*(0.08f*k),0.022f*k,tint);
                Block(tool,a[^1],0.015f*k,0.015f*k,0.10f*k,tint);
                if(a[^1]!=b[^1])
                {
                    Block(tool,b[^1],0.015f*k,0.015f*k,0.10f*k,tint);
                    var lift=Vector3.Up*(0.08f*k);
                    var d=a[^1]-a[^2];
                    var side=new Vector3(d.Z,0,-d.X).Normalized()*(0.011f*k);
                    Quad(tool,a[^1]+lift-side,a[^1]+lift+side,b[^1]+lift+side,b[^1]+lift-side,tint);
                }
                _powerLines.Add(line.Edge);
            }
        }

        internal void VerifyInfrastructureContract(SuefPlayerMap source,LocalView view)
        {
            var local=view.Tiles.Select(t=>t.Tile.State.Tile).ToHashSet();
            var sites=source.ProductiveAssets.Where(a=>a.Phase==SuefInfrastructurePhase.Active&&local.Contains(a.Target.Node))
                .Select(a=>(a.Target.Node,a.Target.Activity)).ToHashSet();
            var edges=source.EdgeAssets.Where(a=>a.Phase==SuefInfrastructurePhase.Active&&local.Contains(a.A)&&local.Contains(a.B))
                .Select(a=>(a.Edge,a.RiverBank)).ToHashSet();
            var factories=source.IndustrialAssets.Where(a=>a.Phase==SuefInfrastructurePhase.Active&&local.Contains(a.Node)).Select(a=>a.Node).ToHashSet();
            var generators=source.Generators.Where(a=>a.Phase==SuefInfrastructurePhase.Active&&local.Contains(a.Node)).Select(a=>a.Node).ToHashSet();
            var lines=source.ElectricalLines.Where(a=>a.Phase==SuefInfrastructurePhase.Active&&local.Contains(a.A)&&local.Contains(a.B)).Select(a=>a.Edge).ToHashSet();
            if(!_activeSites.SetEquals(sites)||!_activeEdges.SetEquals(edges)||!_factorySites.SetEquals(factories)||
                !_generatorSites.SetEquals(generators)||!_powerLines.SetEquals(lines)||
                ((_infrastructureMesh.Mesh is null)!=(sites.Count+edges.Count+factories.Count+generators.Count+lines.Count==0)))
                throw new InvalidOperationException("Infrastructure rendering exceeded or lost active disclosed scope.");
        }
    }
}
