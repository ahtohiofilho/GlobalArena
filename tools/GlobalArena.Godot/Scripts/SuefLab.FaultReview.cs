using Godot;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private SuefPlayerMap? _faultReviewOn,_faultReviewOff;
    private bool _showFaultReview=true;
    private void PrepareFaultReview(SuefPreparedWorldGeography donor,SuefNewGameRules rules)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var template=DisplayMap;
        var off=SuefPreparedFaultWorld.Prepare(donor,false);
        var on=SuefPreparedFaultWorld.Prepare(donor,true);
        // Fail before presenting a world with unresolved natural consumer identities.
        _=new SuefPreparedFaultConsumers(on,rules,100_000);
        _faultReviewOff=SuefFaultReviewProjection.Read(off,template);
        _faultReviewOn=SuefFaultReviewProjection.Read(on,template);
        var e=on.Relief.SplitEdges.Select(id=>on.Topology.Edges[checked((int)id.Value-1)])
            .Where(e=>e.IncidentCellIds.Any(c=>on.SurfaceAt(c)==FoundationFineSurfaceKind.Land))
            .OrderByDescending(e=>Enumerable.Range(0,5).Max(i=>Math.Abs(
                on.Relief.Bank(e.Id,e.IncidentCellIds[0]).At(i)-on.Relief.Bank(e.Id,e.IncidentCellIds[1]).At(i))))
            .ThenBy(e=>e.Id.Value).FirstOrDefault();
        if(e is not null)_navigation.SetCenter(V(on.Geometry.GetCell(e.IncidentCellIds[0]).Center),NorthAxis);
        _tacticalZoom=1.6f;
        _reliefMode=true;
        _reviewHydroTile=null;ClearLakeExpansion();
        RefreshReviewReadout();RequestMapRedraw();
        GetWindow().Title="GA WORLDGEN-15X — "+_morphologyReviewLabel+" | faults ON";
        _status.Text="FAULT REVIEW — F6 on/off; M scale; Q/R rotate; N north; F10 inspect tile. No orders or saves.";
        GD.Print($"GA_SUEF_FAULT_REVIEW_READY digest={on.Sha256Hex} split={on.Relief.SplitEdgeCount} focus_edge={e?.Id.Value??0} prepare_ms={watch.ElapsedMilliseconds}");
    }

    private void ToggleFaultReview()
    {
        if(_faultReviewOn is null||!_geographyReview)return;
        _showFaultReview=!_showFaultReview;
        _reviewHydroTile=null;_hoverTile=null;ClearLakeExpansion();
        GetWindow().Title="GA WORLDGEN-15X — "+_morphologyReviewLabel+(_showFaultReview?" | faults ON":" | faults OFF");
        RefreshReviewReadout();RequestMapRedraw();
    }

    private async void RunFaultReviewSmoke()
    {
        try
        {
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            var before=_player.CaptureContinuation().OpeningHash;
            if(!_morphologyReviewOnly||!_geographyReview||!_atlas||!_advance.Disabled||!_militaryOpen.Disabled||
                DisplayMap.FaultReview is null||DisplayMap.Tiles.Count!=23042||DisplayMap.Tiles.Any(t=>t.State.KnownByScouts))
                throw new InvalidOperationException("Fault review not locked to full candidate.");
            async System.Threading.Tasks.Task Capture(string name)
            {
                for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                var dir=System.Environment.GetEnvironmentVariable("GA_SUEF_RELIEF_PLAYER_CAPTURE_DIR");
                if(string.IsNullOrEmpty(dir))return;
                System.IO.Directory.CreateDirectory(dir);
                if(GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(dir,name+".png"))!=Error.Ok)
                    throw new InvalidOperationException("Fault capture failed.");
            }
            await Capture("fault-review-atlas");
            Execute(ToggleMap);
            var view=ReliefPresentation();var renderer=_playerRelief!;
            if(!renderer.CoastalBeach)throw new InvalidOperationException("Homologated shore material is not the default.");
            int count=view.Tiles.Count,faces=renderer.SubmittedFaces,walls=renderer.FaultWallFaces;
            if(count==0||walls==0||faces<=walls)throw new InvalidOperationException("No actual local fault geometry.");
            int structuralWalls=renderer.VerifyFaultWallMaterial();
            string wallGeometry=renderer.CoastalGeometryWitness();
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.C,Pressed=true});
            ReliefPresentation();
            if(renderer.VerifyFaultWallMaterial()!=structuralWalls||renderer.CoastalGeometryWitness()!=wallGeometry)
                throw new InvalidOperationException("Legacy coastal comparison changed fault scarp material or geometry.");
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.C,Pressed=true});
            ReliefPresentation();
            if(renderer.VerifyFaultWallMaterial()!=structuralWalls||renderer.CoastalGeometryWitness()!=wallGeometry)
                throw new InvalidOperationException("Canonical coastal comparison did not restore the scarp.");
            GD.Print($"GA_SUEF_FAULT_ROCK_PASS walls={structuralWalls} both_material_modes=true geometry=true");
            var focus=_navigation.Center(NorthAxis);
            var on=DisplayMap;
            await Capture("fault-review-on");
            // The compass must have the map's foreshortening, not a
            // screen-plane circle. Exercise real camera projections.
            var plane=ViewCompassProjection();
            var anchor=CompassAnchor;
            float width=plane(new Vector2(20f,0f)).DistanceTo(plane(new Vector2(-20f,0f)));
            float height=plane(new Vector2(0f,20f)).DistanceTo(plane(new Vector2(0f,-20f)));
            if(plane(Vector2.Zero).DistanceTo(anchor)>0.05f||Mathf.Abs(width-40f)>0.1f||
                Mathf.Abs(height/width-0.70710678f)>0.005f)
                throw new InvalidOperationException("Compass is not parallel to the orthographic map plane.");
            renderer.TogglePerspective();ReliefPresentation();
            var aerial=ViewCompassProjection();
            var nearWidth=aerial(new Vector2(20f,20f)).DistanceTo(aerial(new Vector2(-20f,20f)));
            var farWidth=aerial(new Vector2(20f,-20f)).DistanceTo(aerial(new Vector2(-20f,-20f)));
            if(!aerial(Vector2.Zero).IsFinite()||aerial(Vector2.Zero).DistanceTo(anchor)>0.1f||
                !float.IsFinite(nearWidth)||!float.IsFinite(farWidth)||nearWidth<=farWidth)
                throw new InvalidOperationException("Compass lost the aerial ground-plane projection.");
            renderer.TogglePerspective();ReliefPresentation();
            var north=ViewNorth(_navigation);
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.Q,Pressed=true});
            if(_viewBearing==0f||ViewNorth(_navigation).DistanceSquaredTo(north)<1e-4f||
                _navigation.Center(NorthAxis)!=focus||ReliefPresentation().Tiles.Count==0)
                throw new InvalidOperationException("Fault camera rotation failed.");
            await Capture("fault-review-rotated");
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.R,Pressed=true});
            if(_viewBearing!=0f||ViewNorth(_navigation)!=north)
                throw new InvalidOperationException("Fault camera reverse rotation failed.");
            RotateView(90f);
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.N,Pressed=true});
            if(_viewBearing!=0f||ViewNorth(_navigation)!=north||_navigation.Center(NorthAxis)!=focus)
                throw new InvalidOperationException("Fault camera north reset changed focus.");
            // The real F10 inspection reads the prepared fault candidate,
            // not the old donor. Inspect the currently rendered local tile.
            _reviewHydroTile=view.Tiles[0].Tile.State.Tile;
            OpenHydrologyAuditCore();
            if(!_inspector.Visible||!_inspector.DialogText.Contains("Water / relief"))
                throw new InvalidOperationException("Fault water inspection unavailable.");
            _inspector.Hide();
            GD.Print("GA_SUEF_FAULT_CAMERA_PASS rotation=true north=true focus=true inspection=true");
            // Compare the actual reported coastal geometry on the same
            // planet; choose a nearby ocean/land boundary to make the
            // color-only experiment visible in a real screenshot.
            var prepared=on.FaultReview!;
            var shore=prepared.Topology.Edges.First(e=>e.IncidentCellIds.Count(c=>prepared.Geography.Ocean.Contains(c))==1&&
                Enumerable.Range(0,5).Any(i=>prepared.Relief.Bank(e.Id,e.IncidentCellIds.Single(prepared.Geography.Ocean.Contains)).At(i)>prepared.Geography.SeaLevelRaw));
            _navigation.SetCenter(V(prepared.Geometry.GetCell(shore.IncidentCellIds.Single(prepared.Geography.Ocean.Contains)).Center),NorthAxis);
            ReliefPresentation();
            var shoreFocus=_navigation.Center(NorthAxis);
            string defaultTint=renderer.CoastalGeometryWitness(includeTint:true);
            if(renderer.SubmittedShoreBedFaces==0)throw new InvalidOperationException("Default coastal material not submitted.");
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.C,Pressed=true});
            ReliefPresentation();
            string geometry=renderer.CoastalGeometryWitness(),originalTint=renderer.CoastalGeometryWitness(includeTint:true);
            int shoreFaces=renderer.SubmittedFaces,trees=renderer.SubmittedTreeInstances;
            if(renderer.SubmittedShoreBedFaces!=0)throw new InvalidOperationException("Original coast has experimental bedrock.");
            var lines=renderer.FaultRiverLines.ToArray();
            await Capture("fault-shore-donor");
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.C,Pressed=true});
            ReliefPresentation();
            if(!renderer.CoastalBeach||renderer.ExposedSandFaces==0||renderer.ExposedRockFaces==0||
                renderer.SubmittedShoreBedFaces==0||
                renderer.CoastalGeometryWitness(includeTint:true)==originalTint||
                renderer.SubmittedFaces!=shoreFaces||renderer.SubmittedTreeInstances!=trees||
                renderer.CoastalGeometryWitness()!=geometry||!renderer.FaultRiverLines.SequenceEqual(lines)||
                _navigation.Center(NorthAxis)!=shoreFocus||!ReferenceEquals(DisplayMap,on))
                throw new InvalidOperationException("Coastal experiment changed geometry or has no exposed material.");
            await Capture("fault-shore-beach");
            int sand=renderer.ExposedSandFaces,rock=renderer.ExposedRockFaces,bedFaces=renderer.SubmittedShoreBedFaces;
            renderer.VerifyShoreBedMaterial();
            var bedWitness=renderer.CoastalGeometryWitness(includeTint:true);
            if(bedWitness!=defaultTint)throw new InvalidOperationException("Default shore material differs from homologated A/B arm.");
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.C,Pressed=true});
            ReliefPresentation();
            if(renderer.CoastalBeach||renderer.CoastalGeometryWitness()!=geometry||
                renderer.CoastalGeometryWitness(includeTint:true)!=originalTint||
                renderer.ExposedSandFaces!=0||renderer.ExposedRockFaces!=0||renderer.SubmittedShoreBedFaces!=0)
                throw new InvalidOperationException("Original coastal material not restored.");
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.C,Pressed=true});
            ReliefPresentation();
            if(renderer.CoastalGeometryWitness(includeTint:true)!=bedWitness)
                throw new InvalidOperationException("Coastal bedrock field is not reproducible.");
            GD.Print($"GA_SUEF_COAST_AB_PASS sand={sand} rock={rock} bed_faces={bedFaces} default=bedrock geometry=true restored=true");
            // Exercise a real elevated terminal with the shared receiver
            // and shoreline calculation. Camera focus is the receiving
            // tile; the visible river must actually submit its continuation.
            var terminal=SuefRiverMouthApproach.ReadTerminals(prepared).Contacts
                .First(m=>m.Approach.RequiresContinuation&&prepared.WaterGeometry.Tiles[m.Water].Open);
            _navigation.SetCenter(V(prepared.Geometry.GetCell(terminal.Water).Center),NorthAxis);
            ReliefPresentation();
            if(!renderer.SubmittedMouthLinks.Contains(terminal.Link))
                throw new InvalidOperationException("Actual exposed river mouth did not reach the clipped waterline.");
            var mouthLines=renderer.FaultRiverLines.ToArray();
            await Capture("fault-river-mouth");
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.C,Pressed=true});
            ReliefPresentation();
            if(!renderer.SubmittedMouthLinks.Contains(terminal.Link)||!renderer.FaultRiverLines.SequenceEqual(mouthLines))
                throw new InvalidOperationException("Shore material changed the river mouth path.");
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.C,Pressed=true});
            ReliefPresentation();
            if(!renderer.FaultRiverLines.SequenceEqual(mouthLines))
                throw new InvalidOperationException("Shore material restore changed the river mouth path.");
            GD.Print($"GA_SUEF_MOUTH_REVIEW_PASS river={terminal.Edge.Value} water={terminal.Water.Value} vertex={terminal.Vertex.Value} exposed_run={terminal.Approach.ExposedRunMicro} submitted={renderer.SubmittedMouthLinks.Count} material_invariant=true");
            // Same prepared planet, actual frozen ocean tile with an
            // exposed own-bank sample. Neither C arm may leave a beach
            // or a bedrock wedge on its emergent portion.
            var frozen=prepared.Geography.Ocean.OrderBy(id=>id.Value).First(id=>
                prepared.Soil[checked((int)id.Value-1)].Terrain==SuefTerrainKind.FrozenWater&&
                prepared.Topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds.Any(e=>
                    Enumerable.Range(0,5).Any(j=>prepared.Relief.Bank(e,id).At(j)>prepared.Geography.SeaLevelRaw)));
            _navigation.SetCenter(V(prepared.Geometry.GetCell(frozen).Center),NorthAxis);
            ReliefPresentation();
            int snowFaces=renderer.VerifyFrozenExposedBed(frozen,0f);
            string iceGeometry=renderer.CoastalGeometryWitness();
            await Capture("fault-shore-frozen");
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.C,Pressed=true});
            ReliefPresentation();
            if(renderer.VerifyFrozenExposedBed(frozen,0f)!=snowFaces||renderer.CoastalGeometryWitness()!=iceGeometry)
                throw new InvalidOperationException("Frozen coast changed across material comparison.");
            _UnhandledKeyInput(new InputEventKey{Keycode=Key.C,Pressed=true});
            ReliefPresentation();
            if(renderer.VerifyFrozenExposedBed(frozen,0f)!=snowFaces||renderer.CoastalGeometryWitness()!=iceGeometry)
                throw new InvalidOperationException("Frozen coast did not restore.");
            GD.Print($"GA_SUEF_FROZEN_SHORE_PASS tile={frozen.Value} exposed_faces={snowFaces} snow=true geometry=true");
            // Exercise warm land at opposite ends of the real physical
            // slope distribution, using the same actual mesh and trees.
            var warmLand=on.Tiles.Where(t=>prepared.SurfaceAt(t.State.Tile.FineStrategicCellId)==FoundationFineSurfaceKind.Land&&
                t.LandCover is {SnowMicro:0}).ToArray();
            var steep=warmLand.OrderByDescending(t=>prepared.GeometricTile(t.State.Tile.FineStrategicCellId).RockFraction).First();
            var gentle=warmLand.OrderBy(t=>prepared.GeometricTile(t.State.Tile.FineStrategicCellId).RockFraction).First();
            _navigation.SetCenter(V(steep.Center),NorthAxis);ReliefPresentation();
            var steepWeights=renderer.VerifyLandSlopeMaterial();
            if(steepWeights.Rock+steepWeights.Mixed==0||
                renderer.SlopeTreeCandidates-renderer.SlopeSuppressedTrees!=renderer.TreeCount)
                throw new InvalidOperationException("Actual steep land material or vegetation accounting missing.");
            var steepWitness=renderer.CoastalGeometryWitness(includeTint:true);
            int suppressed=renderer.SlopeSuppressedTrees;
            await Capture("fault-land-steep");
            _navigation.SetCenter(V(gentle.Center),NorthAxis);ReliefPresentation();
            var gentleWeights=renderer.VerifyLandSlopeMaterial();
            if(gentleWeights.Soil==0||renderer.SlopeTreeCandidates-renderer.SlopeSuppressedTrees!=renderer.TreeCount)
                throw new InvalidOperationException("Gentle land lost its biome or tree accounting.");
            await Capture("fault-land-gentle");
            _navigation.SetCenter(V(steep.Center),NorthAxis);ReliefPresentation();
            if(renderer.CoastalGeometryWitness(includeTint:true)!=steepWitness||renderer.SlopeSuppressedTrees!=suppressed)
                throw new InvalidOperationException("Land slope material depends on navigation history.");
            GD.Print($"GA_SUEF_LAND_SLOPE_PASS rock={steepWeights.Rock} mixed={steepWeights.Mixed} soil={gentleWeights.Soil} suppressed={suppressed} restored=true");
            _navigation.SetCenter(focus,NorthAxis);ReliefPresentation();
            ToggleFaultReview();var off=ReliefPresentation();
            if(renderer.FaultWallFaces!=0||off.Tiles.Count!=count||DisplayMap.FaultReview!.FaultsEnabled)
                throw new InvalidOperationException("Disabled comparison changed footprint or retained walls.");
            await Capture("fault-review-off");
            ToggleFaultReview();ReliefPresentation();
            Execute(AdvanceInteractive);ToggleGeographyReview();
            if(!ReferenceEquals(DisplayMap,on)||renderer.FaultWallFaces!=walls||
                renderer.SubmittedFaces!=faces||_navigation.Center(NorthAxis)!=focus||
                _player.CaptureContinuation().OpeningHash!=before||_state.Turn!=0UL)
                throw new InvalidOperationException("Review did not restore geometry and authority.");
            GD.Print($"GA_SUEF_FAULT_REVIEW_PASS tiles={count} faces={faces} walls={walls} restored=true locked=true authority=true");
            // Exercise the same real renderer with only two disclosed
            // banks and no prepared world reference. Detached diagnostic,
            // not a change to the player's accepted exploration.
            var split=prepared.Relief.SplitEdges.Select(id=>prepared.Topology.Edges[checked((int)id.Value-1)])
                .Where(e=>e.IncidentCellIds.All(id=>prepared.SurfaceAt(id)==FoundationFineSurfaceKind.Land))
                .OrderByDescending(e=>Math.Abs(prepared.Relief.Bank(e.Id,e.IncidentCellIds[0]).At(2)-
                    prepared.Relief.Bank(e.Id,e.IncidentCellIds[1]).At(2))).First();
            var rows=on.Tiles.Where(t=>split.IncidentCellIds.Contains(t.State.Tile.FineStrategicCellId)).Select(t=>
            {
                var id=t.State.Tile.FineStrategicCellId;
                var banks=prepared.Topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds.Select(eid=>
                {
                    var edge=prepared.Topology.Edges[checked((int)eid.Value-1)];
                    var p=prepared.Relief.Bank(eid,id);long sea=prepared.Geography.SeaLevelRaw;
                    return new SuefMapReliefBank(new(prepared.Topology.Parameters,eid),edge.IncidentVertexIds[0],edge.IncidentVertexIds[1],
                        new(p.At(0)-sea,p.At(1)-sea,p.At(2)-sea,p.At(3)-sea,p.At(4)-sea));
                }).ToArray();
                return t with {State=t.State with {KnownByScouts=true,UnitVisible=true},ReliefBanks=banks};
            }).ToArray();
            var vertices=rows.SelectMany(t=>t.Boundary).ToHashSet();
            var scoped=on with {FaultReview=null,GeographyReview=false,Tiles=rows,
                PhysicalVertices=on.PhysicalVertices.Where(v=>vertices.Contains(v.Id)).ToArray(),
                Rivers=Array.Empty<SuefMapRiver>()};
            var nav=new CanonicalNorthUpNavigation();
            nav.SetCenter(V(rows[0].Center),NorthAxis);
            var size=_canvas.Size;float scale=Math.Max(20f,Math.Min(size.X,size.Y))*scoped.Physical.M*0.15f*_tacticalZoom;
            LocalView ScopedFrame(SuefPlayerMap map)=>renderer.Frame(map,size,nav.Center(NorthAxis),ViewNorth(nav),
                _tacticalZoom,()=>ProjectAt(size*0.5f,scale,false,nav,source:map),_perf);
            var pair=ScopedFrame(scoped);
            if(pair.Tiles.Count!=2||renderer.FaultWallFaces==0)
                throw new InvalidOperationException("Scoped renderer lost the disclosed fault.");
            renderer.VerifyFaultWallMaterial();
            var single=ScopedFrame(scoped with {Tiles=rows.Take(1).ToArray()});
            if(single.Tiles.Count!=1||renderer.FaultWallFaces!=0)
                throw new InvalidOperationException("Scoped renderer exposed an unknown opposite bank.");
            ScopedFrame(scoped);renderer.VerifyFaultWallMaterial();
            // Same real mouth as the full review, with only the three
            // actual participant rows. Exercise trusted projection and
            // drawing without providing the renderer a prepared world.
            var mouthBankIds=prepared.Topology.Edges[checked((int)terminal.Edge.Value-1)].IncidentCellIds.ToHashSet();
            var mouthIds=mouthBankIds.Append(terminal.Water).ToHashSet();
            var mouthRows=on.Tiles.Where(t=>mouthIds.Contains(t.State.Tile.FineStrategicCellId)).Select(t=>
            {
                var id=t.State.Tile.FineStrategicCellId;
                var banks=prepared.Topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds.Select(eid=>
                {
                    var edge=prepared.Topology.Edges[checked((int)eid.Value-1)];
                    var p=prepared.Relief.Bank(eid,id);long sea=prepared.Geography.SeaLevelRaw;
                    return new SuefMapReliefBank(new(prepared.Topology.Parameters,eid),edge.IncidentVertexIds[0],edge.IncidentVertexIds[1],
                        new(p.At(0)-sea,p.At(1)-sea,p.At(2)-sea,p.At(3)-sea,p.At(4)-sea));
                }).ToArray();
                return t with {State=t.State with {KnownByScouts=true,UnitVisible=true},ReliefBanks=banks};
            }).ToArray();
            var mouthCartography=new SuefPlayerCartography(prepared);
            var mouthRiver=on.Rivers.Single(r=>r.Edge.FineStrategicEdgeId==terminal.Edge) with
                {Bank=prepared.Geography.Graph.Links[terminal.Link].Bank};
            SuefPlayerMap MouthMap(IReadOnlySet<StrategicCellId> disclosed)
            {
                var tiles=mouthRows.Where(t=>disclosed.Contains(t.State.Tile.FineStrategicCellId)).ToArray();
                var ids=tiles.SelectMany(t=>t.Boundary).ToHashSet();
                return scoped with {Tiles=tiles,PhysicalVertices=on.PhysicalVertices.Where(v=>ids.Contains(v.Id)).ToArray(),
                    Rivers=mouthBankIds.All(disclosed.Contains)?
                        new[]{mouthCartography.ProjectMouth(mouthRiver,disclosed)}:Array.Empty<SuefMapRiver>()};
            }
            nav.SetCenter(V(prepared.Geometry.GetCell(terminal.Water).Center),NorthAxis);
            ScopedFrame(MouthMap(mouthIds));
            if(!renderer.SubmittedMouthEdges.Contains(terminal.Edge))
                throw new InvalidOperationException("Disclosed mouth continuation missing.");
            var scopedMouthLines=renderer.FaultRiverLines.ToArray();
            foreach(var hidden in mouthIds)
            {
                ScopedFrame(MouthMap(mouthIds.Where(id=>id!=hidden).ToHashSet()));
                if(renderer.SubmittedMouthEdges.Count!=0)
                    throw new InvalidOperationException("Scoped mouth revealed undisclosed participant.");
            }
            ScopedFrame(MouthMap(mouthIds));
            if(!renderer.SubmittedMouthEdges.Contains(terminal.Edge)||!renderer.FaultRiverLines.SequenceEqual(scopedMouthLines))
                throw new InvalidOperationException("Scoped mouth not restored.");
            GD.Print($"GA_SUEF_SCOPED_MOUTH_PASS edge={terminal.Edge.Value} receiver={terminal.Water.Value} disclosed=true each_hidden=false restored=true");
            ReliefPresentation();
            GD.Print("GA_SUEF_SCOPED_RELIEF_PASS pair=true hidden_bank=false restored=true");
            // Locked review only: exercise the same Godot mesh submission
            // on the conserved candidate face field, not a second world.
            var lakeCandidate=SuefLakeFaceHypsometry.Compare(prepared,expandWetlands:true);
            var lakeMap=SuefLakeMeshReview.Read(prepared,on,lakeCandidate);
            if(lakeMap.Rivers.Count!=0||lakeMap.LakeMeshReview is null||
                lakeMap.Tiles.Any(t=>t.State.KnownByScouts||t.State.UnitVisible||t.State.CommercialVisible))
                throw new InvalidOperationException("Candidate geometry escaped locked review.");
            SuefPlayerMap CandidateScope(IReadOnlySet<StrategicCellId> ids)
            {
                // Synthetic disclosure mask in the locked smoke only.
                // It is not written to actual player observations.
                var disclosed=scoped with {Tiles=on.Tiles.Where(t=>ids.Contains(t.State.Tile.FineStrategicCellId))
                    .Select(t=>t with {State=t.State with {KnownByScouts=true,UnitVisible=true}}).ToArray()};
                var result=SuefScopedLakeReview.Read(lakeMap,disclosed);
                var payload=result.ScopedLakeReview??throw new InvalidOperationException("Missing scoped lake payload.");
                if(result.FaultReview is not null||result.LakeMeshReview is not null||result.GeographyReview||
                    result.Tiles.Count!=ids.Count||payload.Faces.Keys.Any(k=>!ids.Contains(k.Cell))||
                    payload.ModeledLakeTiles.Any(c=>!ids.Contains(c))||
                    result.Regions.SelectMany(r=>r.DisclosedTiles).Any(t=>!ids.Contains(t.FineStrategicCellId))||
                    payload.Rivers.Any(r=>!ids.Contains(r.Bank)||r.WetSpans.Count!=0||
                        (r.Continuation is { } m&&!ids.Contains(m.Receiver))))
                    throw new InvalidOperationException("Scoped candidate contains undisclosed geography.");
                return result;
            }
            var wetFaces=lakeMap.LakeMeshReview.Geometry.Faces;
            var landFaces=wetFaces.Where(p=>p.Value.AreaMicro>0&&
                SuefTerrainClassifier.Surface(lakeCandidate.Consumers.Soil[checked((int)p.Key.Cell.Value-1)].Terrain)==FoundationFineSurfaceKind.Land)
                .ToArray();
            int witnessed=0;
            foreach(var phase in landFaces.GroupBy(p=>p.Value.Frozen))
            {
                var witness=phase.OrderByDescending(p=>p.Value.AreaMicro).ThenBy(p=>p.Key.Cell.Value)
                    .ThenBy(p=>p.Key.Edge.Value).ThenBy(p=>p.Key.Quarter).First();
                nav.SetCenter(V(prepared.Geometry.GetCell(witness.Key.Cell).Center),NorthAxis);
                ScopedFrame(lakeMap);
                int triangles=renderer.VerifyCandidateLakeFace(witness.Key,witness.Value);
                if(renderer.SubmittedCandidateLakeFaces==0)
                    throw new InvalidOperationException("Candidate lake review lost geometry.");
                int fullSubmitted=renderer.SubmittedCandidateLakeFaces;
                var singleCandidate=CandidateScope(new HashSet<StrategicCellId>{witness.Key.Cell});
                var localFrame=ScopedFrame(singleCandidate);
                if(localFrame.Tiles.Count!=1||renderer.FaultWallFaces!=0||
                    renderer.VerifyCandidateLakeFace(witness.Key,witness.Value)!=triangles||
                    renderer.SubmittedCandidateRiverLinks.Count!=0||renderer.SubmittedMouthLinks.Count!=0)
                    throw new InvalidOperationException("Single disclosed candidate tile lost its local wet polygon or exposed remote geometry.");
                GD.Print($"GA_SUEF_SCOPED_LAKE_FACE tile={witness.Key.Cell.Value} frozen={witness.Value.Frozen} triangles={triangles} hidden_banks=false");
                witnessed++;
                GD.Print($"GA_SUEF_CANDIDATE_LAKE_MESH tile={witness.Key.Cell.Value} edge={witness.Key.Edge.Value} quarter={witness.Key.Quarter} frozen={witness.Value.Frozen} triangles={triangles} stage2={witness.Value.RelativeLevelSumRaw} submitted={fullSubmitted}");
            }
            if(witnessed==0)throw new InvalidOperationException("No candidate wet land witness.");
            var riverReview=lakeMap.LakeMeshReview.RiverReview;
            var riverWitness=riverReview.Reaches.FirstOrDefault(r=>r.Exposed.Count>0&&
                !(r.Exposed.Count==1&&r.Exposed[0].Start==0m&&r.Exposed[0].End==1m))
                ??riverReview.Reaches.First(r=>r.Exposed.Count>0);
            nav.SetCenter(V(prepared.Geometry.GetCell(riverWitness.Bank).Center),NorthAxis);
            ScopedFrame(lakeMap);
            if(!renderer.SubmittedCandidateRiverLinks.Contains(riverWitness.Link)||
                renderer.SubmittedCandidateRiverSegments==0||
                renderer.FaultRiverLines.Length!=2*renderer.SubmittedCandidateRiverSegments)
                throw new InvalidOperationException("Exposed candidate river was not submitted.");
            GD.Print($"GA_SUEF_CANDIDATE_RIVER_REVIEW link={riverWitness.Link} intervals={riverWitness.Exposed.Count} segments={renderer.SubmittedCandidateRiverSegments} partial={riverReview.Partial} entirely_wet={riverReview.EntirelyWet}");
            var mouthWitness=riverReview.Reaches.FirstOrDefault(r=>r.Continuation is not null);
            if(mouthWitness?.Continuation is { } candidateMouth)
            {
                nav.SetCenter(V(prepared.Geometry.GetCell(candidateMouth.Receiver).Center),NorthAxis);
                ScopedFrame(lakeMap);
                if(!renderer.SubmittedMouthLinks.Contains(mouthWitness.Link))
                    throw new InvalidOperationException("Candidate shoreline continuation was not submitted.");
                GD.Print($"GA_SUEF_CANDIDATE_RIVER_MOUTH link={mouthWitness.Link} receiver={candidateMouth.Receiver.Value} shore={candidateMouth.Approach.ShoreFraction}");
                var participants=prepared.Topology.Edges[checked((int)mouthWitness.Edge.Value-1)].IncidentCellIds
                    .Append(candidateMouth.Receiver).ToHashSet();
                ScopedFrame(CandidateScope(participants));
                if(!renderer.SubmittedMouthLinks.Contains(mouthWitness.Link))
                    throw new InvalidOperationException("Scoped candidate lost disclosed physical mouth.");
                var candidateLines=renderer.FaultRiverLines.ToArray();
                foreach(var hidden in participants)
                {
                    ScopedFrame(CandidateScope(participants.Where(id=>id!=hidden).ToHashSet()));
                    if(renderer.SubmittedMouthLinks.Contains(mouthWitness.Link))
                        throw new InvalidOperationException("Scoped candidate exposed an undisclosed receiving participant.");
                }
                ScopedFrame(CandidateScope(participants));
                if(!renderer.SubmittedMouthLinks.Contains(mouthWitness.Link)||
                    !renderer.FaultRiverLines.SequenceEqual(candidateLines))
                    throw new InvalidOperationException("Scoped candidate mouth was not restored.");
                GD.Print($"GA_SUEF_SCOPED_CANDIDATE_MOUTH_PASS link={mouthWitness.Link} participants={participants.Count} each_hidden=false restored=true");
            }
            ReliefPresentation();
            if(renderer.SubmittedCandidateLakeFaces!=0||renderer.SubmittedCandidateRiverSegments!=0||!ReferenceEquals(DisplayMap,on)||
                _player.CaptureContinuation().OpeningHash!=before)
                throw new InvalidOperationException("Candidate lake review did not restore accepted state.");
            GD.Print($"GA_SUEF_CANDIDATE_LAKE_MESH_PASS phases={witnessed} restored=true authority=true");
            GetTree().Quit();
        }
        catch(Exception e){Fail(e);}
    }
}
